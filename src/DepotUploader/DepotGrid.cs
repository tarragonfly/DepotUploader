namespace DepotUploader;

internal sealed class DepotGrid : DataGridView
{
    private const int ContentFolderColumn = 1;
    private const int BrowseContentFolderColumn = 2;
    private const int ContentSummaryColumn = 3;
    private const int RemoveDepotColumn = 4;
    private const int IconMargin = 3;
    private const string BrowseContentFolderButtonName = "Choose content folder";
    private const string RemoveDepotButtonName = "Remove depot";

    private readonly Bitmap _warningMark = EmbeddedIcon.StatusMark("warning", ThemeColors.WarningFill);
    private readonly Bitmap _folderIcon = EmbeddedIcon.LargestThatFits("folder", WindowTheme.LineHeight);
    private readonly Bitmap _trashIcon = EmbeddedIcon.LargestThatFits("trash", WindowTheme.LineHeight);

    private AppBuildScript? _game;

    public DepotGrid()
    {
        RowTemplate.Height = WindowTheme.ControlHeight;
        AllowUserToAddRows = false;
        AllowUserToDeleteRows = false;
        RowHeadersVisible = false;
        SelectionMode = DataGridViewSelectionMode.FullRowSelect;
        MultiSelect = false;
        ColumnHeadersHeightSizeMode = DataGridViewColumnHeadersHeightSizeMode.AutoSize;
        Columns.Add(new DataGridViewTextBoxColumn
        {
            HeaderText = "Depot",
            ReadOnly = true,
            AutoSizeMode = DataGridViewAutoSizeColumnMode.AllCells,
        });
        Columns.Add(new DataGridViewTextBoxColumn
        {
            HeaderText = "Content folder",
            AutoSizeMode = DataGridViewAutoSizeColumnMode.Fill,
        });
        Columns.Add(NewIconButtonColumn(BrowseContentFolderButtonName, _folderIcon));
        Columns.Add(new DataGridViewTextBoxColumn
        {
            HeaderText = "Contents",
            ReadOnly = true,
            AutoSizeMode = DataGridViewAutoSizeColumnMode.AllCells,
            DefaultCellStyle = new DataGridViewCellStyle
            {
                Padding = new Padding(_warningMark.Width + 2 * IconMargin, 0, 0, 0),
            },
        });
        Columns.Add(NewIconButtonColumn(RemoveDepotButtonName, _trashIcon));
    }

    public event Action? ContentFolderEdited;

    public event Action<DepotBuildScript>? RemoveDepotClicked;

    public bool HasUnsavedContentFolders()
    {
        return Rows.Cast<DataGridViewRow>().Any(HasUnsavedContentFolder);
    }

    public void ShowDepotsOf(AppBuildScript? game)
    {
        _game = null;
        Rows.Clear();
        _game = game;
        if (game is null)
        {
            return;
        }

        foreach (DepotBuildScript depot in game.Depots)
        {
            AddRow(depot);
        }
    }

    public void AddRowAndSelectItsContentFolder(DepotBuildScript depot)
    {
        CurrentCell = AddRow(depot).Cells[ContentFolderColumn];
    }

    public void RemoveRowOf(DepotBuildScript depot)
    {
        Rows.Remove(Rows.Cast<DataGridViewRow>().First(row => ReferenceEquals(DepotInRow(row), depot)));
    }

    public void CopyEditedContentFoldersToDepots()
    {
        foreach (DataGridViewRow row in Rows)
        {
            if (HasUnsavedContentFolder(row))
            {
                DepotInRow(row).ContentFolder = ContentFolderInRow(row).Trim();
            }
        }
    }

    public void ShowSavedContentFolders()
    {
        foreach (DataGridViewRow row in Rows)
        {
            if (HasUnsavedContentFolder(row))
            {
                row.Cells[ContentFolderColumn].Value = DepotInRow(row).ContentFolder;
                ShowContentSummary(row);
            }
        }
    }

    protected override void OnCellEndEdit(DataGridViewCellEventArgs e)
    {
        base.OnCellEndEdit(e);
        if (_game is not null)
        {
            ShowContentSummary(Rows[e.RowIndex]);
            ContentFolderEdited?.Invoke();
        }
    }

    protected override void OnCellContentClick(DataGridViewCellEventArgs e)
    {
        base.OnCellContentClick(e);
        if (e.RowIndex < 0)
        {
            return;
        }

        DataGridViewRow row = Rows[e.RowIndex];
        if (e.ColumnIndex == BrowseContentFolderColumn)
        {
            BrowseContentFolder(row);
        }
        else if (e.ColumnIndex == RemoveDepotColumn)
        {
            RemoveDepotClicked?.Invoke(DepotInRow(row));
        }
    }

    protected override void OnEditingControlShowing(DataGridViewEditingControlShowingEventArgs e)
    {
        base.OnEditingControlShowing(e);
        if (WindowTheme.DrawsControls)
        {
            e.CellStyle.BackColor = WindowTheme.Colors.EditedTextFieldFill;
            e.CellStyle.ForeColor = WindowTheme.Colors.TextFieldText;
        }
    }

