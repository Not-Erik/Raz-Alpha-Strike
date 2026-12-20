using System;
using System.Collections;
using System.IO;
using System.Linq;
using System.Reflection;
using NUnit.Framework;
using TMPro;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using UnityEngine.UI;
using Object = UnityEngine.Object;

namespace AlphaStrike.Battlefield
{
    public sealed class TacticalBattleTests
    {
        private string root;

        [SetUp]
        public void SetUp()
        {
            root = Path.Combine(Path.GetTempPath(), "AlphaStrike-Tactical-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(root);
        }

        [TearDown]
        public void TearDown() => Directory.Delete(root, true);

        [Test]
        public void SandboxRestrictionsAreIndependentAndImplementationLocksRemain()
        {
            var catalog = Catalog();
            var force = new ArmyDraft(catalog) { Year = 3061, FactionId = "mul:34", Historical = true, FactionRestriction = false };
            Assert.That(force.SelectionBlock("other"), Is.Null);
            force.FactionRestriction = true;
            Assert.That(force.SelectionBlock("other"), Does.Contain("UnlistedInEra"));
            force.Historical = false;
            Assert.That(force.SelectionBlock("late"), Is.Null, "Faction membership can be checked without the battle year.");
            Assert.That(force.SelectionBlock("locked"), Is.Not.Null);
            force.FactionRestriction = false;
            Assert.That(force.SelectionBlock("other"), Is.Null);
            Assert.That(force.SelectionBlock("locked"), Is.Not.Null);
            Assert.That(force.TryAdd("early", out _), Is.Null);
            force.CustomCapacity = 1;
            force.CustomBudget = 1;
            force.PvRestriction = true;
            force.CapacityRestriction = true;
            var rules = new ArmySetupRules(true, true, true, true);
            Assert.That(force.Blocks(rules), Has.Some.Contains("Over the PV limit"));
            Assert.That(force.Blocks(rules), Has.Some.Contains("Capacity"));
            force.PvRestriction = false;
            Assert.That(force.Blocks(rules), Has.None.Contains("Over the PV limit"));
            Assert.That(force.Blocks(rules), Has.Some.Contains("Capacity"));
            force.CapacityRestriction = false;
            Assert.That(force.Blocks(rules), Is.Empty);
        }

        [Test]
        public void QuickForceGenerationUsesTrackLimitsAndRepeatsFromSeed()
        {
            var catalog = Catalog();
            var drafts = new[] { Force(catalog, 0), Force(catalog, 0) };
            foreach (var draft in drafts) { draft.Scale = ForceScale.Scale1; draft.Historical = true; }
            var mission = MissionTemplates.Create(MissionKind.IndividualDuel, Team.Enemy, ForceScale.Scale1);
            var rules = new ArmySetupRules(true, true, true, true);
            Assert.That(ArmyBuilderView.TryQuickForces(drafts, mission, rules, new System.Random(39), out var first, out var issue), Is.True, issue);
            Assert.That(ArmyBuilderView.TryQuickForces(drafts, mission, rules, new System.Random(39), out var second, out issue), Is.True, issue);
            for (int side = 0; side < 2; side++)
            {
                Assert.That(first[side].Slots.Count, Is.EqualTo(1));
                Assert.That(first[side].Slots.Select(slot => (slot.VariantId, slot.Pilot.Name, slot.Pilot.Callsign)),
                    Is.EqualTo(second[side].Slots.Select(slot => (slot.VariantId, slot.Pilot.Name, slot.Pilot.Callsign))));
                Assert.That(first[side].TotalPv, Is.LessThanOrEqualTo(100));
                Assert.That(first[side].SupportBudget, Is.EqualTo(ForceScaleDefinition.For(ForceScale.Scale1).Value.AvailableBsp(first[side].TotalPv)));
            }
        }

        [UnityTest]
        public IEnumerator MenuWorkflowsDeployPersistAndRematch()
        {
            yield return SceneManager.LoadSceneAsync("Battlefield");
            var view = Object.FindAnyObjectByType<BattlefieldView>();
            var hud = Field<PrototypeHud>(view, "hud");
            var catalog = Catalog();
            hud.ConfigureUnitBrowser(catalog);
            Click("Menu");
            var skirmishButton = Button("Skirmish").GetComponent<RectTransform>();
            var sandboxButton = Button("Sandbox").GetComponent<RectTransform>();
            Assert.That(skirmishButton.anchoredPosition, Is.Not.EqualTo(sandboxButton.anchoredPosition));

            var maps = new MapLibrary(Path.Combine(root, "Maps"), new[] { "clear", "water", "rough", "woods" });
            var library = new ArmyLibrary(Path.Combine(root, "Armies"));
            var blue = Force(catalog, 1).ToFile(Guid.NewGuid(), "Saved Blue");
            var red = Force(catalog, 2).ToFile(Guid.NewGuid(), "Saved Red");
            library.Save(blue);
            library.Save(red);

            hud.OpenTacticalBuilder(TacticalMode.Skirmish, maps, null, root, library);
            Click("Sandbox PV limit"); // The reused action opens Quick Battle in Skirmish.
            var deploy = Button("Deploy mission");
            Assert.That(deploy.interactable, Is.True);
            deploy.onClick.Invoke();
            var first = Field<ArmyBattleSetup>(view, "constructedBattle");
            Assert.That(first.Mode, Is.EqualTo(TacticalMode.Skirmish));
            Assert.That(first.Generated, Is.Not.Null);
            Assert.That(first.Automation.AlliedAi, Is.False);
            Assert.That(first.Automation.EnemyAi, Is.True);
            var skirmish = TacticalDraftFile.Read(Path.Combine(root, "Skirmish.json"), TacticalMode.Skirmish, maps);
            Assert.That(skirmish.Historical, Is.True);
            Assert.That(skirmish.MapRecipe.Seed, Is.EqualTo(first.Generated.Settings.Seed));
            Assert.That(skirmish.LayoutSeed, Is.EqualTo(first.Mission.Seed));

            hud.ShowBattleEnd(BattleConclusion.Draw);
            Assert.That(Button("Restart mission").GetComponentInChildren<HudText>().text, Is.EqualTo("Rematch"));
            Click("Restart mission");
            Assert.That(Field<ArmyBattleSetup>(view, "constructedBattle"), Is.SameAs(first));
            hud.ShowBattleEnd(BattleConclusion.Draw);
            Click("Edit battle setup");
            Assert.That(hud.HasOpenArmyBuilder, Is.True);
            Click("Close Army Builder");

            ScenarioFile authored = null;
            hud.OpenTacticalBuilder(TacticalMode.Sandbox, maps, (file, _) => authored = file, root, library);
            Click("BLUFOR Load");
            Pick("Saved Blue");
            Click("Load saved army");
            Click("Confirm library operation");
            Click("REDFOR Load");
            Pick("Saved Red");
            Click("Load saved army");
            Click("Confirm library operation");

            var budget = GameObject.Find("PV budget").GetComponent<TMP_InputField>();
            budget.text = "1";
            Assert.That(Button("Start army battle").interactable, Is.False);
            Click("Selection mode");
            Pick("PV limit · On");
            hud.UpdateArmyBuilder(true);
            Assert.That(Button("Start army battle").interactable, Is.True);
            Click("Mission roles");
            Pick("Mission parameters");
            Pick("Turn limit · 6");
            GameObject.Find("Group field").GetComponent<TMP_InputField>().text = "1";
            Click("Apply group field");
            Click("Start army battle");
            Assert.That(GameObject.Find("Deploy mission"), Is.Null, "A one-turn mission cannot complete its two-turn engagement goal.");
            Click("Mission roles");
            Pick("Mission parameters");
            Pick("Turn limit · 1");
            GameObject.Find("Group field").GetComponent<TMP_InputField>().text = "2";
            Click("Apply group field");
            Click("Sandbox PV limit");
            Assert.That(authored?.TacticalMode, Is.EqualTo(TacticalMode.Sandbox));
            Assert.That(authored.Turns, Is.EqualTo(2));
            Assert.That(authored.Forces[0].Units[0].Pilot.Id, Is.EqualTo(blue.Units[0].Pilot.Id));
            Assert.That(authored.Forces[1].Units.Length, Is.EqualTo(2));
            var authoredSetup = BattlefieldView.PrepareScenario(authored, catalog, maps, out _);
            Assert.That(authoredSetup.Mode, Is.EqualTo(TacticalMode.Sandbox));

            hud.OpenTacticalBuilder(TacticalMode.Sandbox, maps, null, root, library);
            Click("Start army battle");
            Click("Deploy mission");
            var sandbox = Field<ArmyBattleSetup>(view, "constructedBattle");
            Assert.That(sandbox.Mode, Is.EqualTo(TacticalMode.Sandbox));
            Assert.That(sandbox.Force(Team.Allied).Units.Count, Is.EqualTo(1));
            Assert.That(sandbox.Force(Team.Enemy).Units.Count, Is.EqualTo(2));
            var disk = TacticalDraftFile.Read(Path.Combine(root, "Sandbox.json"), TacticalMode.Sandbox, maps);
            Assert.That(disk.Pv, Is.False);
            Assert.That(disk.Turns, Is.EqualTo(2));
            Assert.That(disk.Forces[0].Units[0].Pilot.Id, Is.EqualTo(blue.Units[0].Pilot.Id));
            var battle = Field<BattlefieldUnits>(view, "units").Turn;
            for (int i = 0; i < 48 && battle.Conclusion == BattleConclusion.Ongoing; i++)
            {
                if (battle.Phase == TurnPhase.Movement && battle.ActiveTeam is { } moving) battle.PassMovementSide(moving);
                else if (battle.Phase == TurnPhase.Combat && battle.ActiveTeam is { } attacking) battle.FinishCombatSide(attacking);
                else if (battle.Phase == TurnPhase.End) battle.AdvanceEnd();
                else if (battle.Phase == TurnPhase.Initiative) battle.RollInitiative();
            }
            Assert.That(battle.Conclusion, Is.Not.EqualTo(BattleConclusion.Ongoing));
            hud.ShowBattleEnd(battle.Conclusion);
            Click("Close mission results");
            Assert.That(GameObject.Find("Skirmish"), Is.Not.Null);
        }

        private static ArmyDraft Force(LocalUnitDatabase catalog, int count)
        {
            var draft = new ArmyDraft(catalog) { Historical = false, FactionId = "mul:34" };
            for (int i = 0; i < count; i++) Assert.That(draft.TryAdd("early", out _), Is.Null);
            return draft;
        }

        private LocalUnitDatabase Catalog()
        {
            const string unit = "{\"id\":\"early\",\"chassisId\":\"mech\",\"unitClass\":\"BattleMech\",\"introductionYear\":3059," +
                "\"metadata\":{\"chassis\":\"Test\",\"model\":\"TEST\",\"displayName\":\"Test\"}," +
                "\"card\":{\"TP\":\"BM\",\"PV\":24,\"SZ\":2,\"TMM\":2,\"OV\":1,\"Arm\":4,\"Str\":3," +
                "\"dmg\":{\"dmgS\":\"3\",\"dmgM\":\"2\",\"dmgL\":\"1\"}}," +
                "\"movement\":[{\"mode\":\"\",\"inches\":12,\"primary\":true}],\"simulationAbilities\":[]}";
            const string support = "\"nativeAvailability\":{\"factions\":[{\"id\":34,\"name\":\"Mercenary\"},{\"id\":30,\"name\":\"Free Worlds League\"}]}," +
                "\"availability\":[{\"variantId\":\"early\",\"nativeKnown\":true,\"eraRows\":[{\"era\":\"CLAN\",\"factionIds\":[34]}]}," +
                "{\"variantId\":\"other\",\"nativeKnown\":true,\"eraRows\":[{\"era\":\"CLAN\",\"factionIds\":[30]}]}," +
                "{\"variantId\":\"late\",\"nativeKnown\":true,\"eraRows\":[{\"era\":\"REP\",\"factionIds\":[34]}]}]";
            var variants = new[]
            {
                unit, unit.Replace("\"early\"", "\"other\""), unit.Replace("\"early\"", "\"late\"").Replace("3059", "3082"),
                unit.Replace("\"early\"", "\"locked\"").Replace("\"simulationAbilities\":[]", "\"simulationAbilities\":[],\"unsupportedAbilities\":[\"TEST\"]")
            };
            string path = Path.Combine(root, "catalog.json");
            File.WriteAllText(path, "{\"schemaVersion\":3,\"chassis\":[{\"id\":\"mech\",\"name\":\"Test\",\"unitClass\":\"BattleMech\"," +
                "\"modelReferenceId\":\"placeholder\"}],\"modelReferences\":[{\"id\":\"placeholder\"}],\"variants\":[" +
                string.Join(",", variants) + "]," + support + "}");
            return LocalUnitDatabase.Load(path);
        }

        private static T Field<T>(object instance, string name) => (T)instance.GetType()
            .GetField(name, BindingFlags.Instance | BindingFlags.NonPublic).GetValue(instance);

        private static Button Button(string name)
        {
            var target = GameObject.Find(name);
            Assert.That(target, Is.Not.Null, name);
            return target.GetComponent<Button>();
        }

        private static void Click(string name) => Button(name).onClick.Invoke();

        private static void Pick(string title)
        {
            Canvas.ForceUpdateCanvases();
            var option = Object.FindObjectsByType<Button>().FirstOrDefault(button =>
                button.GetComponentInChildren<HudText>()?.text == title);
            Assert.That(option, Is.Not.Null, title);
            option.onClick.Invoke();
        }
    }
}
