using System;
using System.Collections.Generic;
using System.Linq;
using TMPro;
using UnityEngine;

namespace AlphaStrike.Battlefield
{
    internal sealed partial class PrototypeHud
    {
        private enum ScenarioCategory { Missions, Gameplay, Ai, Terrain, Miniatures, Custom }
        private enum AiScenarioKind { Movement, Combat, Heat, Support }
        private static readonly string[] ScenarioCategories =
            { "Missions", "Gameplay Tests", "AI Tests", "Terrain Showcases", "Miniature Showcases", "Custom Scenarios" };

        private readonly List<(string Id, string Label, ScenarioCategory Category, AiScenarioKind Ai, Action Launch)> scenarios = new();
        private readonly Dictionary<string, Action> additionalTerrainShowcases = new(StringComparer.Ordinal);
        private ScenarioCategory scenarioCategory;
        private AiScenarioKind aiScenarioKind;
        private TMP_InputField scenarioSearch;
        private Func<string[]> savedScenarioNames;
        private Func<string, (ArmyBattleSetup Setup, IReadOnlyList<string> Warnings)> prepareSavedScenario;
        private ArmyBattleSetup pendingScenario;
        private IReadOnlyList<string> pendingScenarioWarnings;
        private string scenarioIssue;

        internal void ConfigureSavedScenarios(Func<string[]> list, Func<string, (ArmyBattleSetup, IReadOnlyList<string>)> prepare)
            => (savedScenarioNames, prepareSavedScenario) = (list, prepare);

        internal void ConfigureTerrainShowcase(string name, Action launch) => additionalTerrainShowcases[name] = launch;

        private void RegisterScenario(string name, Action launch, ScenarioCategory category, AiScenarioKind ai = default,
            string label = null)
        {
            if (launch != null) scenarios.Add((name, label ?? name, category, ai, launch));
        }

        private void RegisterScenarios()
        {
            scenarios.Clear();
            RegisterAiScenarios();
            if (openMissionFixture != null) RegisterMissionFixtures();
            RegisterGeneratedShowcases();
            Terrain("Static terrain showcase", showStaticTerrain);
            foreach (var (name, launch) in additionalTerrainShowcases) Terrain(name, launch);
            Terrain("Street showcase", showStreetShowcase);
            Terrain("Water bridge showcase", showWaterShowcase);
            Terrain("Urban bridge showcase", showUrbanShowcase);
            Terrain("Street tiles scenario", showStreets);
            Terrain("River crossing scenario", showRiver);
            Terrain("Urban overpass scenario", showOverpass);
            Gameplay("MAR split-fire scenario", showSplitFixture);
            Gameplay("Mixed HUD review scenario", showUiFixture);
            Gameplay("Optional rules scenario", showOptionalFixture);
            Gameplay("Combat reactions", showReactionFixture);
            Gameplay("Pavement, heat, stealth and UMU", showRulesFollowup);
            Gameplay("Terrain, retreat and command", showComplianceFixture);
            Gameplay("Catalog · 3061 faction lists", showHistoricalCatalog);
            Gameplay("Catalog · Unrestricted", showUnrestrictedCatalog);
            Gameplay("Urban combat scenario", showUrban);
            Gameplay("Urban fire scenario", showUrbanFire);
            Gameplay("Storm and corrosion scenario", showStormFixture);
            Gameplay("Low gravity and fire scenario", showLowGravityFixture);
            Gameplay("BSP and pilot test scenario", showBspFixture);
            Gameplay("Mixed ground scenario", showGroundFixture);
            Gameplay("Mixed air support scenario", showAirSupportFixture);
            Gameplay("Ammunition test scenario", showAmmunitionFixture);
            Gameplay("Pilot ability test scenario", showPilotFixture);
            foreach (var size in new[] { MapSize.Small, MapSize.Standard, MapSize.Large })
                RegisterScenario(size.ToString(), () => showMap(size), ScenarioCategory.Gameplay, label: $"{size} · {(int)size} × 17");
            for (int level = 1; level <= 2; level++)
            {
                int start = level;
                Gameplay($"Elevation level {level}", () => showElevationTest(start));
            }

            try
            {
                foreach (string name in savedScenarioNames?.Invoke() ?? Array.Empty<string>())
                    RegisterScenario("Saved scenario " + name, () => PreviewSavedScenario(name), ScenarioCategory.Custom, label: name);
            }
            catch (Exception error) when (ArmyLibrary.FileError(error)) { scenarioIssue = error.Message; }

            void Terrain(string name, Action launch) => RegisterScenario(name, launch, ScenarioCategory.Terrain);
            void Gameplay(string name, Action launch) => RegisterScenario(name, launch, ScenarioCategory.Gameplay);
        }

