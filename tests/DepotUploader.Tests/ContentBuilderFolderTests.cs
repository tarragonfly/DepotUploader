namespace DepotUploader.Tests;

public class ContentBuilderFolderTests
{
    [TestCase("", "Choose the ContentBuilder folder")]
    [TestCase("C:\\sdk|tools", "is not a folder path")]
    [TestCase("sdk:tools", "is not a folder path")]
    public void OpenWhenItHasSteamCmd_ExplainsWhyATextIsNotAContentBuilderFolder(string typedFolderPath, string reason)
    {
        ContentBuilderFolder? contentBuilder =
            ContentBuilderFolder.OpenWhenItHasSteamCmd(typedFolderPath, out string whyNotOpened);

        Assert.That(contentBuilder, Is.Null);
        Assert.That(whyNotOpened, Does.Contain(reason));
    }

    [Test]
    public void OpenWhenItHasSteamCmd_OpensTheFolderOnlyWhenSteamCmdIsInIt()
    {
        using TemporaryContentBuilderFolder folder = new TemporaryContentBuilderFolder();

        Assert.That(ContentBuilderFolder.OpenWhenItHasSteamCmd(folder.ContentBuilderPath, out string whyNotOpened),
            Is.Null);
        Assert.That(whyNotOpened, Does.StartWith("steamcmd.exe was not found at "));

        Directory.CreateDirectory(Path.Combine(folder.ContentBuilderPath, "builder"));
        File.WriteAllText(Path.Combine(folder.ContentBuilderPath, "builder", "steamcmd.exe"), string.Empty);

        Assert.That(ContentBuilderFolder.OpenWhenItHasSteamCmd(folder.ContentBuilderPath, out whyNotOpened),
            Is.Not.Null);
        Assert.That(whyNotOpened, Is.Empty);
    }

    [Test]
    public void LoadAppBuildScripts_ListsOnlyScriptsNamedAfterAnAppId()
    {
        using TemporaryContentBuilderFolder folder = new TemporaryContentBuilderFolder();
        folder.WriteAppAndDepotScriptsLikeSteamPipeGui("100010", "100011", "E:\\content\\FirstGame");
        folder.WriteAppAndDepotScriptsLikeSteamPipeGui("100020", "100021", "E:\\content\\SecondGame_Windows");
        folder.WriteScript("app_build_100040.vdf",
            "\"appbuild\" { \"appid\" \"100040\" \"depots\" { \"100041\" \"missing.vdf\" } }");

        List<AppBuildScript> games = new ContentBuilderFolder(folder.ContentBuilderPath)
            .LoadAppBuildScripts(out List<string> scriptLoadErrors);

        Assert.That(scriptLoadErrors, Is.Empty);
        Assert.That(games.Select(game => game.AppId), Is.EqualTo(new[] { "100010", "100020" }));
        Assert.That(games[0].Description, Is.EqualTo("1.0 hotfix 1"));
        Assert.That(games[0].Depots[0].DepotId, Is.EqualTo("100011"));
        Assert.That(games[0].Depots[0].ContentFolder, Is.EqualTo("E:\\content\\FirstGame"));
    }

    [Test]
    public void LoadAppBuildScripts_LoadsTheOtherGamesWhenOneScriptCannotBeRead()
    {
        using TemporaryContentBuilderFolder folder = new TemporaryContentBuilderFolder();
        folder.WriteAppAndDepotScriptsLikeSteamPipeGui("100010", "100011", "E:\\content\\FirstGame");
        folder.WriteScript("app_999.vdf", "\"appbuild\" { \"appid\" \"999\" \"depots\" { \"1000\" \"missing.vdf\" } }");

        List<AppBuildScript> games = new ContentBuilderFolder(folder.ContentBuilderPath)
            .LoadAppBuildScripts(out List<string> scriptLoadErrors);

        Assert.That(games.Select(game => game.AppId), Is.EqualTo(new[] { "100010" }));
        Assert.That(scriptLoadErrors, Has.Exactly(1).StartsWith("app_999.vdf: "));
    }

