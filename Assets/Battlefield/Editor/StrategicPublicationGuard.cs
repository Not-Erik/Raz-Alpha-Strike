using System;
using System.IO;
using System.Linq;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;
using UnityEngine;

namespace AlphaStrike.Battlefield
{
    internal sealed class StrategicPublicationGuard : IPreprocessBuildWithReport
    {
        public int callbackOrder => -100;
        public void OnPreprocessBuild(BuildReport report)
        {
            var blocked = Directory.EnumerateFiles(Application.dataPath, "*", SearchOption.AllDirectories)
                .Select(Path.GetFileName).FirstOrDefault(file =>
                    file.StartsWith("strategic-mekhq-", StringComparison.OrdinalIgnoreCase) ||
                    file.StartsWith("strategic-overrides-", StringComparison.OrdinalIgnoreCase) ||
                    file.Equals("canon_systems.zip", StringComparison.OrdinalIgnoreCase) ||
                    file.Equals("connector_systems.zip", StringComparison.OrdinalIgnoreCase));
            if (blocked != null)
                throw new BuildFailedException("Restricted strategic data is under Assets: " + blocked + ". Load it from the external local data directory.");
        }
    }
}