        private void DrawScenarioMenu()
        {
            if (scenarios.Count == 0) RegisterScenarios();
            drawerTitle.text = open switch
            {
                Drawer.ScenarioCategory => ScenarioCategories[(int)scenarioCategory],
                Drawer.AiScenarioCategory => "AI · " + aiScenarioKind,
                _ => "Scenarios"
            };
            if (scenarioIssue != null) Paragraph(scenarioIssue);
            if (pendingScenario != null)
            {
                Paragraph($"{pendingScenario.Scenario.Name}\n{pendingScenario.Mission.Title} · {pendingScenario.Mission.TurnLimit} turns");
                foreach (string warning in pendingScenarioWarnings) Paragraph(warning);
                SettingsRow("Start saved scenario", "Start battle", () =>
                {
                    if (playArmy(pendingScenario)) SetDrawer(Drawer.None);
                    else { scenarioIssue = "Wait for the current battle animation."; DrawDrawer(); }
                });
                return;
            }

            string query = scenarioSearch?.text.Trim() ?? "";
            if (query.Length == 0 && open == Drawer.Scenarios)
            {
                foreach (ScenarioCategory category in Enum.GetValues(typeof(ScenarioCategory)))
                    SettingsRow(ScenarioCategories[(int)category], ScenarioCategories[(int)category], () =>
                    {
                        scenarioCategory = category;
                        SetDrawer(Drawer.ScenarioCategory);
                    });
                return;
            }
            if (query.Length == 0 && open == Drawer.ScenarioCategory && scenarioCategory == ScenarioCategory.Ai)
            {
                foreach (AiScenarioKind kind in Enum.GetValues(typeof(AiScenarioKind)))
                    SettingsRow(kind.ToString(), kind.ToString(), () =>
                    {
                        aiScenarioKind = kind;
                        SetDrawer(Drawer.AiScenarioCategory);
                    });
                return;
            }

            var choices = scenarios.Where(row => (open == Drawer.Scenarios || row.Category == scenarioCategory) &&
                (open != Drawer.AiScenarioCategory || row.Ai == aiScenarioKind) &&
                (row.Label.Contains(query, StringComparison.OrdinalIgnoreCase) || row.Id.Contains(query, StringComparison.OrdinalIgnoreCase)))
                .OrderBy(row => row.Label, StringComparer.OrdinalIgnoreCase);
            bool any = false;
            foreach (var row in choices)
            {
                any = true;
                SettingsRow(row.Id, row.Label, () =>
                {
                    if (row.Category == ScenarioCategory.Custom) row.Launch();
                    else { row.Launch(); SetDrawer(Drawer.None); }
                });
            }
            if (!any) Paragraph(query.Length == 0 ? "No scenarios in this category." : "No matching scenarios.");
        }

        private void PreviewSavedScenario(string name)
        {
            try { (pendingScenario, pendingScenarioWarnings) = prepareSavedScenario(name); scenarioIssue = null; }
            catch (Exception error) when (ArmyLibrary.FileError(error) || error is InvalidOperationException) { scenarioIssue = error.Message; }
            DrawDrawer();
        }

        private bool LayoutScenarioSearch(float top)
        {
            bool visible = pendingScenario == null && open is Drawer.Scenarios or Drawer.ScenarioCategory or Drawer.AiScenarioCategory;
            if (!visible && scenarioSearch == null) return false;
            scenarioSearch ??= HudWidgets.Input(drawer, "Search scenarios", "Search scenarios", _ => DrawDrawer());
            scenarioSearch.gameObject.SetActive(visible);
            if (visible) HudWidgets.Place((RectTransform)scenarioSearch.transform, 8, top, drawerWidth - 16, 31);
            return visible;
        }

        private void ResetScenarioSearch()
        {
            scenarioSearch?.SetTextWithoutNotify("");
            pendingScenario = null;
            scenarioIssue = null;
            if (open is not (Drawer.Scenarios or Drawer.ScenarioCategory or Drawer.AiScenarioCategory)) scenarios.Clear();
        }
    }
}