    [Test]
    public void LoadAppBuildScripts_LoadsTheOtherGamesWhenADepotScriptPathIsNotAPath()
    {
        using TemporaryContentBuilderFolder folder = new TemporaryContentBuilderFolder();
        folder.WriteAppAndDepotScriptsLikeSteamPipeGui("100010", "100011", "E:\\content\\FirstGame");
        folder.WriteScript("app_999.vdf", "\"appbuild\" { \"appid\" \"999\" \"depots\" { \"1000\" \"depot|1000.vdf\" } }");

        List<AppBuildScript> games = new ContentBuilderFolder(folder.ContentBuilderPath)
            .LoadAppBuildScripts(out List<string> scriptLoadErrors);

        Assert.That(games.Select(game => game.AppId), Is.EqualTo(new[] { "100010" }));
        Assert.That(scriptLoadErrors, Has.Exactly(1).StartsWith("app_999.vdf: "));
    }

    [Test]
    public void Save_KeepsTheCreationTimeOfTheAppScript()
    {
        using TemporaryContentBuilderFolder folder = new TemporaryContentBuilderFolder();
        string appScriptPath = folder.WriteAppAndDepotScriptsLikeSteamPipeGui("100010", "100011", "E:\\old");
        DateTime creationTime = new DateTime(2025, 3, 1, 12, 0, 0, DateTimeKind.Utc);
        File.SetCreationTimeUtc(appScriptPath, creationTime);
        AppBuildScript game = AppBuildScript.Load(appScriptPath);

        game.Description = "1.1";
        game.Save();

        Assert.That(AppBuildScript.Load(appScriptPath).Description, Is.EqualTo("1.1"));
        Assert.That(game.FileCreationTimeUtc, Is.EqualTo(creationTime));
    }

    [Test]
    public void Save_WritesTheEditedValuesAndKeepsTheOtherKeys()
    {
        using TemporaryContentBuilderFolder folder = new TemporaryContentBuilderFolder();
        string appScriptPath = folder.WriteAppAndDepotScriptsLikeSteamPipeGui("100010", "100011", "E:\\old");
        AppBuildScript game = AppBuildScript.Load(appScriptPath);

        game.Description = "1.1";
        game.LiveBranch = "beta";
        game.UploadsNothing = true;
        game.Depots[0].ContentFolder = "D:\\Builds\\FirstGame_1_1";
        game.Save();

        AppBuildScript reread = AppBuildScript.Load(appScriptPath);
        Assert.That(reread.Description, Is.EqualTo("1.1"));
        Assert.That(reread.LiveBranch, Is.EqualTo("beta"));
        Assert.That(reread.UploadsNothing, Is.True);
        Assert.That(reread.Depots[0].ContentFolder, Is.EqualTo("D:\\Builds\\FirstGame_1_1"));
        KeyValuesNode depotRoot = KeyValuesText.Parse(File.ReadAllText(reread.Depots[0].FilePath));
        Assert.That(depotRoot.GetValue("FileExclusion"), Is.EqualTo("*.pdb"));
        Assert.That(depotRoot.FindChild("FileMapping")!.GetValue("LocalPath"), Is.EqualTo("*"));
        Assert.That(KeyValuesText.Parse(File.ReadAllText(appScriptPath)).GetValue("buildoutput"),
            Is.EqualTo(Path.Combine(folder.ContentBuilderPath, "output")));
    }

    [Test]
    public void Save_WritesNoFileWhenAValueCannotBeWritten()
    {
        using TemporaryContentBuilderFolder folder = new TemporaryContentBuilderFolder();
        string appScriptPath = folder.WriteAppAndDepotScriptsLikeSteamPipeGui("100010", "100011", "E:\\old");
        string appTextBefore = File.ReadAllText(appScriptPath);
        AppBuildScript game = AppBuildScript.Load(appScriptPath);

        game.Description = "1.1";
        game.Depots[0].ContentFolder = "E:\\bad\"folder";

        Assert.That(() => game.Save(), Throws.TypeOf<FormatException>());
        Assert.That(File.ReadAllText(appScriptPath), Is.EqualTo(appTextBefore));
    }

