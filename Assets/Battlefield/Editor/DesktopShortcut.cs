using System;
using System.Diagnostics;
using System.IO;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;
using UnityEngine;
using Debug = UnityEngine.Debug;

namespace AlphaStrike.Battlefield
{
    internal sealed class DesktopShortcut : IPostprocessBuildWithReport
    {
        public int callbackOrder => int.MaxValue;

        public void OnPostprocessBuild(BuildReport report)
        {
            if (Application.platform != RuntimePlatform.WindowsEditor ||
                report.summary.platform != BuildTarget.StandaloneWindows64)
                return;

            // Unity finalizes the result after postprocessors, including any late failures.
            string executable = Path.GetFullPath(report.summary.outputPath);
            EditorApplication.update += AfterBuild;
            void AfterBuild()
            {
                if (BuildPipeline.isBuildingPlayer) return;
                EditorApplication.update -= AfterBuild;
                var latest = BuildReport.GetLatestReport();
                if (latest == null || latest.summary.guid != report.summary.guid) return;
                var summary = latest.summary;
                if (summary.result == BuildResult.Succeeded && summary.totalErrors == 0 &&
                    summary.platform == BuildTarget.StandaloneWindows64 &&
                    string.Equals(Path.GetFullPath(summary.outputPath), executable, StringComparison.OrdinalIgnoreCase))
                    Update(executable);
            }
        }

        private static void Update(string executable)
        {
            try
            {
                string script = Path.GetFullPath(Path.Combine(Application.dataPath, "../Tools/Update-DesktopShortcut.ps1"));
                using var process = Process.Start(new ProcessStartInfo
                {
                    FileName = Path.Combine(Environment.SystemDirectory, @"WindowsPowerShell\v1.0\powershell.exe"),
                    Arguments = $"-NoProfile -NonInteractive -ExecutionPolicy RemoteSigned -File \"{script}\" -Executable \"{executable}\"",
                    UseShellExecute = false,
                    CreateNoWindow = true,
                    RedirectStandardError = true
                });
                string error = process.StandardError.ReadToEnd();
                process.WaitForExit();
                if (process.ExitCode != 0) Debug.LogWarning("Desktop shortcut update failed: " + error);
                else Debug.Log("Verified desktop AlphaStrike.lnk for " + executable);
            }
            catch (Exception error)
            {
                Debug.LogWarning("Desktop shortcut update failed: " + error.Message);
            }
        }
    }
}
