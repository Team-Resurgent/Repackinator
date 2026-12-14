using Repackinator.Core.Helpers;
using Repackinator.Core.Logging;
using Repackinator.Core.Models;
using XboxToolkit;
using XboxToolkit.Models.Xbe;
using System.Diagnostics;

namespace Repackinator.Core.Actions
{
    public class AttachUpdater
    {
        private Action<LogMessage>? Logger { get; set; }

        private Action<ProgressInfo>? Progress { get; set; }

        private ProgressInfo CurrentProgress = new ProgressInfo();

        private void SendProgress()
        {
            if (Progress == null)
            {
                return;
            }
            Progress(CurrentProgress);
        }

        private void Log(LogMessageLevel level, string message)
        {
            if (Logger == null)
            {
                return;
            }
            var logMessage = new LogMessage(level, message);
            Logger(logMessage);
            File.AppendAllText("AttachUpdateLog.txt", logMessage.ToLogFormat());
        }

        private void ProcessFolder(string folder, string trainerPath, Stopwatch procesTime, bool upperCase, GameData[]? gameDatas, CancellationToken cancellationToken)
        {
            var filesToProcess = Directory.GetFiles(folder, "default.xbe").OrderBy(o => o).ToArray();
            if (filesToProcess.Length != 1)
            {
                return;
            }

            try
            {
                CurrentProgress.Progress2 = 0;
                CurrentProgress.Progress2Text = folder;
                SendProgress();

                var xbeData = File.ReadAllBytes(filesToProcess[0]);

                if (!XbeUtility.TryGetXbeCert(xbeData, out var cert) || cert == null)
                {
                    Log(LogMessageLevel.Error, $"Unable to get data from default.xbe.");
                    return;
                }

                var titleId = cert.Title_Id.ToString("X8");
                var region = XbeCertificate.GameRegionToString(cert.Game_Region);
                var version = cert.Version.ToString("X8");
                var titleName = UnicodeHelper.GetUnicodeString(cert.Title_Name);

                //GameData? gameData = null;
                if (gameDatas != null)
                {
                    foreach (var currentGameData in gameDatas)
                    {
                        if (currentGameData.TitleID != titleId || currentGameData.Region != region || currentGameData.Version != version)
                        {
                            continue;
                        }
                        //gameData = currentGameData;
                        titleName = currentGameData.XBETitle;
                    }
                }

                if (upperCase)
                {
                    titleName = titleName.ToUpper();
                }

                var hasEtm = Utility.TryFindMatchingEtm(trainerPath, cert.Title_Id, out var etmData);
                if (hasEtm)
                {
                    File.WriteAllBytes(Path.Combine(folder, "trainer.etm"), etmData);
                }

                var attach = ResourceLoader.GetEmbeddedResourceBytes(hasEtm ? "hermes-menu.xbe" : "hermes.xbe");
                if (XbeUtility.TryGetXbeImage(xbeData, XbeUtility.ImageType.TitleImage, out var xprImage))
                {
                    if (XprUtility.ConvertXprToJpeg(xprImage, out var jpgImage))
                    {
                        if (!AttachImageHelper.TryReplaceTitleImage(attach, xprImage, jpgImage))
                        {
                            Log(LogMessageLevel.Warning, "Attach has no compatible title image slot, keeping its default image.");
                        }
                    }
                    else
                    {
                        Log(LogMessageLevel.Error, "Failed to create jpg.");
                        return;
                    }
                }
                else
                {
                    Log(LogMessageLevel.Warning, "Failed to extract xpr as probably missing, will use default image.");
                }

                if (XbeUtility.ReplaceCertInfo(attach, xbeData, titleName, out var patchedAttach) && patchedAttach != null)
                {
                    File.WriteAllBytes(filesToProcess[0], patchedAttach);
                }
                else
                {
                    Log(LogMessageLevel.Error, "failed creating attach xbe.");
                    return;
                }

                Log(LogMessageLevel.Completed, $"Updated '{filesToProcess[0]}'.");

                CurrentProgress.Progress2 = 1.0f;
                SendProgress();
            }
            catch (Exception ex)
            {
                Log(LogMessageLevel.Error, $"Attach Updating '{filesToProcess[0]}' caused error '{ex}'.");
            }
        }

        public bool StartAttachUpdating(GameData[]? gameData, Config config, Action<ProgressInfo>? progress, Action<LogMessage> logger, Stopwatch stopwatch, CancellationToken cancellationToken)
        {
            try
            {
                Logger = logger;
                Progress = progress;

                if (gameData == null)
                {
                    Log(LogMessageLevel.Error, "RepackList.json not found.");
                    return false;
                }

                if (Directory.Exists(config.OutputPath) == false)
                {
                    Log(LogMessageLevel.Error, "Output path is invalid.");
                    return false;
                }

                stopwatch.Restart();

                if (File.Exists("AttachUpdateLog.txt"))
                {
                    File.Delete("AttachUpdateLog.txt");
                }

                CurrentProgress.Progress1 = 0;
                CurrentProgress.Progress1Text = "Searching Directories";
                CurrentProgress.Progress2 = 0;
                CurrentProgress.Progress2Text = string.Empty;
                SendProgress();

                var pathsScanned = 0;
                var totalPaths = 1;
                var pathsToScan = new List<string>();
                pathsToScan.Add(config.OutputPath);
                while (pathsToScan.Count > 0)
                {
                    var pathToProcess = pathsToScan[0];
                    pathsToScan.RemoveAt(0);

                    CurrentProgress.Progress1 = pathsScanned / (float)totalPaths;
                    SendProgress();

                    ProcessFolder(pathToProcess, config.TrainerPath, stopwatch, config.Uppercase, gameData, cancellationToken);

                    try
                    {
                        var pathsToAdd = Directory.GetDirectories(pathToProcess);
                        pathsToScan.AddRange(pathsToAdd);
                        totalPaths += pathsToAdd.Length;
                    }
                    catch (Exception ex)
                    {
                        Log(LogMessageLevel.Error, $"Unable to get folders in '{pathToProcess}' as caused error '{ex}'.");
                    }

                    pathsScanned++;

                    if (cancellationToken.IsCancellationRequested)
                    {
                        break;
                    }
                }

                CurrentProgress.Progress1 = 1.0f;
                SendProgress();

                stopwatch.Stop();

                Log(LogMessageLevel.Done, $"Completed Attach Updating (Time Taken {(int)stopwatch.Elapsed.TotalHours:00}:{stopwatch.Elapsed.Minutes:00}:{stopwatch.Elapsed.Seconds:00}).");
                return true;
            }
            catch (Exception ex)
            {
                Log(LogMessageLevel.Error, $"Exception occured '{ex}'.");
            }
            return false;
        }
    }
}