    [Test]
    public void CreateAppBuildScript_WritesScriptsThatLoadAgain()
    {
        using TemporaryContentBuilderFolder folder = new TemporaryContentBuilderFolder();
        ContentBuilderFolder contentBuilder = new ContentBuilderFolder(folder.ContentBuilderPath);

        contentBuilder.CreateAppBuildScript("100030", new[] { "100031", "100032" });

        AppBuildScript game = contentBuilder.LoadAppBuildScripts(out _).Single();
        Assert.That(game.AppId, Is.EqualTo("100030"));
        Assert.That(game.UploadsNothing, Is.False);
        Assert.That(game.Depots.Select(depot => depot.DepotId), Is.EqualTo(new[] { "100031", "100032" }));
        Assert.That(game.Depots.Select(depot => depot.ContentFolder), Is.All.Empty);
    }

    [Test]
    public void CreateAppBuildScript_RefusesAnAppIdThatAlreadyHasAScript()
    {
        using TemporaryContentBuilderFolder folder = new TemporaryContentBuilderFolder();
        folder.WriteAppAndDepotScriptsLikeSteamPipeGui("100010", "100011", "E:\\content");
        ContentBuilderFolder contentBuilder = new ContentBuilderFolder(folder.ContentBuilderPath);

        Assert.That(() => contentBuilder.CreateAppBuildScript("100010", new[] { "100012" }),
            Throws.TypeOf<InvalidOperationException>());
        Assert.That(File.Exists(Path.Combine(folder.ScriptsPath, "depot_100012.vdf")), Is.False);
    }

    [Test]
    public void CreateAppBuildScript_LeavesNoDepotScriptWhenTheAppScriptCannotBeWritten()
    {
        using TemporaryContentBuilderFolder folder = new TemporaryContentBuilderFolder();
        Directory.CreateDirectory(Path.Combine(folder.ScriptsPath, "app_100030.vdf"));
        ContentBuilderFolder contentBuilder = new ContentBuilderFolder(folder.ContentBuilderPath);

        Assert.That(() => contentBuilder.CreateAppBuildScript("100030", new[] { "100031", "100032" }),
            Throws.InstanceOf<IOException>().Or.InstanceOf<UnauthorizedAccessException>());

        Assert.That(Directory.GetFiles(folder.ScriptsPath), Is.Empty);
    }

    [TestCase("..", "{name}")]
    [TestCase("..", "{name}\\")]
    [TestCase("..", "{name}/")]
    [TestCase("..", ".\\{name}")]
    [TestCase("..", "{drive}{name}")]
    [TestCase(".", "..\\{name}")]
    [TestCase(".", ".")]
    [TestCase(".", "{pathFromDriveRoot}")]
    public void CreateAppBuildScript_WritesDepotPathsThatLoadAgainWhenTheContentBuilderFolderIsRelative(
        string currentFolder, string typedFolder)
    {
        using TemporaryContentBuilderFolder folder = new TemporaryContentBuilderFolder();

        RunWithRelativeContentBuilderFolder(folder, currentFolder, typedFolder, contentBuilder =>
        {
            contentBuilder.CreateAppBuildScript("100030", new[] { "100031", "100032" });

            List<AppBuildScript> games = contentBuilder.LoadAppBuildScripts(out List<string> scriptLoadErrors);
            Assert.That(scriptLoadErrors, Is.Empty);
            Assert.That(games.Single().Depots.Select(depot => depot.DepotId),
                Is.EqualTo(new[] { "100031", "100032" }));
        });

        KeyValuesNode appScript = KeyValuesText.Parse(
            File.ReadAllText(Path.Combine(folder.ScriptsPath, "app_100030.vdf")));
        Assert.That(appScript.FindChild("depots")!.Children!.Select(depot => depot.Value), Is.EqualTo(new[]
        {
            Path.Combine(folder.ScriptsPath, "depot_100031.vdf"),
            Path.Combine(folder.ScriptsPath, "depot_100032.vdf"),
        }));
    }

