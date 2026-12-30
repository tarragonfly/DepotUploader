using System.ComponentModel;

namespace DepotUploader;

internal sealed class GameUploader
{
    private readonly string _steamCmdPath;
    private readonly string _steamLogin;
    private readonly Action<string> _appendLog;
    private readonly Action<string> _appendLogFromAnyThread;

    public GameUploader(string steamCmdPath, string steamLogin, Action<string> appendLog,
        Action<string> appendLogFromAnyThread)
    {
        _steamCmdPath = steamCmdPath;
        _steamLogin = steamLogin;
        _appendLog = appendLog;
        _appendLogFromAnyThread = appendLogFromAnyThread;
    }

    public async Task<(UploadOutcome Outcome, string OutcomeInResultLine, bool TriedToStartSteamCmd)>
        UploadUnlessFilesChangedAsync(GameUpload upload, ContentFolderSummary[] confirmedContent,
            string positionInBatch, CancellationToken stopRequested)
    {
        ContentFolderSummary[][]? contentNow;
        try
        {
            contentNow = await GameUpload.DescribeContentUnlessStoppedAsync(new[] { upload }, stopRequested);
        }
        catch (IOException exception)
        {
            _appendLog($"{upload.GameName} ({upload.AppId}) was not uploaded. {exception.Message}");

            return (UploadOutcome.Failed, "failed", false);
        }

        if (contentNow is null)
        {
            return (UploadOutcome.NotStarted, "stopped", false);
        }

        for (int i = 0; i < upload.Depots.Count; i++)
        {
            if (contentNow[0][i] != confirmedContent[i])
            {
                _appendLog($"{upload.GameName} ({upload.AppId}) was not uploaded. The files of depot "
                    + $"{upload.Depots[i].DepotId} changed after the confirmation. Confirmed: "
                    + $"{confirmedContent[i].TextWithExactSizeAndTime}. Now: {contentNow[0][i].TextWithExactSizeAndTime}.");

                return (UploadOutcome.Failed, "failed", false);
            }
        }

        _appendLog($"Starting steamcmd for {upload.GameName} ({upload.AppId}){positionInBatch}.");
        (UploadOutcome outcome, string outcomeInResultLine) = await RunSteamCmdAsync(upload, stopRequested);

        return (outcome, outcomeInResultLine, true);
    }

    private async Task<(UploadOutcome Outcome, string OutcomeInResultLine)> RunSteamCmdAsync(GameUpload upload,
        CancellationToken stopRequested)
    {
        long? buildLogLengthBefore = LengthOfFileOrNullWhenItCannotBeRead(upload.BuildLogPath);
        try
        {
            int exitCode = await SteamCmd.RunAppBuildAsync(_steamCmdPath, _steamLogin, upload.AppScriptCopyPath,
                _appendLogFromAnyThread, stopRequested);
            if (buildLogLengthBefore is long lengthBefore)
            {
                AppendBuildLogWrittenAfter(upload.BuildLogPath, lengthBefore);
            }
            else
            {
                _appendLog($"{Path.GetFileName(upload.BuildLogPath)} is not shown here. Its length could not be "
                    + "read before steamcmd started.");
            }

            _appendLog(exitCode == 0
                ? "steamcmd finished with exit code 0."
                : $"steamcmd failed with exit code {exitCode}. If it could not sign in, use Sign in and upload again.");

            return exitCode == 0
                ? (UploadOutcome.Finished, "finished")
                : (UploadOutcome.Failed, $"failed with exit code {exitCode}");
        }
        catch (OperationCanceledException)
        {
            _appendLog("Stopped steamcmd. If the upload was almost done, the build may still be in Steamworks.");

            return (UploadOutcome.Stopped, "stopped");
        }
        catch (SteamCmdNotStoppedException exception)
        {
            _appendLog(exception.Message);

            return (UploadOutcome.Failed, "failed");
        }
        catch (Exception exception) when (exception is IOException or InvalidOperationException
            or Win32Exception)
        {
            _appendLog($"steamcmd could not be started. {exception.Message}");

            return (UploadOutcome.Failed, "failed");
        }
    }

    private static long? LengthOfFileOrNullWhenItCannotBeRead(string filePath)
    {
        try
        {
            return new FileInfo(filePath).Length;
        }
        catch (Exception exception) when (exception is FileNotFoundException or DirectoryNotFoundException
            or ArgumentException or NotSupportedException)
        {
            return 0;
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    private void AppendBuildLogWrittenAfter(string buildLogPath, long lengthBefore)
    {
        if (!File.Exists(buildLogPath))
        {
            return;
        }

        try
        {
            using FileStream stream = new FileStream(buildLogPath, FileMode.Open, FileAccess.Read,
                FileShare.ReadWrite);
            if (stream.Length < lengthBefore)
            {
                lengthBefore = 0;
            }

            stream.Seek(lengthBefore, SeekOrigin.Begin);
            using StreamReader reader = new StreamReader(stream);
            string newText = reader.ReadToEnd().Trim();
            if (newText.Length > 0)
            {
                _appendLog($"{Path.GetFileName(buildLogPath)}:");
                _appendLog(newText.Replace("\r\n", "\n").Replace('\r', '\n')
                    .Replace("\n", Environment.NewLine));
            }
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            _appendLog($"{Path.GetFileName(buildLogPath)} could not be read. {exception.Message}");
        }
    }
}
