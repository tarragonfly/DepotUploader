using System.ComponentModel;
using System.Diagnostics;
using System.Globalization;

namespace DepotUploader;

internal sealed class MainForm : Form
{
    private static readonly object[] NamesOfGameSortOrders =
    {
        "Name A-Z", "Last build first", "Recently added first",
    };

    private readonly string _settingsPath = UploaderSettings.DefaultFilePath;
    private readonly UploaderSettings _settings;
    private readonly List<AppBuildScript> _games = new List<AppBuildScript>();

    private readonly TextBox _contentBuilderPathBox = new TextBox { Dock = DockStyle.Fill };
    private readonly TextBox _steamLoginBox = new TextBox { Dock = DockStyle.Fill };
    private readonly TextBox _gameFilterBox = new TextBox { Dock = DockStyle.Fill };
    private readonly IconDropDownList _gameSortOrderBox = new IconDropDownList("sort") { Dock = DockStyle.Fill };
    private readonly GameListBox _gameList = new GameListBox { Dock = DockStyle.Fill };
    private readonly IconButton _uploadTickedGamesButton = new IconButton("Upload ticked games", "upload")
    {
        Dock = DockStyle.Fill,
        Enabled = false,
    };
    private readonly IconButton _removeGameButton = new IconButton("Remove game", "trash") { Dock = DockStyle.Fill };
    private readonly TextBox _gameNameBox = new TextBox { Dock = DockStyle.Fill };
    private readonly TextBox _appIdBox = new TextBox { Dock = DockStyle.Fill, ReadOnly = true };
    private readonly TextBox _descriptionBox = new TextBox { Dock = DockStyle.Fill };
    private readonly TextBox _liveBranchBox = new TextBox { Dock = DockStyle.Fill };
    private readonly ThemeCheckBox _uploadsNothingBox = new ThemeCheckBox
    {
        Text = "Preview only, upload nothing",
        AutoSize = true,
    };
    private readonly ThemeCheckBox _darkModeBox = new ThemeCheckBox
    {
        Text = "Dark mode",
        AutoSize = true,
        Anchor = AnchorStyles.Left,
        Checked = WindowTheme.IsDark,
    };
    private readonly DepotGrid _depotGrid = new DepotGrid();
    private readonly IconButton _addDepotButton = new IconButton("Add depot", "add");
    private readonly IconButton _uploadButton = new IconButton("Upload", "upload");
    private readonly IconButton _stopButton = new IconButton("Stop", "stop") { Enabled = false };
    private readonly PictureBox _uploadResultMark = new PictureBox
    {
        SizeMode = PictureBoxSizeMode.AutoSize,
        Anchor = AnchorStyles.Left,
        Margin = new Padding(12, 3, 0, 3),
        Visible = false,
    };
    private readonly Label _uploadResultLabel = new Label
    {
        AutoSize = true,
        Anchor = AnchorStyles.Left,
        UseMnemonic = false,
    };
    private readonly ToolTip _namesOfIcons = new ToolTip();
    private readonly Bitmap _stoppedMark = EmbeddedIcon.StatusMark("stop", ThemeColors.WarningFill);
    private readonly Bitmap _successMark = EmbeddedIcon.StatusMark("success", ThemeColors.SuccessFill);
    private readonly Bitmap _failureMark = EmbeddedIcon.StatusMark("failure", ThemeColors.FailureFill);
    private readonly TextBox _logBox = new TextBox
    {
        Dock = DockStyle.Fill,
        Multiline = true,
        ReadOnly = true,
        ScrollBars = ScrollBars.Both,
        WordWrap = false,
        Font = new Font(FontFamily.GenericMonospace, 9f),
    };

    private ContentBuilderFolder? _contentBuilder;
    private AppBuildScript? _shownGame;
    private CancellationTokenSource? _uploadCancellation;
    private Process? _signInConsole;
#pragma warning disable TF1012 // A later call replaces the value while an earlier call awaits its own search.
    private Task<AppBuildScript[]>? _newestSearchForDepotsWithoutFiles;
#pragma warning restore TF1012
    private bool _ignoreGameSelectionChange;