    [TestCase("..", "{name}")]
    [TestCase("..", "{name}\\")]
    [TestCase("..", "{drive}{name}")]
    [TestCase(".", "..\\{name}")]
    [TestCase(".", ".")]
    [TestCase(".", "{pathFromDriveRoot}")]
    public void CreateAppBuildScript_WritesTheBuildOutputFolderOfARelativeContentBuilderFolder(
        string currentFolder, string typedFolder)
    {
        using TemporaryContentBuilderFolder folder = new TemporaryContentBuilderFolder();

        RunWithRelativeContentBuilderFolder(folder, currentFolder, typedFolder,
            contentBuilder => contentBuilder.CreateAppBuildScript("100030", new[] { "100031" }));

        string appScriptPath = Path.Combine(folder.ScriptsPath, "app_100030.vdf");
        string outputFolder = Path.Combine(folder.ContentBuilderPath, "output");
        Assert.That(KeyValuesText.Parse(File.ReadAllText(appScriptPath)).GetValue("buildoutput"),
            Is.EqualTo(outputFolder));
        Assert.That(AppBuildScript.Load(Path.Combine(folder.ScriptsPath, "app_100030.vdf")).BuildLogPath,
            Is.EqualTo(Path.Combine(outputFolder, "app_build_100030.log")));
    }

    [Test]
    public void CreateAppBuildScript_WritesAnAbsoluteContentBuilderFolderAsItWasTyped()
    {
        using TemporaryContentBuilderFolder folder = new TemporaryContentBuilderFolder();
        string typedFolder = folder.ContentBuilderPath.Replace('\\', '/') + "/scripts/..";

        new ContentBuilderFolder(typedFolder).CreateAppBuildScript("100030", new[] { "100031" });

        KeyValuesNode appScript = KeyValuesText.Parse(
            File.ReadAllText(Path.Combine(folder.ScriptsPath, "app_100030.vdf")));
        Assert.That(appScript.GetValue("buildoutput"), Is.EqualTo(Path.Combine(typedFolder, "output")));
        Assert.That(appScript.FindChild("depots")!.GetValue("100031"),
            Is.EqualTo(Path.Combine(typedFolder, "scripts", "depot_100031.vdf")));
    }

    [Test]
    public void SteamCmdPath_IsAFullPathWhenTheContentBuilderFolderIsRelative()
    {
        using TemporaryContentBuilderFolder folder = new TemporaryContentBuilderFolder();

        RunWithRelativeContentBuilderFolder(folder, "..", "{name}", contentBuilder =>
            Assert.That(contentBuilder.SteamCmdPath,
                Is.EqualTo(Path.Combine(folder.ContentBuilderPath, "builder", "steamcmd.exe"))));
    }

    [Test]
    public void CreateAppBuildScript_KeepsWritingToTheSameFolderAfterTheCurrentFolderChanges()
    {
        using TemporaryContentBuilderFolder folder = new TemporaryContentBuilderFolder();
        using TemporaryContentBuilderFolder otherFolder = new TemporaryContentBuilderFolder();

        RunWithRelativeContentBuilderFolder(folder, ".", ".", contentBuilder =>
        {
            Environment.CurrentDirectory = otherFolder.ContentBuilderPath;
            contentBuilder.CreateAppBuildScript("100030", new[] { "100031" });

            Assert.That(contentBuilder.LoadAppBuildScripts(out _).Single().AppId, Is.EqualTo("100030"));
        });

        Assert.That(Directory.GetFiles(folder.ScriptsPath), Has.Length.EqualTo(2));
        Assert.That(Directory.GetFiles(otherFolder.ScriptsPath), Is.Empty);
    }