    protected override void OnCellPainting(DataGridViewCellPaintingEventArgs e)
    {
        base.OnCellPainting(e);
        if (e.RowIndex < 0)
        {
            return;
        }

        if (e.ColumnIndex is BrowseContentFolderColumn or RemoveDepotColumn)
        {
            DataGridViewPaintParts partsDrawnByTheGrid =
                DataGridViewPaintParts.All & ~DataGridViewPaintParts.ContentForeground;
            if (WindowTheme.DrawsControls)
            {
                partsDrawnByTheGrid &= ~DataGridViewPaintParts.ContentBackground;
            }

            e.Paint(e.ClipBounds, partsDrawnByTheGrid);
            DrawIconButton(e);
            e.Handled = true;
        }
        else if (e.ColumnIndex == ContentSummaryColumn && e.Value is ContentFolderSummary { HasFiles: false })
        {
            e.Paint(e.ClipBounds, DataGridViewPaintParts.All);
            e.Graphics.DrawImage(_warningMark, new Rectangle(e.CellBounds.Left + IconMargin,
                e.CellBounds.Top + (e.CellBounds.Height - _warningMark.Height) / 2, _warningMark.Width,
                _warningMark.Height));
            e.Handled = true;
        }
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            _warningMark.Dispose();
            _folderIcon.Dispose();
            _trashIcon.Dispose();
        }

        base.Dispose(disposing);
    }

    private static DataGridViewButtonColumn NewIconButtonColumn(string buttonName, Bitmap icon)
    {
        return new DataGridViewButtonColumn
        {
            HeaderText = string.Empty,
            Text = buttonName,
            UseColumnTextForButtonValue = true,
            AutoSizeMode = DataGridViewAutoSizeColumnMode.None,
            Resizable = DataGridViewTriState.False,
            Width = icon.Width + 4 * IconMargin,
        };
    }

    private static DepotBuildScript DepotInRow(DataGridViewRow row)
    {
        return (DepotBuildScript)row.Tag!;
    }

    private static string ContentFolderInRow(DataGridViewRow row)
    {
        return row.Cells[ContentFolderColumn].Value as string ?? string.Empty;
    }

    private static bool HasUnsavedContentFolder(DataGridViewRow row)
    {
        return ContentFolderInRow(row) != DepotInRow(row).ContentFolder;
    }

    private DataGridViewRow AddRow(DepotBuildScript depot)
    {
        DataGridViewRow row = Rows[Rows.Add(depot.DepotId, depot.ContentFolder)];
        row.Tag = depot;
        row.Cells[BrowseContentFolderColumn].ToolTipText = BrowseContentFolderButtonName;
        row.Cells[RemoveDepotColumn].ToolTipText = RemoveDepotButtonName;
        ShowContentSummary(row);

        return row;
    }

    private void BrowseContentFolder(DataGridViewRow row)
    {
        string? pickedFolder = FolderPicker.PickFolder(FindForm()!,
            $"Choose the build folder to upload to depot {DepotInRow(row).DepotId}",
            _game!.AbsoluteContentFolder(DepotInRow(row), ContentFolderInRow(row)));
        if (pickedFolder is not null)
        {
            row.Cells[ContentFolderColumn].Value = pickedFolder;
            ShowContentSummary(row);
            ContentFolderEdited?.Invoke();
        }
    }

#pragma warning disable TF5002 // WinForms reports exceptions from async void, and a discarded Task would hide them.
    private async void ShowContentSummary(DataGridViewRow row)
#pragma warning restore TF5002
    {
        string folder = ContentFolderInRow(row);
        string absoluteFolder = _game!.AbsoluteContentFolder(DepotInRow(row), folder);
        row.Cells[ContentSummaryColumn].Value = "Counting files...";
        ContentFolderSummary summary =
            await Task.Run(() => ContentFolderSummary.DescribeOrGiveReadError(absoluteFolder));
        if (IsDisposed || row.DataGridView is null || ContentFolderInRow(row) != folder)
        {
            return;
        }

        row.Cells[ContentSummaryColumn].Value = summary;
    }

    private void DrawIconButton(DataGridViewCellPaintingEventArgs cell)
    {
        bool choosesContentFolder = cell.ColumnIndex == BrowseContentFolderColumn;
        Bitmap icon = choosesContentFolder ? _folderIcon : _trashIcon;
        Color iconColor = SystemColors.ControlText;
        if (WindowTheme.DrawsControls)
        {
            ThemeColors colors = WindowTheme.Colors;
            bool mouseIsOver = cell.CellBounds.Contains(PointToClient(MousePosition));
            bool isHeldDown = mouseIsOver && MouseButtons == MouseButtons.Left;
            Color fill = isHeldDown ? colors.SelectedFill : colors.ButtonFill;
            if (mouseIsOver && !isHeldDown)
            {
                fill = ThemeColors.FillUnderMouse(fill, colors.ButtonText);
            }

            bool hasKeyboardFocus = Focused && CurrentCellAddress.X == cell.ColumnIndex
                && CurrentCellAddress.Y == cell.RowIndex && WindowTheme.KeyboardFocusIsShownIn(this);
            RoundedBox.Draw(cell.Graphics, Rectangle.Inflate(cell.CellBounds, -2, -2), WindowTheme.CornerRadius,
                fill, hasKeyboardFocus ? colors.SelectedText : colors.Outline);
            iconColor = choosesContentFolder ? colors.FolderIcon : colors.ButtonText;
            if (isHeldDown)
            {
                iconColor = colors.SelectedText;
            }
        }

        Point iconTopLeft = new Point(cell.CellBounds.Left + (cell.CellBounds.Width - icon.Width) / 2,
            cell.CellBounds.Top + (cell.CellBounds.Height - icon.Height) / 2);
        EmbeddedIcon.Draw(cell.Graphics, icon, iconTopLeft, iconColor);
    }
}