    public MainForm()
    {
        _settings = UploaderSettings.Load(_settingsPath, out string? settingsLoadError);
        if (WindowTheme.DrawsControls)
        {
            _namesOfIcons.OwnerDraw = true;
            _namesOfIcons.Draw += (_, tooltip) => WindowTheme.DrawTooltip(tooltip);
        }

        SuspendLayout();
        AutoScaleDimensions = new SizeF(96f, 96f);
        AutoScaleMode = AutoScaleMode.Dpi;
        Text = "Depot Uploader";
        Icon = new Icon(typeof(MainForm).Assembly.GetManifestResourceStream("DepotUploader.ico")!);
        Font = SystemFonts.MessageBoxFont;
        ClientSize = new Size(1100, 760);
        MinimumSize = new Size(800, 600);
        StartPosition = FormStartPosition.CenterScreen;

        TableLayoutPanel gamesAndDetails = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 2, RowCount = 1 };
        gamesAndDetails.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 260));
        gamesAndDetails.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        gamesAndDetails.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        gamesAndDetails.Controls.Add(BuildGameListPanel(), 0, 0);
        gamesAndDetails.Controls.Add(BuildGameDetailsPanel(), 1, 0);

        TableLayoutPanel windowLayout = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 3 };
        windowLayout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        windowLayout.RowStyles.Add(new RowStyle(SizeType.Percent, 60));
        windowLayout.RowStyles.Add(new RowStyle(SizeType.Percent, 40));
        windowLayout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        windowLayout.Controls.Add(gamesAndDetails, 0, 0);
        windowLayout.Controls.Add(new RoundedFrame(_logBox) { Margin = new Padding(11, 0, 11, 0) }, 0, 1);
        windowLayout.Controls.Add(BuildSteamSetupPanel(), 0, 2);
        Controls.Add(windowLayout);
        WindowTheme.ApplyToNewWindow(this);
        ResumeLayout();
        Size workingAreaSize = Screen.FromPoint(MousePosition).WorkingArea.Size;
        Size = new Size(Math.Min(Width, workingAreaSize.Width), Math.Min(Height, workingAreaSize.Height));

        _contentBuilderPathBox.Text = _settings.ContentBuilderPath;
        _steamLoginBox.Text = _settings.SteamLogin;
        _gameSortOrderBox.SelectedIndex = (int)_settings.GameSortOrder;
        if (settingsLoadError is not null)
        {
            AppendLog(settingsLoadError);
        }

        _gameFilterBox.TextChanged += (_, _) => ListGames(_shownGame);
        _gameSortOrderBox.SelectedIndexChanged += (_, _) => SaveSortOrderAndListGames();
        _gameList.Format += (_, item) => item.Value = GameListText((AppBuildScript)item.ListItem);
        _gameList.SelectedIndexChanged += (_, _) => SwitchToSelectedGame();
        _gameList.TickedGamesChanged += () => ShowWhichUploadsCanStart();
        FormClosing += (_, closing) => SaveEditsAndSettingsOrCancelClosing(closing);
        Shown += (_, _) => ReloadGames();
    }

    private Control BuildSteamSetupPanel()
    {
        IconButton browseButton = new IconButton("Browse", "folder");
        browseButton.Click += (_, _) => BrowseContentBuilderFolder();
        IconButton reloadButton = new IconButton("Reload", "reload") { CausesValidation = false };
        reloadButton.Click += (_, _) => ReloadGames();
        IconButton signInButton = new IconButton("Sign in", "valve");
        signInButton.Click += (_, _) => OpenSignInConsole();

        TableLayoutPanel panel = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            AutoSize = true,
            ColumnCount = 4,
            RowCount = 2,
            Padding = new Padding(8),
            CausesValidation = false,
        };
        panel.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        panel.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        panel.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        panel.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        panel.Controls.Add(NewLabel("ContentBuilder folder"), 0, 0);
        panel.Controls.Add(new TextFieldFrame(_contentBuilderPathBox), 1, 0);
        panel.Controls.Add(browseButton, 2, 0);
        panel.Controls.Add(reloadButton, 3, 0);
        panel.Controls.Add(NewLabel("Steam login"), 0, 1);
        panel.Controls.Add(new TextFieldFrame(_steamLoginBox), 1, 1);
        panel.Controls.Add(signInButton, 2, 1);
        if (WindowTheme.DrawsControls)
        {
            _darkModeBox.CheckedChanged += (_, _) => SwitchToDarkOrLight();
            panel.Controls.Add(_darkModeBox, 3, 1);
        }

        return panel;
    }

    private void SwitchToDarkOrLight()
    {
        _depotGrid.EndEdit();
        WindowTheme.SwitchToDarkOrLight(_darkModeBox.Checked, this);
    }

    private Control BuildGameListPanel()
    {
        IconButton addGameButton = new IconButton("Add game", "add") { Dock = DockStyle.Fill };
        addGameButton.Click += (_, _) => AddGame();
        _removeGameButton.Click += (_, _) => RemoveShownGame();
        _uploadTickedGamesButton.Click += async (_, _) => await UploadTickedGamesAsync();
        _gameSortOrderBox.Items.AddRange(NamesOfGameSortOrders);
        TextFieldFrame gameFilter = new TextFieldFrame(_gameFilterBox, "filter");
        ShowNameInTooltip(_gameFilterBox, "Filter", gameFilter);
        ShowNameInTooltip(_gameSortOrderBox, "Sort by");

        TableLayoutPanel panel = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 1,
            RowCount = 6,
            Padding = new Padding(8),
        };
        panel.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        panel.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        panel.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        panel.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        panel.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        panel.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        panel.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        panel.Controls.Add(gameFilter, 0, 0);
        panel.Controls.Add(_gameSortOrderBox, 0, 1);
        panel.Controls.Add(new RoundedFrame(_gameList), 0, 2);
        panel.Controls.Add(_uploadTickedGamesButton, 0, 3);
        panel.Controls.Add(addGameButton, 0, 4);
        panel.Controls.Add(_removeGameButton, 0, 5);

        return panel;
    }

    private Control BuildGameDetailsPanel()
    {
        _depotGrid.ContentFolderEdited += () => SaveShownGameWhenEdited();
        _depotGrid.RemoveDepotClicked += depot => RemoveDepot(depot);
        _gameNameBox.Validated += (_, _) => SaveShownGameWhenEdited();
        _descriptionBox.Validated += (_, _) => SaveShownGameWhenEdited();
        _liveBranchBox.Validated += (_, _) => SaveShownGameWhenEdited();
        _uploadsNothingBox.Click += (_, _) => SaveShownGameWhenEdited();
        _uploadsNothingBox.CheckedChanged += (_, _) => ShowUploadOrPreviewOnUploadButton();
        _addDepotButton.Click += (_, _) => AddDepot();
        _uploadButton.Click += async (_, _) => await UploadShownGameAsync();
        _stopButton.Click += (_, _) => _uploadCancellation?.Cancel();

        FlowLayoutPanel buttons = new FlowLayoutPanel { Dock = DockStyle.Fill, AutoSize = true };
        buttons.Controls.Add(_addDepotButton);
        buttons.Controls.Add(_uploadButton);
        buttons.Controls.Add(_stopButton);
        buttons.Controls.Add(_uploadResultMark);
        buttons.Controls.Add(_uploadResultLabel);

        TableLayoutPanel panel = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 2,
            RowCount = 7,
            Padding = new Padding(8),
        };
        panel.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        panel.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        for (int row = 0; row < 5; row++)
        {
            panel.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        }

        panel.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        panel.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        panel.Controls.Add(NewLabel("Name"), 0, 0);
        panel.Controls.Add(new TextFieldFrame(_gameNameBox), 1, 0);
        panel.Controls.Add(NewLabel("App ID"), 0, 1);
        panel.Controls.Add(new TextFieldFrame(_appIdBox), 1, 1);
        panel.Controls.Add(NewLabel("Build description"), 0, 2);
        panel.Controls.Add(new TextFieldFrame(_descriptionBox), 1, 2);
        panel.Controls.Add(NewLabel("Set live on branch"), 0, 3);
        panel.Controls.Add(new TextFieldFrame(_liveBranchBox), 1, 3);
        panel.Controls.Add(_uploadsNothingBox, 1, 4);
        RoundedFrame depotTable = new RoundedFrame(_depotGrid);
        panel.Controls.Add(depotTable, 0, 5);
        panel.SetColumnSpan(depotTable, 2);
        panel.Controls.Add(buttons, 0, 6);
        panel.SetColumnSpan(buttons, 2);

        return panel;
    }

    private static Label NewLabel(string text)
    {
        return new Label { Text = text, AutoSize = true, Anchor = AnchorStyles.Right };
    }

    private void ShowNameInTooltip(Control namedControl, string name, Control? frameOfNamedControl = null)
    {
        namedControl.AccessibleName = name;
        _namesOfIcons.SetToolTip(namedControl, name);
        if (frameOfNamedControl is not null)
        {
            _namesOfIcons.SetToolTip(frameOfNamedControl, name);
        }
    }

    private AppBuildScript[] TickedGamesInListOrder()
    {
        return ListedGames.MatchingFilterInSortOrder(_games.Where(_gameList.IsTicked), GameListText, string.Empty,
            _settings.GameSortOrder).ToArray();
    }

    private void ShowWhichUploadsCanStart()
    {
        int tickedGameCount = _games.Count(_gameList.IsTicked);
        bool noUploadIsRunning = _uploadCancellation is null;
        _uploadButton.Enabled = _shownGame is not null && noUploadIsRunning;
        _uploadTickedGamesButton.Enabled = tickedGameCount > 0 && noUploadIsRunning;
        _uploadTickedGamesButton.Text = tickedGameCount switch
        {
            0 => "Upload ticked games",
            1 => "Upload 1 ticked game",
            _ => $"Upload {tickedGameCount} ticked games",
        };
    }