    [Test]
    public void LoadAppBuildScripts_GivesTheSameFullFilePathForEverySpellingOfTheFolder()
    {
        using TemporaryContentBuilderFolder folder = new TemporaryContentBuilderFolder();
        folder.WriteAppAndDepotScriptsLikeSteamPipeGui("100030", "100031", string.Empty);
        string appScriptPath = Path.Combine(folder.ScriptsPath, "app_100030.vdf");

        RunWithRelativeContentBuilderFolder(folder, "..", "{name}/", contentBuilder =>
            Assert.That(contentBuilder.LoadAppBuildScripts(out _).Single().FullFilePath, Is.EqualTo(appScriptPath)));
        foreach (string typedFolder in new[]
                 {
                     folder.ContentBuilderPath, folder.ContentBuilderPath.Replace('\\', '/'),
                     folder.ContentBuilderPath + "\\scripts\\..",
                 })
        {
            Assert.That(new ContentBuilderFolder(typedFolder).LoadAppBuildScripts(out _).Single().FullFilePath,
                Is.EqualTo(appScriptPath));
        }
    }

    private static void RunWithRelativeContentBuilderFolder(TemporaryContentBuilderFolder folder,
        string currentFolder, string typedFolder, Action<ContentBuilderFolder> test)
    {
        string drive = folder.ContentBuilderPath.Substring(0, 2);
        string currentDirectoryBefore = Environment.CurrentDirectory;
        Environment.CurrentDirectory = Path.GetFullPath(Path.Combine(folder.ContentBuilderPath, currentFolder));
        try
        {
            test(new ContentBuilderFolder(typedFolder
                .Replace("{name}", Path.GetFileName(folder.ContentBuilderPath))
                .Replace("{drive}", drive)
                .Replace("{pathFromDriveRoot}", folder.ContentBuilderPath.Substring(drive.Length))));
        }
        finally
        {
            Environment.CurrentDirectory = currentDirectoryBefore;
        }
    }

    [Test]
    public void MoveToRemovedGameScriptsFolder_TakesTheGameOffTheListAndMovingTheFilesBackListsItAgain()
    {
        using TemporaryContentBuilderFolder folder = new TemporaryContentBuilderFolder();
        folder.WriteAppAndDepotScriptsLikeSteamPipeGui("100010", "100011", "E:\\content\\FirstGame");
        folder.WriteAppAndDepotScriptsLikeSteamPipeGui("100020", "100021", "E:\\content\\SecondGame");
        ContentBuilderFolder contentBuilder = new ContentBuilderFolder(folder.ContentBuilderPath);
        List<AppBuildScript> games = contentBuilder.LoadAppBuildScripts(out _);

        List<string> scriptPaths = contentBuilder.AppScriptAndDepotScriptsOnlyItUses(games[0].FilePath,
            games[0].AppId);
        contentBuilder.MoveToRemovedGameScriptsFolder(scriptPaths);

        Assert.That(scriptPaths.Select(Path.GetFileName), Is.EqualTo(new[] { "app_100010.vdf", "depot_100011.vdf" }));
        Assert.That(contentBuilder.LoadAppBuildScripts(out List<string> scriptLoadErrors).Select(game => game.AppId),
            Is.EqualTo(new[] { "100020" }));
        Assert.That(scriptLoadErrors, Is.Empty);

        foreach (string scriptPath in scriptPaths)
        {
            File.Move(Path.Combine(contentBuilder.RemovedGameScriptsFolder, Path.GetFileName(scriptPath)), scriptPath);
        }

        Assert.That(contentBuilder.LoadAppBuildScripts(out _).Select(game => game.AppId),
            Is.EqualTo(new[] { "100010", "100020" }));
    }

