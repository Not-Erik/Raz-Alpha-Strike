using System;
using System.IO;
using Newtonsoft.Json;
using UnityEngine;

namespace AlphaStrike.Battlefield
{
    internal sealed class StrategicLocalSettings
    {
        public int Version = 1;
        public int LatestCampaignStart = 30611231;
        public int DaysPerJump = 7;

        internal static StrategicLocalSettings Load()
        {
            var path = Path.Combine(StrategicCatalogFile.Folder, "strategic-settings-v1.json");
            try
            {
                if (!File.Exists(path)) return new();
                var settings = JsonConvert.DeserializeObject<StrategicLocalSettings>(File.ReadAllText(path), StrategicCatalogFile.Format);
                if (settings == null || settings.Version != 1 || !StrategicDate.Valid(settings.LatestCampaignStart) ||
                    settings.DaysPerJump is < 0 or > 365)
                    throw new InvalidDataException("Invalid strategic estimate assumptions.");
                return settings;
            }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException or JsonException)
            {
                Debug.LogWarning("Using default strategic estimate assumptions: " + error.Message);
                return new();
            }
        }
    }
}
