namespace DepotUploader.Tests;

public class GameUploaderTests
{
    [Test]
    public async Task UploadUnlessFilesChangedAsync_DoesNotStartSteamCmdWhenAFileChangedAfterTheConfirmation()
    {
        using TemporaryContentBuilderFolder folder = new TemporaryContentBuilderFolder();
        GameUpload upload = WriteGameAndReadUpload(folder);
        ContentFolderSummary[] confirmedContent = upload.DescribeContent(CancellationToken.None);
        File.WriteAllText(Path.Combine(folder.ContentFolderPath("100030"), "game.exe"), "changed");
        List<string> log = new List<string>();
        GameUploader uploader = new GameUploader("steamcmd that must not start", "builder_account", log.Add, log.Add);

        (UploadOutcome outcome, _, bool triedToStartSteamCmd) = await uploader.UploadUnlessFilesChangedAsync(upload,
            confirmedContent, string.Empty, CancellationToken.None);

        Assert.That(outcome, Is.EqualTo(UploadOutcome.Failed));
        Assert.That(triedToStartSteamCmd, Is.False);
        Assert.That(log, Has.Exactly(1).Contains("depot 100031 changed after the confirmation"));
    }

    [Test]
    public async Task UploadUnlessFilesChangedAsync_LogsOnlyTheBuildLogLinesOfThisUpload()
    {
        using TemporaryContentBuilderFolder folder = new TemporaryContentBuilderFolder();
        GameUpload upload = WriteGameAndReadUpload(folder);
        Directory.CreateDirectory(Path.GetDirectoryName(upload.BuildLogPath)!);
        File.WriteAllText(upload.BuildLogPath, "earlier upload\r\n");
        string steamCmdStandIn = folder.WriteScript("steamcmd-stand-in.cmd",
            $"@echo this upload>>\"{upload.BuildLogPath}\"\r\n@exit /b 6\r\n");
        List<string> log = new List<string>();
        GameUploader uploader = new GameUploader(steamCmdStandIn, "builder_account", log.Add, _ => { });

        (UploadOutcome outcome, string outcomeInResultLine, bool triedToStartSteamCmd) =
            await uploader.UploadUnlessFilesChangedAsync(upload, upload.DescribeContent(CancellationToken.None),
                string.Empty, CancellationToken.None);

        Assert.That(outcome, Is.EqualTo(UploadOutcome.Failed));
        Assert.That(outcomeInResultLine, Is.EqualTo("failed with exit code 6"));
        Assert.That(triedToStartSteamCmd, Is.True);
        Assert.That(log, Has.Member("this upload"));
        Assert.That(log, Has.None.Contains("earlier upload"));
    }

    private static GameUpload WriteGameAndReadUpload(TemporaryContentBuilderFolder folder)
    {
        string appScriptPath = folder.WriteAppAndDepotScriptsLikeSteamPipeGui("100030", "100031",
            folder.WriteContentFolderWithTwoFiles("100030"));

        return GameUpload.FromScripts(AppBuildScript.Load(appScriptPath), "Neon Garden",
            Path.Combine(folder.ContentBuilderPath, "copies"));
    }
}