    [Test]
    public void AppScriptAndDepotScriptsOnlyItUses_LeavesOutADepotScriptOutsideTheScriptsFolder()
    {
        using TemporaryContentBuilderFolder folder = new TemporaryContentBuilderFolder();
        File.WriteAllText(Path.Combine(folder.ContentBuilderPath, "depot_100012.vdf"),
            "\"DepotBuildConfig\" { \"DepotID\" \"100012\" }");
        string appScriptPath = folder.WriteScript("app_100010.vdf",
            "\"appbuild\" { \"appid\" \"100010\" \"depots\" { \"100012\" \"..\\depot_100012.vdf\" } }");

        Assert.That(new ContentBuilderFolder(folder.ContentBuilderPath)
                .AppScriptAndDepotScriptsOnlyItUses(appScriptPath, "100010"),
            Is.EqualTo(new[] { appScriptPath }));
    }

    [Test]
    public void AppScriptAndDepotScriptsOnlyItUses_LeavesOutADepotScriptThatAnAppScriptWithAMissingDepotUses()
    {
        using TemporaryContentBuilderFolder folder = new TemporaryContentBuilderFolder();
        string appScriptPath = folder.WriteAppAndDepotScriptsLikeSteamPipeGui("100010", "100011",
            "E:\\content\\FirstGame");
        folder.WriteScript("app_build_100020.vdf", "\"appbuild\" { \"appid\" \"100020\" \"depots\" { "
            + "\"100011\" \"DEPOT_100011.vdf\" \"100021\" \"missing.vdf\" } }");

        Assert.That(new ContentBuilderFolder(folder.ContentBuilderPath)
                .AppScriptAndDepotScriptsOnlyItUses(appScriptPath, "100010"),
            Is.EqualTo(new[] { appScriptPath }));
    }

    [Test]
    public void AppScriptAndDepotScriptsOnlyItUses_LeavesOutAnotherAppScriptWrittenAsADepotScript()
    {
        using TemporaryContentBuilderFolder folder = new TemporaryContentBuilderFolder();
        folder.WriteAppAndDepotScriptsLikeSteamPipeGui("100020", "100021", "E:\\content\\SecondGame");
        string appScriptPath = folder.WriteScript("app_100010.vdf",
            "\"appbuild\" { \"appid\" \"100010\" \"depots\" { \"100011\" \"app_100020.vdf\" } }");

        Assert.That(new ContentBuilderFolder(folder.ContentBuilderPath)
                .AppScriptAndDepotScriptsOnlyItUses(appScriptPath, "100010"),
            Is.EqualTo(new[] { appScriptPath }));
    }

    [Test]
    public void AppScriptAndDepotScriptsOnlyItUses_LeavesOutEveryDepotScriptWhenAnotherScriptCannotBeRead()
    {
        using TemporaryContentBuilderFolder folder = new TemporaryContentBuilderFolder();
        string appScriptPath = folder.WriteAppAndDepotScriptsLikeSteamPipeGui("100010", "100011",
            "E:\\content\\FirstGame");
        folder.WriteScript("app_100020.vdf", "\"appbuild\" { \"appid\" \"100020\" \"depots\" {");

        Assert.That(new ContentBuilderFolder(folder.ContentBuilderPath)
                .AppScriptAndDepotScriptsOnlyItUses(appScriptPath, "100010"),
            Is.EqualTo(new[] { appScriptPath }));
    }

    [Test]
    public void AppScriptAndDepotScriptsOnlyItUses_RefusesAnAppScriptWhoseAppIdChangedOnDisk()
    {
        using TemporaryContentBuilderFolder folder = new TemporaryContentBuilderFolder();
        folder.WriteAppAndDepotScriptsLikeSteamPipeGui("100020", "100021", "E:\\content\\SecondGame");
        string appScriptPath = folder.WriteScript("app_100010.vdf",
            "\"appbuild\" { \"appid\" \"100020\" \"depots\" { \"100021\" \"depot_100021.vdf\" } }");

        Assert.That(() => new ContentBuilderFolder(folder.ContentBuilderPath)
                .AppScriptAndDepotScriptsOnlyItUses(appScriptPath, "100010"),
            Throws.TypeOf<InvalidOperationException>());
    }