#pragma warning disable TF5002 // WinForms reports exceptions from async void, and a discarded Task would hide them.
    private async void ShowWhichGamesHaveADepotWithoutFiles()
#pragma warning restore TF5002
    {
        (AppBuildScript Game, string[] ContentFolders)[] gamesAndContentFolders = _games
            .Select(game => (game, game.Depots.Select(depot => game.AbsoluteContentFolder(depot)).ToArray()))
            .ToArray();
        Task<AppBuildScript[]> search = Task.Run(() => gamesAndContentFolders
            .Where(entry => Array.Exists(entry.ContentFolders, folder => !ContentFolderSummary.FolderHasFiles(folder)))
            .Select(entry => entry.Game)
            .ToArray(), CancellationToken.None);
        _newestSearchForDepotsWithoutFiles = search;
        AppBuildScript[] gamesWithADepotWithoutFiles = await search;
        if (IsDisposed || search != _newestSearchForDepotsWithoutFiles)
        {
            return;
        }

        _gameList.ShowWarningOn(gamesWithADepotWithoutFiles);
    }

    private void ShowUploadResult(Image? mark, string text)
    {
        _uploadResultMark.Image = mark;
        _uploadResultMark.Visible = mark is not null;
        _uploadResultLabel.Text = text;
    }

    private void ShowUploadOrPreviewOnUploadButton()
    {
        _uploadButton.Text = _uploadsNothingBox.Checked ? "Preview" : "Upload";
        _uploadButton.ShowIcon(_uploadsNothingBox.Checked ? "preview" : "upload");
    }

    private void BrowseContentBuilderFolder()
    {
        string? pickedFolder = FolderPicker.PickFolder(this,
            "Choose the ContentBuilder folder of the Steamworks SDK (sdk\\tools\\ContentBuilder)",
            _contentBuilderPathBox.Text);
        if (pickedFolder is not null)
        {
            _contentBuilderPathBox.Text = pickedFolder;
            ReloadGames();
        }
    }

    private void ReloadGames()
    {
        string? selectedAppId = _shownGame?.AppId;
        _shownGame = null;
        _games.Clear();
        _gameList.Items.Clear();
        _contentBuilder = null;

        ContentBuilderFolder? contentBuilder =
            ContentBuilderFolder.OpenWhenItHasSteamCmd(_contentBuilderPathBox.Text.Trim(), out string whyNotOpened);
        if (contentBuilder is null)
        {
            ShowGame(null);
            AppendLog(whyNotOpened);

            return;
        }

        _contentBuilder = contentBuilder;
        _games.AddRange(contentBuilder.LoadAppBuildScripts(out List<string> scriptLoadErrors));
        _gameList.UntickGamesNotIn(_games);
        AppendLog($"Found {_games.Count} game(s) in {contentBuilder.ScriptsFolder}.");
        foreach (string scriptLoadError in scriptLoadErrors)
        {
            AppendLog($"Could not read {scriptLoadError}");
        }

        ListGames(_games.Find(game => game.AppId == selectedAppId));
        if (_shownGame is null)
        {
            ShowGame(null);
        }

        ShowWhichGamesHaveADepotWithoutFiles();
    }

    private string GameListText(AppBuildScript game)
    {
        return $"{_settings.GameName(game.AppId)} ({game.AppId})";
    }

    private void ListGames(AppBuildScript? gameToSelect)
    {
        object[] listedGames = ListedGames.MatchingFilterInSortOrder(_games, GameListText, _gameFilterBox.Text,
            _settings.GameSortOrder).ToArray();
        _ignoreGameSelectionChange = true;
        _gameList.BeginUpdate();
        _gameList.Items.Clear();
        _gameList.Items.AddRange(listedGames);
        if (gameToSelect is not null && _gameList.Items.Contains(gameToSelect))
        {
            _gameList.SelectedItem = gameToSelect;
        }
        else if (_gameList.Items.Count > 0)
        {
            _gameList.SelectedIndex = 0;
        }

        _gameList.EndUpdate();
        _ignoreGameSelectionChange = false;
        SwitchToSelectedGame();
    }

    private void ShowInGameList(AppBuildScript game)
    {
        if (!_gameList.Items.Contains(game))
        {
            _gameFilterBox.Text = string.Empty;
        }

        _gameList.SelectedItem = game;
    }

    private void SaveSortOrderAndListGames()
    {
        _settings.GameSortOrder = (GameSortOrder)_gameSortOrderBox.SelectedIndex;
        SaveSettings();
        ListGames(_shownGame);
    }

    private void SwitchToSelectedGame()
    {
        if (_ignoreGameSelectionChange)
        {
            return;
        }

        AppBuildScript? selectedGame = (AppBuildScript?)_gameList.SelectedItem;
        if (ReferenceEquals(selectedGame, _shownGame))
        {
            return;
        }

        if (_shownGame is not null && HasUnsavedEdits(_shownGame) && !TrySaveShownGame(out string whyNotSaved))
        {
            ShowWarning(EditsNotSavedMessage(_shownGame, whyNotSaved));
            ShowInGameList(_shownGame);

            return;
        }

        ShowGame(selectedGame);
    }

    private void ShowGame(AppBuildScript? game)
    {
        _shownGame = null;
        _depotGrid.ShowDepotsOf(null);
        _shownGame = game;
        bool hasGame = game is not null;
        _removeGameButton.Enabled = hasGame;
        _gameNameBox.Enabled = hasGame;
        _descriptionBox.Enabled = hasGame;
        _liveBranchBox.Enabled = hasGame;
        _uploadsNothingBox.Enabled = hasGame;
        _depotGrid.Enabled = hasGame;
        _addDepotButton.Enabled = hasGame;
        ShowWhichUploadsCanStart();
        if (game is null)
        {
            _gameNameBox.Text = string.Empty;
            _appIdBox.Text = string.Empty;
            _descriptionBox.Text = string.Empty;
            _liveBranchBox.Text = string.Empty;
            _uploadsNothingBox.Checked = false;

            return;
        }

        _appIdBox.Text = game.AppId;
        _depotGrid.ShowDepotsOf(game);
        ShowSavedValues(game);
    }

    private void ShowSavedValues(AppBuildScript game)
    {
        _gameNameBox.Text = _settings.GameName(game.AppId);
        _descriptionBox.Text = game.Description;
        _liveBranchBox.Text = game.LiveBranch;
        _uploadsNothingBox.Checked = game.UploadsNothing;
        _depotGrid.ShowSavedContentFolders();
    }

    private void AddDepot()
    {
        if (_shownGame is null)
        {
            return;
        }

        using AddDepotForm dialog = new AddDepotForm { Icon = Icon };
        if (dialog.ShowDialog(this) != DialogResult.OK)
        {
            return;
        }

        AppBuildScript game = _shownGame;
        string depotScriptPath = game.DepotScriptPath(dialog.DepotId);
        bool usesExistingDepotScript = File.Exists(depotScriptPath);
        DepotBuildScript depot;
        try
        {
            depot = game.AddDepotAndSave(dialog.DepotId);
        }
        catch (Exception exception) when (exception is InvalidOperationException or FormatException or IOException
            or UnauthorizedAccessException)
        {
            ShowWarning($"The depot was not added. {exception.Message}");

            return;
        }

        _depotGrid.AddRowAndSelectItsContentFolder(depot);
        ShowWhichGamesHaveADepotWithoutFiles();
        AppendLog($"Added depot {depot.DepotId} to {Path.GetFileName(game.FilePath)}. " + (usesExistingDepotScript
            ? $"It uses the {Path.GetFileName(depotScriptPath)} that was already in the scripts folder."
            : $"Wrote {Path.GetFileName(depotScriptPath)}."));
    }

    private void RemoveDepot(DepotBuildScript depot)
    {
        AppBuildScript game = _shownGame!;
        string depotScriptName = Path.GetFileName(depot.FilePath);
        string depotScriptPathAddDepotUses = game.DepotScriptPath(depot.DepotId);
        string whereTheDepotScriptStays = string.Equals(depot.FilePath, depotScriptPathAddDepotUses,
            StringComparison.OrdinalIgnoreCase)
            ? $"{depotScriptName} stays in the scripts folder."
            : $"Its script stays at {depot.FilePath}. Add depot can't add that script back, because it only uses "
            + $"{Path.GetFileName(depotScriptPathAddDepotUses)} next to the app script.";
        if (MessageBox.Show(this,
                $"Remove depot {depot.DepotId} from {_settings.GameName(game.AppId)} ({game.AppId})? "
                + whereTheDepotScriptStays,
                Text, MessageBoxButtons.OKCancel, MessageBoxIcon.Question) != DialogResult.OK)
        {
            return;
        }

        try
        {
            game.RemoveDepotAndSave(depot);
        }
        catch (Exception exception) when (exception is FormatException or IOException or UnauthorizedAccessException)
        {
            ShowWarning($"The depot was not removed. {exception.Message}");

            return;
        }

        _depotGrid.RemoveRowOf(depot);
        ShowWhichGamesHaveADepotWithoutFiles();
        AppendLog($"Removed depot {depot.DepotId} from {Path.GetFileName(game.FilePath)}. {depotScriptName} was kept.");
    }

    private bool HasUnsavedEdits(AppBuildScript game)
    {
        return _gameNameBox.Text != _settings.GameName(game.AppId)
            || _descriptionBox.Text != game.Description
            || _liveBranchBox.Text != game.LiveBranch
            || _uploadsNothingBox.Checked != game.UploadsNothing
            || _depotGrid.HasUnsavedContentFolders();
    }

    private void SaveShownGameWhenEdited()
    {
        if (_shownGame is not null && HasUnsavedEdits(_shownGame) && !TrySaveShownGame(out string whyNotSaved))
        {
            AppendLog(EditsNotSavedMessage(_shownGame, whyNotSaved));
        }
    }

    private string EditsNotSavedMessage(AppBuildScript game, string whyNotSaved)
    {
        return $"The edits to {GameListText(game)} were not saved. {whyNotSaved}";
    }

    private bool TrySaveShownGame(out string whyNotSaved)
    {
        AppBuildScript game = _shownGame!;
        bool hasEdits = HasUnsavedEdits(game);
        game.Description = _descriptionBox.Text;
        if (_liveBranchBox.Text != game.LiveBranch)
        {
            game.LiveBranch = _liveBranchBox.Text.Trim();
        }

        game.UploadsNothing = _uploadsNothingBox.Checked;
        _depotGrid.CopyEditedContentFoldersToDepots();

        try
        {
            game.Save();
        }
        catch (Exception exception) when (exception is FormatException or IOException or UnauthorizedAccessException)
        {
            game.UndoUnsavedEdits();
            whyNotSaved = exception.Message;

            return false;
        }

        bool savedTheName = true;
        if (_gameNameBox.Text != _settings.GameName(game.AppId))
        {
            _settings.GameNamesByAppId[game.AppId] = _gameNameBox.Text.Trim();
            savedTheName = SaveSettings();
            int listIndex = _gameList.Items.IndexOf(game);
            if (listIndex >= 0)
            {
                _ignoreGameSelectionChange = true;
                _gameList.ShowNewItemText(listIndex);
                _ignoreGameSelectionChange = false;
            }
        }

        ShowSavedValues(game);
        if (hasEdits)
        {
            ShowWhichGamesHaveADepotWithoutFiles();
        }

        if (hasEdits && savedTheName)
        {
            AppendLog($"Saved the edits to {GameListText(game)}.");
        }

        whyNotSaved = string.Empty;

        return true;
    }

    private bool SaveSettings()
    {
        _settings.ContentBuilderPath = _contentBuilderPathBox.Text.Trim();
        _settings.SteamLogin = _steamLoginBox.Text.Trim();
        try
        {
            _settings.Save(_settingsPath);

            return true;
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            AppendLog($"The settings were not saved. {exception.Message}");

            return false;
        }
    }

    private void AddGame()
    {
        if (_contentBuilder?.TypedFolderPath != _contentBuilderPathBox.Text.Trim())
        {
            ReloadGames();
        }

        if (_contentBuilder is null)
        {
            ShowInformation("Choose the ContentBuilder folder first.");

            return;
        }

        using AddGameForm dialog = new AddGameForm { Icon = Icon };
        if (dialog.ShowDialog(this) != DialogResult.OK)
        {
            return;
        }

        try
        {
            _contentBuilder.CreateAppBuildScript(dialog.AppId, dialog.DepotIds);
        }
        catch (Exception exception) when (exception is InvalidOperationException or IOException
            or UnauthorizedAccessException)
        {
            ShowWarning($"The game was not added. {exception.Message}");

            return;
        }

        if (dialog.GameName.Length > 0)
        {
            _settings.GameNamesByAppId[dialog.AppId] = dialog.GameName;
        }

        SaveSettings();
        ReloadGames();
        AppBuildScript? addedGame = _games.Find(game => game.AppId == dialog.AppId);
        if (addedGame is not null)
        {
            ShowInGameList(addedGame);
        }
    }

    private void RemoveShownGame()
    {
        if (_shownGame is null || _contentBuilder is null)
        {
            return;
        }

        AppBuildScript game = _shownGame;
        ContentBuilderFolder contentBuilder = _contentBuilder;
        string gameListText = GameListText(game);
        List<string> scriptPaths;
        try
        {
            scriptPaths = contentBuilder.AppScriptAndDepotScriptsOnlyItUses(game.FilePath, game.AppId);
        }
        catch (Exception exception) when (exception is InvalidOperationException or FormatException
            or IOException or UnauthorizedAccessException)
        {
            ShowWarning($"The game was not removed. {exception.Message}");

            return;
        }

        string scriptNames = string.Join(", ", scriptPaths.Select(Path.GetFileName));
        if (MessageBox.Show(this,
                $"Remove {gameListText} from the list? This moves {scriptNames} to "
                + $"{contentBuilder.RemovedGameScriptsFolder}. To list the game again, move the files back and click "
                + "Reload.",
                Text, MessageBoxButtons.OKCancel, MessageBoxIcon.Question) != DialogResult.OK)
        {
            return;
        }

        try
        {
            contentBuilder.MoveToRemovedGameScriptsFolder(scriptPaths);
        }
        catch (Exception exception) when (exception is InvalidOperationException or IOException
            or UnauthorizedAccessException)
        {
            ShowWarning($"The game was not removed. {exception.Message}");

            return;
        }

        ReloadGames();
        AppendLog($"Removed {gameListText}. Moved {scriptNames} to {contentBuilder.RemovedGameScriptsFolder}.");
    }

    private bool CanRunSteamCmdOrExplainWhyNot()
    {
        if (_contentBuilder is null || !File.Exists(_contentBuilder.SteamCmdPath))
        {
            ShowInformation("Choose a ContentBuilder folder that contains builder\\steamcmd.exe.");

            return false;
        }

        if (_steamLoginBox.Text.Trim().Length == 0)
        {
            ShowInformation("Enter the Steam login name of your build account.");

            return false;
        }

        return true;
    }

    private void OpenSignInConsole()
    {
        if (_uploadCancellation is not null)
        {
            AppendLog("Sign in is not available while an upload is prepared or runs. "
                + "The lines of steamcmd would appear in this log.");

            return;
        }

        if (!CanRunSteamCmdOrExplainWhyNot())
        {
            return;
        }

        if (_signInConsole is { HasExited: false })
        {
            AppendLog("The steamcmd sign-in window is already open.");

            return;
        }

        SaveSettings();
        _signInConsole?.Dispose();
        _signInConsole = null;
        try
        {
            _signInConsole = SteamCmd.OpenSignInConsole(_contentBuilder!.SteamCmdPath, _steamLoginBox.Text.Trim());
        }
        catch (Exception exception) when (exception is IOException or InvalidOperationException or Win32Exception)
        {
            AppendLog($"steamcmd could not be started. {exception.Message}");

            return;
        }

        AppendLog("Opened steamcmd in its own window. Type your password and Steam Guard code there. "
            + "steamcmd keeps the sign-in for later uploads.");
    }

    private async Task UploadShownGameAsync()
    {
        if (_shownGame is not null)
        {
            await UploadGamesAsync(new[] { _shownGame });
        }
    }

    private async Task UploadTickedGamesAsync()
    {
        AppBuildScript[] games = TickedGamesInListOrder();
        if (games.Length > 0)
        {
            await UploadGamesAsync(games);
        }
    }

    private async Task UploadGamesAsync(IReadOnlyList<AppBuildScript> games)
    {
        _depotGrid.EndEdit();
        if (!CanRunSteamCmdOrExplainWhyNot() || !SteamCmdIsFreeOrExplainWhyNot()
            || !TrySaveEveryGameOrExplainWhyNot(games))
        {
            return;
        }

        SaveSettings();
        GameUploader uploader = new GameUploader(_contentBuilder!.SteamCmdPath, _steamLoginBox.Text.Trim(), AppendLog,
            AppendLogFromAnyThread);
        string scriptCopiesFolder = Path.Combine(Path.GetTempPath(), "DepotUploader", Guid.NewGuid().ToString("N"));
        CancellationTokenSource uploadCancellation = new CancellationTokenSource();
        _uploadCancellation = uploadCancellation;
        _stopButton.Enabled = true;
        ShowWhichUploadsCanStart();
        try
        {
            if (UploadsFromScriptsOrExplainWhyNot(games, scriptCopiesFolder) is GameUpload[] uploads
                && await ContentConfirmedByUserAsync(uploads, uploadCancellation.Token)
                    is ContentFolderSummary[][] confirmedContent)
            {
                await UploadConfirmedGamesAsync(uploader, uploads, confirmedContent, uploadCancellation.Token);
            }
        }
        finally
        {
            uploadCancellation.Dispose();
            _uploadCancellation = null;
            DeleteScriptCopies(scriptCopiesFolder);
            if (!IsDisposed)
            {
                _stopButton.Enabled = false;
                ShowWhichUploadsCanStart();
            }
        }
    }

    private bool SteamCmdIsFreeOrExplainWhyNot()
    {
        if (_signInConsole is { HasExited: false } && string.Equals(_signInConsole.StartInfo.FileName,
                _contentBuilder!.SteamCmdPath, StringComparison.OrdinalIgnoreCase))
        {
            ShowInformation("Finish the sign-in in the steamcmd window or close that window, then upload.");

            return false;
        }

        return true;
    }

    private bool TrySaveEveryGameOrExplainWhyNot(IReadOnlyList<AppBuildScript> games)
    {
        foreach (AppBuildScript game in games)
        {
            if (!TrySaveBeforeUpload(game, out string whyNotSaved))
            {
                ShowWarning("The upload was not started because the build scripts of "
                    + $"{GameListText(game)} were not saved. {whyNotSaved}");

                return false;
            }
        }

        return true;
    }

    private GameUpload[]? UploadsFromScriptsOrExplainWhyNot(IReadOnlyList<AppBuildScript> games,
        string scriptCopiesFolder)
    {
        GameUpload[] uploads;
        try
        {
            uploads = games.Select((game, index) => GameUpload.FromScripts(game, _settings.GameName(game.AppId),
                Path.Combine(scriptCopiesFolder, (index + 1).ToString(CultureInfo.InvariantCulture)))).ToArray();
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException
            or InvalidOperationException)
        {
            ShowWarning($"The upload was not started. {exception.Message}");

            return null;
        }

        if (GameUpload.WhyTwoUploadsWouldSetTheSameBranchLive(uploads) is string whyNotStarted)
        {
            ShowWarning($"The upload was not started. {whyNotStarted}");

            return null;
        }

        return uploads;
    }

    private void ShowWarning(string message)
    {
        MessageBox.Show(this, message, Text, MessageBoxButtons.OK, MessageBoxIcon.Warning);
    }

    private void ShowInformation(string message)
    {
        MessageBox.Show(this, message, Text, MessageBoxButtons.OK, MessageBoxIcon.Information);
    }

    private async Task<ContentFolderSummary[][]?> ContentConfirmedByUserAsync(GameUpload[] uploads,
        CancellationToken stopRequested)
    {
        Image? resultMarkOfLastUpload = _uploadResultMark.Image;
        string resultOfLastUpload = _uploadResultLabel.Text;
        ShowUploadResult(null, "Counting files");
        ContentFolderSummary[][]? content;
        try
        {
            content = await GameUpload.DescribeContentUnlessStoppedAsync(uploads, stopRequested);
        }
        catch (IOException exception)
        {
            if (!IsDisposed)
            {
                ShowUploadResult(resultMarkOfLastUpload, resultOfLastUpload);
                ShowWarning($"The upload was not started. {exception.Message}");
            }

            return null;
        }

        if (IsDisposed)
        {
            return null;
        }

        ShowUploadResult(resultMarkOfLastUpload, resultOfLastUpload);
        if (content is null)
        {
            return null;
        }

        using UploadConfirmationForm confirmation = new UploadConfirmationForm(UploadConfirmation.Question(uploads),
            UploadConfirmation.Details(uploads, content),
            Array.TrueForAll(uploads, upload => upload.UploadsNothing)) { Icon = Icon };

        return confirmation.ShowDialog(this) == DialogResult.OK ? content : null;
    }

    private async Task UploadConfirmedGamesAsync(GameUploader uploader, GameUpload[] uploads,
        ContentFolderSummary[][] confirmedContent, CancellationToken stopRequested)
    {
        ShowUploadResult(null, string.Empty);
        UploadOutcome[] outcomes = Enumerable.Repeat(UploadOutcome.NotStarted, uploads.Length).ToArray();
        string outcomeInResultLine = string.Empty;
        bool triedToStartSteamCmd = false;
        for (int i = 0; i < uploads.Length && !stopRequested.IsCancellationRequested; i++)
        {
            string positionInBatch = uploads.Length == 1 ? string.Empty : $", game {i + 1} of {uploads.Length}";
            if (uploads.Length > 1 && !IsDisposed)
            {
                ShowUploadResult(null, $"Game {i + 1} of {uploads.Length}: {uploads[i].GameName}");
            }

            bool triedToStartSteamCmdForThisGame;
            (outcomes[i], outcomeInResultLine, triedToStartSteamCmdForThisGame) =
                await uploader.UploadUnlessFilesChangedAsync(uploads[i], confirmedContent[i], positionInBatch,
                    stopRequested);
            triedToStartSteamCmd |= triedToStartSteamCmdForThisGame;
        }

        if (IsDisposed)
        {
            return;
        }

        string uploadOrPreview = uploads[0].UploadsNothing ? "Preview build" : "Upload";
        ShowUploadResult(ResultMark(outcomes), uploads.Length == 1
            ? $"{uploadOrPreview} of {uploads[0].GameName} {outcomeInResultLine} at {DateTime.Now:HH:mm}"
            : BatchResultLine.Text(
                uploads.Zip(outcomes, (upload, outcome) => (upload.GameName, outcome)).ToArray(), DateTime.Now));
        if (triedToStartSteamCmd)
        {
            MoveLastBuiltGamesToTopOfList();
        }
    }

    private void MoveLastBuiltGamesToTopOfList()
    {
        bool shownGameIsSelectedInList = ReferenceEquals(_gameList.SelectedItem, _shownGame);
        bool filterHidesShownGame = _shownGame is not null
            && !ListedGames.MatchesFilter(GameListText(_shownGame), _gameFilterBox.Text);
        if (_settings.GameSortOrder == GameSortOrder.LastBuildFirst && shownGameIsSelectedInList
            && !filterHidesShownGame)
        {
            ListGames(_shownGame);
        }
    }

    private bool TrySaveBeforeUpload(AppBuildScript game, out string whyNotSaved)
    {
        if (ReferenceEquals(game, _shownGame))
        {
            return TrySaveShownGame(out whyNotSaved);
        }

        try
        {
            game.Save();
        }
        catch (Exception exception) when (exception is FormatException or IOException or UnauthorizedAccessException)
        {
            whyNotSaved = exception.Message;

            return false;
        }

        whyNotSaved = string.Empty;

        return true;
    }

    private Bitmap ResultMark(UploadOutcome[] outcomes)
    {
        if (outcomes.Contains(UploadOutcome.Stopped))
        {
            return _stoppedMark;
        }

        if (outcomes.Contains(UploadOutcome.Failed))
        {
            return _failureMark;
        }

        return outcomes.Contains(UploadOutcome.NotStarted) ? _stoppedMark : _successMark;
    }

    private void DeleteScriptCopies(string scriptCopiesFolder)
    {
        try
        {
            if (Directory.Exists(scriptCopiesFolder))
            {
                Directory.Delete(scriptCopiesFolder, true);
            }
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            AppendLog($"The script copies in {scriptCopiesFolder} were not deleted. {exception.Message}");
        }
    }

    private void AppendLogFromAnyThread(string line)
    {
        if (IsDisposed || !IsHandleCreated)
        {
            return;
        }

        try
        {
            BeginInvoke(() => AppendLog(line));
        }
        catch (InvalidOperationException)
        {
            return;
        }
    }

    private void AppendLog(string text)
    {
        if (IsDisposed)
        {
            return;
        }

        _logBox.AppendText(text + Environment.NewLine);
    }

    private void SaveEditsAndSettingsOrCancelClosing(FormClosingEventArgs closing)
    {
        _depotGrid.EndEdit();
        if (_shownGame is not null && HasUnsavedEdits(_shownGame) && !TrySaveShownGame(out string whyNotSaved)
            && MessageBox.Show(this,
                $"{EditsNotSavedMessage(_shownGame, whyNotSaved)} Close the window and lose the edits?", Text,
                MessageBoxButtons.YesNo, MessageBoxIcon.Warning) != DialogResult.Yes)
        {
            closing.Cancel = true;

            return;
        }

        _uploadCancellation?.Cancel();
        SaveSettings();
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            _namesOfIcons.Dispose();
            _signInConsole?.Dispose();
        }

        base.Dispose(disposing);
    }
}
