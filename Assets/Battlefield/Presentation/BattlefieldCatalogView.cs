using System;
using System.Collections.Generic;
using System.IO;
using UnityEngine;

namespace AlphaStrike.Battlefield
{
    public sealed partial class BattlefieldView
    {
        private LocalUnitDatabase unitCatalog;
        private IReadOnlyList<UnitDefinition> historicalLineup, unrestrictedLineup;

        private void ConfigureCatalogFixtures()
        {
            var args = Environment.GetCommandLineArgs();
            int pathArgument = Array.IndexOf(args, "-unit-catalog");
            bool openArmy = Array.IndexOf(args, "-army-builder") >= 0;
            if (pathArgument < 0 || pathArgument + 1 >= args.Length)
            {
                if (openArmy) hud.OpenArmyBuilder();
                else if (Array.IndexOf(args, "-unit-browser") >= 0) hud.OpenUnitBrowser();
                return;
            }
            try
            {
                unitCatalog = LocalUnitDatabase.Load(args[pathArgument + 1]);
            }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException or ArgumentException or InvalidDataException)
            {
                Debug.LogWarning($"Catalog unavailable. {error.Message}");
                if (openArmy) hud.OpenArmyBuilder();
                else if (Array.IndexOf(args, "-unit-browser") >= 0) hud.OpenUnitBrowser();
                return;
            }

            hud.ConfigureUnitBrowser(unitCatalog);
            hud.ConfigureCatalogFixtures(() => ShowCatalogFixture(false), () => ShowCatalogFixture(true));
            if (openArmy)
            {
                hud.OpenArmyBuilder();
                Debug.Log("Army Builder opened with the local catalog.");
                return;
            }
            if (Array.IndexOf(args, "-unit-browser") >= 0)
            {
                hud.OpenUnitBrowser();
                Debug.Log("Unit Browser opened with the local catalog.");
                return;
            }
            int modeArgument = Array.IndexOf(args, "-catalog-fixture");
            if (modeArgument >= 0 && modeArgument + 1 < args.Length)
            {
                if (args[modeArgument + 1] == "historical") ShowCatalogFixture(false);
                if (args[modeArgument + 1] == "unrestricted") ShowCatalogFixture(true);
            }
        }

        private void ShowCatalogFixture(bool unrestricted)
        {
            if (unitCatalog == null || animation.Busy) return;
            var lineup = unrestricted ? unrestrictedLineup : historicalLineup;
            if (lineup == null)
            {
                lineup = BuildCatalogLineup(unitCatalog, unrestricted);
                if (lineup == null)
                {
                    Debug.LogWarning("Catalog fixture requires six distinct compatible profiles. Check the catalog and unlock policy.");
                    return;
                }
                if (unrestricted) unrestrictedLineup = lineup;
                else historicalLineup = lineup;
            }

            ShowMap(MapSize.Small, 0, scenario: unrestricted ? BattlefieldFixture.CatalogUnrestricted : BattlefieldFixture.CatalogHistorical);
            Debug.Log($"Catalog fixture loaded: {(unrestricted ? "unrestricted" : "3061 faction lists")}. {lineup.Count} imported units.");
        }

        internal static IReadOnlyList<UnitDefinition> BuildCatalogLineup(LocalUnitDatabase database, bool unrestricted)
        {
            string[] classes = { "BattleMech", "CombatVehicle", "IndustrialMech", "Vtol", "SupportVehicle", "BattleArmor" };
            var lineup = new List<UnitDefinition>(classes.Length);
            for (int slot = 0; slot < classes.Length; slot++)
            {
                string faction = slot % 2 == 0 ? "mul:5" : "mul:30";
                var filter = new UnitCatalogQuery
                {
                    UnitClass = classes[slot],
                    PlayableOnly = true,
                    ApplyCutoff = !unrestricted,
                    Year = unrestricted ? null : 3061,
                    FactionId = unrestricted ? null : faction
                };
                UnitDefinition chosen = null;
                foreach (var card in database.Query(filter))
                {
                    if (unrestricted && slot == 0 && card.IntroductionYear <= 3061) continue;
                    bool created = unrestricted
                        ? database.TryCreateDefinition(card.Id, 4, out var profile, out _, applyCutoff: false)
                        : database.TryCreateHistoricalDefinition(card.Id, 4, 3061, faction, out profile, out _);
                    if (!created) continue;
                    var damage = profile.PrintedWeaponDamage(WeaponRange.Short);
                    if (damage.Points == 0 && !damage.Minimal) continue;
                    chosen = profile;
                    break;
                }
                if (chosen == null) return null;
                lineup.Add(chosen);
            }
            return lineup.AsReadOnly();
        }
    }
}
