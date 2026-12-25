using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace AlphaStrike.Battlefield
{
    public sealed partial class BattlefieldView
    {
        private LocalUnitDatabase unitCatalog;
        private IReadOnlyList<UnitDefinition> historicalLineup, unrestrictedLineup;
        private bool usingMechShowcase;
        private bool painterOpen;

        internal void OpenPaintEditor(MechPaintingPanel.Access access, string asset, string savedPaint, string unitPaint,
            Action<string> apply, Team? team = null, float? heightMm = null)
        {
            if (painterOpen || animation.Busy || asset == null) return;
            painterOpen = true;
            StartCoroutine(ShowMiniaturePainter(access, asset, savedPaint, unitPaint, apply, team, heightMm));
        }

        private IEnumerator ShowMiniaturePainter(MechPaintingPanel.Access access, string asset, string savedPaint,
            string unitPaint, Action<string> apply, Team? team, float? heightMm)
        {
            var battlefieldScene = gameObject.scene;
            yield return SceneManager.LoadSceneAsync(MechCelPreview.ScenePath, LoadSceneMode.Additive);
            var painterScene = SceneManager.GetSceneByPath(MechCelPreview.ScenePath);
            MechCelPreview preview = null;
            foreach (var root in painterScene.GetRootGameObjects())
                if (root.TryGetComponent(out preview)) break;

            if (preview == null)
            {
                yield return SceneManager.UnloadSceneAsync(painterScene);
                painterOpen = false;
                yield break;
            }
            var suspended = Array.FindAll(battlefieldScene.GetRootGameObjects(), root => root.activeSelf);
            SceneManager.SetActiveScene(painterScene);
            preview.EnterFromGame(() =>
            {
                SceneManager.SetActiveScene(battlefieldScene);
                SceneManager.UnloadSceneAsync(painterScene).completed += _ =>
                {
                    foreach (var root in suspended) root.SetActive(true);
                    painterOpen = false;
                    hud.DatabasePainterReturned();
                    Resources.UnloadUnusedAssets();
                };
            }, access, asset, savedPaint, unitPaint, apply, team, heightMm, hud.HasOpenStrategicMap);
            foreach (var root in suspended) root.SetActive(false);
        }

        private void ShowMechScaleShowcase()
        {
            if (animation.Busy) return;
            ShowMap(MapSize.Small, 0, scenario: BattlefieldFixture.MechScaleShowcase);
            focus = units.Visuals.Aggregate(Vector3.zero, (sum, unit) => sum + unit.transform.position) / units.Visuals.Count;
            focus.y = .8f;
            (yaw, tilt, zoom) = (12, 30, 3.9f);
            UpdateCamera();
        }

        private void ConfigureCatalogFixtures()
        {
            var args = Environment.GetCommandLineArgs();
            int pathArgument = Array.IndexOf(args, "-unit-catalog");
            hud.ConfigureMechScaleShowcase(ShowMechScaleShowcase);
            bool openArmy = Array.IndexOf(args, "-army-builder") >= 0;
            if (pathArgument < 0 || pathArgument + 1 >= args.Length)
            {
                OpenEmptyDatabaseCatalog();
                if (openArmy) hud.OpenArmyBuilder();
                else if (Array.IndexOf(args, "-unit-browser") >= 0) hud.OpenUnitBrowser();
                return;
            }
            try
            {
                databaseBaseline = LocalUnitDatabase.Load(args[pathArgument + 1]);
                unitCatalog = LoadDatabaseOverrides(databaseBaseline);
            }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException or ArgumentException or InvalidDataException)
            {
                Debug.LogWarning($"Catalog unavailable. {error.Message}");
                OpenEmptyDatabaseCatalog();
                if (openArmy) hud.OpenArmyBuilder();
                else if (Array.IndexOf(args, "-unit-browser") >= 0) hud.OpenUnitBrowser();
                return;
            }

            hud.ConfigureUnitBrowser(unitCatalog);
            hud.ConfigureCatalogFixtures(() => ShowCatalogFixture(false), () => ShowCatalogFixture(true));
            hud.ConfigureMechShowcase(ShowMechShowcase);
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
            if (Array.IndexOf(args, "-mech-showcase") >= 0)
            {
                ShowMechShowcase();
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
            if (unrestricted && usingMechShowcase)
            {
                unrestrictedLineup = null;
                usingMechShowcase = false;
            }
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

        private void ShowMechShowcase()
        {
            if (unitCatalog == null || animation.Busy) return;
            var lineup = BuildMechShowcase(unitCatalog);
            if (lineup == null)
            {
                Debug.LogWarning("BattleMech showcase requires prepared visual mappings and four compatible weight classes.");
                return;
            }
            unrestrictedLineup = lineup;
            usingMechShowcase = true;
            ShowMap(MapSize.Small, 0, scenario: BattlefieldFixture.CatalogUnrestricted);
            Debug.Log($"BattleMech showcase loaded with {lineup.Count} units. " +
                string.Join(", ", lineup.Select(unit => $"{unit.DisplayName} ? {MechGameplayVisuals.MappingFor(unit.Id).assetChassis}")));
        }

        internal static IReadOnlyList<UnitDefinition> BuildMechShowcase(LocalUnitDatabase database)
        {
            var query = new UnitCatalogQuery { UnitClass = "BattleMech", PlayableOnly = true, ApplyCutoff = false };
            var catalog = database.Query(query)
                .Select(card => (Card: card, Mapping: MechGameplayVisuals.MappingFor(card.Id)))
                .Where(candidate => candidate.Mapping?.assetId != null && MechGameplayVisuals.Installed(candidate.Mapping.assetId))
                .GroupBy(candidate => candidate.Mapping.chassisId, StringComparer.Ordinal)
                .Select(group => group.First())
                .ToArray();
            var lineup = new List<UnitDefinition>(8);
            foreach (string weight in new[] { "Light", "Medium", "Heavy", "Assault" })
                foreach (bool exact in new[] { true, false })
                {
                    var selected = catalog.Where(pair => pair.Mapping.weightClass == weight && pair.Mapping.exact == exact)
                        .OrderByDescending(pair => pair.Mapping.confidence == "moderate")
                        .ThenBy(pair => pair.Mapping.chassis, StringComparer.Ordinal)
                        .FirstOrDefault();
                    if (selected.Mapping == null ||
                        !database.TryCreateDefinition(selected.Card.Id, 4, out var definition, out _, applyCutoff: false))
                        return null;
                    lineup.Add(definition);
                }
            return lineup.AsReadOnly();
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
