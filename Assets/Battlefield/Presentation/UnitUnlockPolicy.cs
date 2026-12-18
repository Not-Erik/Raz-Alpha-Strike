using System;
using System.Collections.Generic;
using System.IO;
using UnityEngine;

namespace AlphaStrike.Battlefield
{
    public readonly struct UnitCatalogEligibility
    {
        public string ImplementationBlock { get; }
        public string EraBlock { get; }
        public string PolicyBlock { get; }
        public string Block => ImplementationBlock ?? EraBlock ?? PolicyBlock;
        public bool CanDeploy => Block == null;

        internal UnitCatalogEligibility(string implementationBlock, string eraBlock, string policyBlock)
        {
            ImplementationBlock = implementationBlock;
            EraBlock = eraBlock;
            PolicyBlock = policyBlock;
        }
    }

    public sealed class UnitUnlockPolicy
    {
        [Serializable] private sealed class Settings
        {
            public int latestIntroductionYear;
            public string[] allowedUnitClasses;
            public bool allowGenericInfantry;
        }

        private readonly HashSet<string> allowedClasses;
        public int LatestIntroductionYear { get; }
        public bool AllowsGenericInfantry { get; }

        public UnitUnlockPolicy(int latestIntroductionYear, IEnumerable<string> allowedUnitClasses, bool allowGenericInfantry)
        {
            if (latestIntroductionYear <= 0) throw new ArgumentOutOfRangeException(nameof(latestIntroductionYear));
            if (allowedUnitClasses == null) throw new ArgumentNullException(nameof(allowedUnitClasses));
            LatestIntroductionYear = latestIntroductionYear;
            AllowsGenericInfantry = allowGenericInfantry;
            allowedClasses = new HashSet<string>(StringComparer.Ordinal);
            foreach (string name in allowedUnitClasses)
            {
                if (string.IsNullOrWhiteSpace(name) || !allowedClasses.Add(name))
                    throw new ArgumentException("Unit class names must be nonempty and unique.", nameof(allowedUnitClasses));
            }
        }

        public bool AllowsClass(string unitClass) => allowedClasses.Contains(unitClass);

        public static UnitUnlockPolicy Load(string path) => Parse(File.ReadAllText(path));

        internal static UnitUnlockPolicy LoadDefault()
        {
            var asset = Resources.Load<TextAsset>("UnitUnlockPolicy");
            if (asset == null) throw new InvalidOperationException("Missing default unit unlock policy.");
            return Parse(asset.text);
        }

        private static UnitUnlockPolicy Parse(string json)
        {
            var settings = JsonUtility.FromJson<Settings>(json);
            if (settings == null) throw new InvalidDataException("Invalid unit unlock policy.");
            return new UnitUnlockPolicy(settings.latestIntroductionYear, settings.allowedUnitClasses,
                settings.allowGenericInfantry);
        }
    }
}