    [Test]
    public void AppScriptAndDepotScriptsOnlyItUses_RefusesAFileThatAnotherScriptUsesAsADepotScript()
    {
        using TemporaryContentBuilderFolder folder = new TemporaryContentBuilderFolder();
        string depotScriptNamedLikeAnAppScript = folder.WriteScript("app_100011.vdf",
            "\"DepotBuildConfig\" { \"DepotID\" \"100011\" }");
        folder.WriteScript("app_100010.vdf",
            "\"appbuild\" { \"appid\" \"100010\" \"depots\" { \"100011\" \"app_100011.vdf\" } }");

        Assert.That(() => new ContentBuilderFolder(folder.ContentBuilderPath)
                .AppScriptAndDepotScriptsOnlyItUses(depotScriptNamedLikeAnAppScript, string.Empty),
            Throws.TypeOf<InvalidOperationException>());
    }

    [Test]
    public void MoveToRemovedGameScriptsFolder_MovesNothingWhenTheFolderAlreadyHasAScriptOfThatName()
    {
        using TemporaryContentBuilderFolder folder = new TemporaryContentBuilderFolder();
        folder.WriteAppAndDepotScriptsLikeSteamPipeGui("100010", "100011", "E:\\content\\FirstGame");
        ContentBuilderFolder contentBuilder = new ContentBuilderFolder(folder.ContentBuilderPath);
        AppBuildScript game = contentBuilder.LoadAppBuildScripts(out _).Single();
        Directory.CreateDirectory(contentBuilder.RemovedGameScriptsFolder);
        File.WriteAllText(Path.Combine(contentBuilder.RemovedGameScriptsFolder, "depot_100011.vdf"), "earlier removal");

        Assert.That(() => contentBuilder.MoveToRemovedGameScriptsFolder(
                contentBuilder.AppScriptAndDepotScriptsOnlyItUses(game.FilePath, game.AppId)),
            Throws.TypeOf<InvalidOperationException>());

        Assert.That(contentBuilder.LoadAppBuildScripts(out _).Select(listedGame => listedGame.AppId),
            Is.EqualTo(new[] { "100010" }));
        Assert.That(Directory.GetFiles(contentBuilder.RemovedGameScriptsFolder).Select(Path.GetFileName),
            Is.EqualTo(new[] { "depot_100011.vdf" }));
    }

    [Test]
    public void MoveToRemovedGameScriptsFolder_MovesTheAppScriptBackWhenADepotScriptCannotBeMoved()
    {
        using TemporaryContentBuilderFolder folder = new TemporaryContentBuilderFolder();
        folder.WriteAppAndDepotScriptsLikeSteamPipeGui("100010", "100011", "E:\\content\\FirstGame");
        ContentBuilderFolder contentBuilder = new ContentBuilderFolder(folder.ContentBuilderPath);
        AppBuildScript game = contentBuilder.LoadAppBuildScripts(out _).Single();
        List<string> scriptPaths = contentBuilder.AppScriptAndDepotScriptsOnlyItUses(game.FilePath, game.AppId);

        using (new FileStream(game.Depots[0].FilePath, FileMode.Open, FileAccess.Read, FileShare.None))
        {
            Assert.That(() => contentBuilder.MoveToRemovedGameScriptsFolder(scriptPaths),
                Throws.InstanceOf<IOException>());
        }

        Assert.That(contentBuilder.LoadAppBuildScripts(out _).Select(listedGame => listedGame.AppId),
            Is.EqualTo(new[] { "100010" }));
        Assert.That(Directory.GetFiles(contentBuilder.RemovedGameScriptsFolder), Is.Empty);
    }
}
