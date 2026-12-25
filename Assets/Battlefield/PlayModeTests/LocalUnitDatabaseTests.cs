using System;
using System.IO;
using System.Linq;
using System.Collections;
using UnityEngine;
using UnityEngine.TestTools;
using NUnit.Framework;

namespace AlphaStrike.Battlefield
{
    public sealed class LocalUnitDatabaseTests
    {
        [Test]
        public void CatalogProfilesKeepVariantIdentityAndShareModels()
        {
            const string rows =
                "{\"id\":\"unit-a\",\"chassisId\":\"chassis\",\"unitClass\":\"BattleMech\"," +
                "\"introductionYear\":3061,\"metadata\":{\"chassis\":\"Synthetic\",\"model\":\"SYN-A\"}," +
                "\"card\":{\"TP\":\"BM\",\"PV\":33,\"SZ\":2,\"TMM\":2,\"OV\":1,\"Arm\":5,\"Str\":3," +
                "\"dmg\":{\"dmgS\":\"3\",\"dmgM\":\"0*\",\"dmgL\":\"0\"}}," +
                "\"movement\":[{\"mode\":\"\",\"inches\":14,\"primary\":true},{\"mode\":\"j\",\"inches\":6}]," +
                "\"simulationAbilities\":[\"JMPW1\",\"ART-AIS2\"]}";
            string source = "[" + rows + "," + rows.Replace("unit-a", "unit-b") + "]";
            var database = Read(source);
            Assert.That(database.TryCreateDefinition("unit-a", 5, out var unit, out var reason), Is.True, reason);
            Assert.That(unit.Id, Is.EqualTo("unit-a"));
            Assert.That(unit.DisplayName, Is.EqualTo("Synthetic SYN-A"));
            Assert.That(unit.Profile.Skill, Is.EqualTo(5));
            Assert.That(unit.Profile.Pv, Is.EqualTo(33));
            Assert.That(unit.Profile.IsPrototype, Is.False);
            Assert.That(unit.Profile.MediumDamage, Is.EqualTo("0*"));
            Assert.That(unit.GroundMove, Is.EqualTo(14));
            Assert.That(unit.JumpMove, Is.EqualTo(6));
            Assert.That(unit.Artillery[0].Code, Is.EqualTo("ART-AIS"));
            Assert.That(unit.Artillery[0].Shots, Is.EqualTo(2));
            Assert.That(unit.Profile.HasAbility("JMPW1"), Is.True);
            Assert.That(database.UnsupportedAbilitiesFor("unit-a"), Is.Empty);
            Assert.That(database.ModelReferenceIdFor("unit-b"), Is.EqualTo(database.ModelReferenceIdFor("unit-a")));
            Assert.That(database.ModelAssetKeyFor("unit-a"), Is.EqualTo("test-model"));
            var roster = new UnitRoster(BattlefieldMap.CreateFixture(MapSize.Small));
            Assert.That(roster.TryPlace(unit, Team.Allied, Hex.FromOffset(0, 0), HexDirection.North, out var state), Is.True);
            Assert.That(state.Readout.Armor, Is.EqualTo(5));
            Assert.That(state.Readout.Structure, Is.EqualTo(3));
        }

        [TestCase("BattleArmor", "BA", "j", "", UnitKind.BattleArmor, 6, 6, 0)]
        [TestCase("BattleArmor", "BA", "s", "UMU", UnitKind.BattleArmor, 0, 0, 6)]
        [TestCase("Vtol", "SV", "v", "", UnitKind.SupportVehicle, 6, 0, 0)]
        [TestCase("Vtol", "CV", "v", "", UnitKind.Vtol, 6, 0, 0)]
        public void MovementProjectionUsesPrintedModeAndPreservesSupportVtolType(string type, string cardType,
            string mode, string ability, UnitKind kind, int ground, int jump, int swim)
        {
            var database = Read("[{\"id\":\"unit\",\"chassisId\":\"chassis\",\"unitClass\":\"" + type + "\"," +
                "\"introductionYear\":3060,\"metadata\":{\"chassis\":\"Synthetic\"}," +
                "\"card\":{\"TP\":\"" + cardType + "\",\"PV\":2,\"SZ\":1,\"Str\":1,\"Arm\":0,\"TMM\":0,\"OV\":0," +
                "\"dmg\":{\"dmgS\":\"0\",\"dmgM\":\"0\",\"dmgL\":\"0\"}}," +
                "\"movement\":[{\"mode\":\"" + mode + "\",\"inches\":6,\"primary\":true}]," +
                "\"simulationAbilities\":[" + (ability.Length == 0 ? "" : "\"" + ability + "\"") + "]}]", type);
            Assert.That(database.TryCreateDefinition("unit", 4, out var unit, out var reason), Is.True, reason);
            Assert.That(unit.DisplayName, Is.EqualTo("Synthetic"));
            Assert.That(unit.Profile.Kind, Is.EqualTo(kind));
            Assert.That(unit.Profile.IsVtol, Is.EqualTo(mode == "v"));
            Assert.That(unit.GroundMove, Is.EqualTo(ground));
            Assert.That(unit.JumpMove, Is.EqualTo(jump));
            Assert.That(unit.SwimMove, Is.EqualTo(swim));
        }

        [Test]
        public void BlockedVariantsRemainIndexedAndGenericInfantryUsesAnExplicitPrototype()
        {
            var database = Read("[{\"id\":\"blocked\",\"chassisId\":\"chassis\",\"unitClass\":\"BattleMech\"," +
                "\"introductionYear\":2800,\"metadata\":{},\"implementationBlock\":\"Unsupported movement mode\"}]");
            Assert.That(database.VariantIds, Does.Contain("blocked"));
            Assert.That(database.TryCreateDefinition("blocked", 4, out _, out var reason), Is.False);
            Assert.That(reason, Is.EqualTo("Unsupported movement mode"));
            Assert.That(database.TryCreateDefinition("missing", 4, out _, out _), Is.False);
            Assert.That(database.TryCreateDefinition(LocalUnitDatabase.GenericInfantryId, 3, out var infantry, out _), Is.True);
            Assert.That(infantry.Profile.Kind, Is.EqualTo(UnitKind.ConventionalInfantry));
            Assert.That(infantry.Profile.IsPrototype, Is.True);
            Assert.That(infantry.Profile.Skill, Is.EqualTo(3));
        }

        [Test]
        public void EraAndClassPolicyCanChangeWithoutReimport()
        {
            const string rows =
                "[{\"id\":\"future\",\"chassisId\":\"chassis\",\"unitClass\":\"BattleMech\"," +
                "\"introductionYear\":3062,\"metadata\":{\"chassis\":\"Synthetic\"}," +
                "\"card\":{\"TP\":\"BM\",\"PV\":2,\"SZ\":1,\"Str\":1,\"Arm\":0,\"TMM\":0,\"OV\":0," +
                "\"dmg\":{\"dmgS\":\"0\",\"dmgM\":\"0\",\"dmgL\":\"0\"}}," +
                "\"movement\":[{\"mode\":\"\",\"inches\":6,\"primary\":true}],\"simulationAbilities\":[]}]";
            var stock = Read(rows);
            Assert.That(stock.VariantIds, Does.Contain("future"));
            Assert.That(stock.GetEligibility("future").ImplementationBlock, Is.Null);
            Assert.That(stock.GetEligibility("future").EraBlock, Is.EqualTo("Past configured introduction year"));
            Assert.That(stock.TryCreateDefinition("future", 4, out _, out _), Is.False);

            var custom = Read(rows, policy: new UnitUnlockPolicy(3062, new[] { "BattleMech" }, true));
            Assert.That(custom.TryCreateDefinition("future", 4, out _, out var reason), Is.True, reason);

            var restricted = Read(rows, policy: new UnitUnlockPolicy(3062, Array.Empty<string>(), false));
            Assert.That(restricted.GetEligibility("future").EraBlock, Is.Null);
            Assert.That(restricted.GetEligibility("future").PolicyBlock, Is.EqualTo("Unit class disabled by policy"));
            Assert.That(restricted.TryCreateDefinition("future", 4, out _, out _), Is.False);
            Assert.That(restricted.TryCreateDefinition(LocalUnitDatabase.GenericInfantryId, 4, out _, out _), Is.False);
        }

        [TestCase("AerospaceFighter", "AF")]
        [TestCase("ConventionalInfantry", "CI")]
        [TestCase("Naval", "CV")]
        public void UnsupportedCatalogTypesCannotBeUnlockedByPolicy(string type, string cardType)
        {
            var database = Read("[{\"id\":\"future\",\"chassisId\":\"chassis\",\"unitClass\":\"" + type + "\"," +
                "\"introductionYear\":3100,\"metadata\":{},\"card\":{\"TP\":\"" + cardType + "\"}}]", type,
                policy: new UnitUnlockPolicy(3150, new[] { type }, true));
            Assert.That(database.VariantIds, Does.Contain("future"));
            Assert.That(database.GetEligibility("future").EraBlock, Is.Null);
            Assert.That(database.GetEligibility("future").PolicyBlock, Is.Null);
            Assert.That(database.GetEligibility("future").ImplementationBlock, Is.EqualTo("Unsupported unit type"));
            Assert.That(database.TryCreateDefinition("future", 4, out _, out _), Is.False);
        }

        [Test]
        public void UnknownIntroductionYearRemainsIndexedAndLockedByEra()
        {
            var database = Read("[{\"id\":\"undated\",\"chassisId\":\"chassis\",\"unitClass\":\"BattleMech\"," +
                "\"introductionYear\":null,\"metadata\":{},\"card\":{\"TP\":\"BM\"}}]");
            Assert.That(database.VariantIds, Does.Contain("undated"));
            Assert.That(database.GetEligibility("undated").EraBlock, Is.EqualTo("Missing or invalid introduction year"));
            Assert.That(database.TryCreateDefinition("undated", 4, out _, out _), Is.False);
        }

        [Test]
        public void HistoricalQueriesKeepEraEvidenceSeparateFromCutoffAndUnsupportedProfiles()
        {
            var row = "{\"id\":\"synthetic\",\"chassisId\":\"chassis\",\"unitClass\":\"BattleMech\"," +
                "\"introductionYear\":3030,\"metadata\":{\"chassis\":\"Synthetic\",\"model\":\"SYN-01\"}," +
                "\"card\":{\"TP\":\"BM\",\"PV\":25,\"SZ\":2,\"Arm\":4,\"Str\":2,\"TMM\":0,\"OV\":0," +
                "\"dmg\":{\"dmgS\":\"2\",\"dmgM\":\"0*\",\"dmgL\":\"0\"}}," +
                "\"movement\":[{\"mode\":\"\",\"inches\":8,\"primary\":true}],\"simulationAbilities\":[]}";
            var later = row.Replace("synthetic", "later").Replace("3030", "3062");
            var unsupported = row.Replace("synthetic", "blocked").Replace("\"simulationAbilities\":[]",
                "\"simulationAbilities\":[\"UNKNOWN\"],\"unsupportedAbilities\":[\"UNKNOWN\"]");
            const string history = ",\"nativeAvailability\":{\"factions\":[{\"id\":5,\"name\":\"Test Faction\"}]}," +
                "\"historyFactions\":[{\"id\":\"TF\",\"name\":\"Test Faction\",\"mulIds\":[5],\"periods\":[{\"start\":3035,\"end\":3067}]}," +
                "{\"id\":\"ALIAS\",\"name\":\"Different Group\",\"mulIds\":[5],\"periods\":[{\"start\":3010}]}]," +
                "\"availability\":[{\"variantId\":\"synthetic\",\"nativeKnown\":true,\"eraRows\":[" +
                "{\"era\":\"SW-LL\",\"factionIds\":[5]},{\"era\":\"SW-LR\",\"factionIds\":[5]},{\"era\":\"CW\",\"factionIds\":[5]}]}]";
            var database = Read("[" + row + "," + later + "," + unsupported + "]", extra: history);

            Assert.That(database.EraForYear(3061), Is.EqualTo("CLAN"));
            Assert.That(database.EraForYear(3062), Is.EqualTo("CW"));
            Assert.That(database.RecordedEras("synthetic", "mul:5"), Is.EqualTo(new[] { "SW-LR", "CW" }));
            Assert.That(database.GetHistoricalAvailability("synthetic", era: "SW-LL"), Is.EqualTo(HistoricalAvailability.ConflictingEvidence));
            Assert.That(database.GetHistoricalAvailability("synthetic", 3029), Is.EqualTo(HistoricalAvailability.BeforeIntroduction));
            Assert.That(database.GetHistoricalAvailability("synthetic", 3055), Is.EqualTo(HistoricalAvailability.UnlistedInEra));
            Assert.That(database.GetHistoricalAvailability("synthetic", 3063, factionId: "TF"), Is.EqualTo(HistoricalAvailability.ListedInEra));
            Assert.That(database.GetHistoricalAvailability("synthetic", 3063, factionId: "ALIAS"), Is.EqualTo(HistoricalAvailability.Unknown));
            Assert.That(database.GetHistoricalAvailability("synthetic", 3033, factionId: "TF"), Is.EqualTo(HistoricalAvailability.FactionInactive));
            Assert.That(database.GetHistoricalAvailability("later", 3063), Is.EqualTo(HistoricalAvailability.Unknown));
            Assert.That(database.TryCreateHistoricalDefinition("synthetic", 4, 3063, "mul:5", out _, out var reason), Is.True, reason);
            Assert.That(database.TryCreateHistoricalDefinition("synthetic", 4, 3055, "mul:5", out _, out _), Is.False);
            Assert.That(database.TryCreateDefinition("later", 4, out _, out _, applyCutoff: false), Is.True);
            Assert.That(database.TryCreateDefinition("blocked", 4, out _, out _, applyCutoff: false), Is.False);
            Assert.That(database.UnsupportedAbilitiesFor("blocked"), Is.EqualTo(new[] { "UNKNOWN" }));

            var filter = new UnitCatalogQuery { Chassis = "synt", Variant = "syn-01", UnitClass = "BattleMech",
                IntroducedBy = 3050, Year = 3063, Era = "CW", FactionId = "mul:5", MinimumPv = 24, MaximumPv = 25, PlayableOnly = true };
            var matches = new System.Collections.Generic.List<CatalogUnit>(database.Query(filter));
            Assert.That(matches.Count, Is.EqualTo(1));
            Assert.That(matches[0].Id, Is.EqualTo("synthetic"));
            var draft = new ArmyDraft(database) { Year = 3040, FactionId = "mul:5" };
            var generation = new ArmyDraft.RandomSettings(100, 2, 4, new[] { "BattleMech" },
                new[] { 1, 1, 1, 1 }, false, false);
            Assert.That(draft.Generate(generation, default, new System.Random(1), out var legal), Is.Null);
            Assert.That(legal.Select(slot => slot.VariantId), Is.EqualTo(new[] { "synthetic", "synthetic" }));
            draft.Year = 3055;
            Assert.That(draft.Generate(generation, default, new System.Random(1), out _), Is.Not.Null);
            draft.Historical = false;
            Assert.That(draft.Generate(generation, default, new System.Random(1), out var open), Is.Null);
            Assert.That(open.Select(slot => slot.VariantId), Is.EqualTo(new[] { "synthetic", "synthetic" }));
            filter.MinimumPv = 26;
            Assert.That(database.Query(filter), Is.Empty);
        }

        [Test]
        public void BrowserFiltersPreservePrintedDamageAndArcAbilities()
        {
            const string row = "{\"id\":\"arc\",\"chassisId\":\"chassis\",\"unitClass\":\"BattleMech\"," +
                "\"introductionYear\":3061,\"metadata\":{\"chassis\":\"Synthetic\",\"model\":\"SYN-X\",\"techBase\":\"Clan\"}," +
                "\"implementationBlock\":\"Unsupported arc card\",\"card\":{\"TP\":\"BM\",\"PV\":31,\"SZ\":3,\"TMM\":null," +
                "\"OV\":2,\"usesOV\":true,\"MV\":\"10\\\"j\",\"Arm\":6,\"Str\":4,\"Th\":1,\"usesTh\":true,\"usesE\":true,\"usesArcs\":true," +
                "\"specials\":[\"TUR(AMS)\",\"CASEII\"],\"dmg\":{\"dmgS\":\"0*\",\"dmgM\":\"0\",\"dmgL\":\"0\",\"dmgE\":\"0\"}," +
                "\"frontArc\":{\"STD\":{\"dmgS\":\"2\",\"dmgM\":\"1\",\"dmgL\":\"0\",\"dmgE\":\"0\"}," +
                "\"CAP\":{\"dmgE\":\"3\"},\"specials\":[\"ECM\"]}}," +
                "\"movement\":[{\"mode\":\"j\",\"inches\":10,\"primary\":true}],\"simulationAbilities\":[]}";
            var database = Read("[" + row + "]");
            var query = new UnitCatalogQuery { Search = "syn-x", TechnologyBase = "Clan", MovementMode = "j",
                MinimumMovement = 10, MinimumSize = 3, MaximumSize = 3, MinimumPv = 30, MaximumPv = 32,
                RequiredSua = "AMS, ECM", DamageRange = CatalogDamageRange.Extreme, MinimumDamage = 3 };
            Assert.That(database.Query(query).Single().Id, Is.EqualTo("arc"));
            query.PlayableOnly = true;
            Assert.That(database.Query(query), Is.Empty);
            query.PlayableOnly = false;
            query.RequiredSua = "CASE";
            Assert.That(database.Query(query), Is.Empty);
            string detail = database.BrowserCard("arc", query);
            StringAssert.Contains("TMM —", detail);
            StringAssert.Contains("0* / 0 / 0 / 0", detail);
            StringAssert.Contains("CAP — / — / — / 3", detail);
            StringAssert.Contains("Unsupported arc card", detail);
        }

        [UnityTest]
        public IEnumerator BrowserRecyclesRowsAndKeepsLockedEntriesInspectable()
        {
            const string row = "{\"id\":\"variant-@\",\"chassisId\":\"chassis\",\"unitClass\":\"BattleMech\"," +
                "\"introductionYear\":3061,\"metadata\":{\"chassis\":\"Synthetic\",\"model\":\"SYN-@\"}," +
                "\"card\":{\"TP\":\"BM\",\"PV\":31,\"SZ\":3,\"TMM\":2,\"OV\":0,\"MV\":\"8\\\"\",\"Arm\":6,\"Str\":4," +
                "\"dmg\":{\"dmgS\":\"2\",\"dmgM\":\"1\",\"dmgL\":\"0\"}}," +
                "\"movement\":[{\"mode\":\"\",\"inches\":8,\"primary\":true}],\"simulationAbilities\":[]}";
            string variants = string.Join(",", Enumerable.Range(0, 1200).Select(i => row.Replace("@", i.ToString("D4"))));
            var database = Read("[" + variants + "," + row.Replace("@", "locked").Replace("\"introductionYear\":3061", "\"introductionYear\":3062") + "]");
            var screen = new GameObject("Browser test canvas", typeof(Canvas));
            try
            {
                var canvas = screen.GetComponent<Canvas>();
                canvas.renderMode = RenderMode.ScreenSpaceOverlay;
                var browser = new UnitBrowser((RectTransform)canvas.transform, database, () => { });
                browser.Open(1280, 720, 42);
                Canvas.ForceUpdateCanvases();
                yield return null;
                Assert.That(browser.VariantCount, Is.EqualTo(1200));
                Assert.That(GameObject.Find("Damage range filter"), Is.Null);
                foreach (string field in new[] { "PV", "Size", "Short", "Medium", "Long" })
                {
                    Assert.That(GameObject.Find(field + " Min"), Is.Not.Null);
                    Assert.That(GameObject.Find(field + " Max"), Is.Not.Null);
                }
                GameObject.Find("Long Max").GetComponent<TMPro.TMP_InputField>().text = "0";
                GameObject.Find("Short Min").GetComponent<TMPro.TMP_InputField>().text = "2";
                GameObject.Find("PV Max").GetComponent<TMPro.TMP_InputField>().text = "31";
                GameObject.Find("Size Min").GetComponent<TMPro.TMP_InputField>().text = "3";
                GameObject.Find("Medium Max").GetComponent<TMPro.TMP_InputField>().text = "0";
                yield return new WaitForSecondsRealtime(.22f);
                browser.Tick();
                Assert.That(browser.VariantCount, Is.Zero);
                GameObject.Find("Medium Max").GetComponent<TMPro.TMP_InputField>().text = "";
                yield return new WaitForSecondsRealtime(.22f);
                browser.Tick();
                Assert.That(browser.VariantCount, Is.EqualTo(1200));
                var firstLabel = GameObject.Find("Unit list row 1").GetComponentInChildren<TMPro.TMP_Text>();
                firstLabel.ForceMeshUpdate();
                Assert.That(firstLabel.textInfo.characterInfo.Take(firstLabel.textInfo.characterCount).Any(c => c.isVisible), Is.True);
                browser.SelectRow(0);
                Assert.That(browser.VisibleRowObjects, Is.InRange(2, 24));
                browser.SelectRow(1);
                Assert.That(browser.Selection.Id, Is.EqualTo("variant-0000"));
                browser.ToggleLocked();
                Assert.That(browser.VariantCount, Is.EqualTo(1201));
                browser.SelectRow(1201);
                Assert.That(browser.Selection.Id, Is.EqualTo("variant-locked"));
                Assert.That(database.TryCreateDefinition(browser.Selection.Id, 4, out _, out _), Is.False);
                browser.Reset();
                Assert.That(browser.VariantCount, Is.EqualTo(1200));
                Assert.That(GameObject.Find("Damage range filter"), Is.Null);
                foreach (string field in new[] { "PV", "Size", "Short", "Medium", "Long" })
                {
                    Assert.That(GameObject.Find(field + " Min"), Is.Not.Null);
                    Assert.That(GameObject.Find(field + " Max"), Is.Not.Null);
                }
                GameObject.Find("Long Max").GetComponent<TMPro.TMP_InputField>().text = "0";
                GameObject.Find("Short Min").GetComponent<TMPro.TMP_InputField>().text = "2";
                GameObject.Find("PV Max").GetComponent<TMPro.TMP_InputField>().text = "31";
                GameObject.Find("Size Min").GetComponent<TMPro.TMP_InputField>().text = "3";
                GameObject.Find("Medium Max").GetComponent<TMPro.TMP_InputField>().text = "0";
                yield return new WaitForSecondsRealtime(.22f);
                browser.Tick();
                Assert.That(browser.VariantCount, Is.Zero);
                GameObject.Find("Medium Max").GetComponent<TMPro.TMP_InputField>().text = "";
                yield return new WaitForSecondsRealtime(.22f);
                browser.Tick();
                Assert.That(browser.VariantCount, Is.EqualTo(1200));
                Assert.That(browser.Selection.Id, Is.Null);
                browser.Close();
                Assert.That(browser.IsOpen, Is.False);
                browser.ConfigurePicker("Add unit", 3061, "mul:5", _ => null, _ => { });
                browser.Open(1280, 720, 42);
                Assert.That(GameObject.Find("Historical year").GetComponent<TMPro.TMP_InputField>().interactable, Is.False);
                browser.Close();
            }
            finally { UnityEngine.Object.Destroy(screen); }
        }

        [Test]
        public void ArmyDraftPreservesSkillAndTrainingWhileRecheckingHistoryAndCompatibility()
        {
            const string card = "{\"id\":\"early\",\"chassisId\":\"chassis\",\"unitClass\":\"BattleMech\",\"introductionYear\":3058," +
                "\"metadata\":{\"chassis\":\"Synthetic\",\"model\":\"SYN-A\"}," +
                "\"card\":{\"TP\":\"BM\",\"PV\":35,\"SZ\":2,\"Arm\":4,\"Str\":2,\"TMM\":1,\"OV\":1," +
                "\"dmg\":{\"dmgS\":\"3\",\"dmgM\":\"2\",\"dmgL\":\"0\"}}," +
                "\"movement\":[{\"mode\":\"\",\"inches\":8,\"primary\":true}],\"simulationAbilities\":[]}";
            const string history = ",\"nativeAvailability\":{\"factions\":[{\"id\":5,\"name\":\"A\"},{\"id\":30,\"name\":\"B\"}]}," +
                "\"historyFactions\":[{\"id\":\"a\",\"name\":\"A\",\"mulIds\":[5],\"periods\":[{\"start\":3000}]}," +
                "{\"id\":\"b\",\"name\":\"B\",\"mulIds\":[30],\"periods\":[{\"start\":3000}]}]," +
                "\"availability\":[{\"variantId\":\"early\",\"nativeKnown\":true,\"eraRows\":[{\"era\":\"CLAN\",\"factionIds\":[5]}]}]";
            var later = card.Replace("\"early\"", "\"later\"").Replace("3058", "3062").Replace("35", "40");
            var incompatible = card.Replace("\"early\"", "\"blocked\"")
                .Replace("\"simulationAbilities\":[]", "\"simulationAbilities\":[],\"unsupportedAbilities\":[\"TEST\"]");
            var database = Read("[" + card + "," + later + "," + incompatible + "]", extra: history);
            var draft = new ArmyDraft(database);
            var rules = new ArmySetupRules(true, true, true, true);
            Assert.That(draft.TryAdd("early", out _), Does.Contain("faction"));
            draft.FactionId = "mul:5";
            Assert.That(draft.TryAdd("early", out var first), Is.Null);
            draft.FactionId = "mul:30";
            Assert.That(draft.SelectionBlock("early"), Does.Contain("UnlistedInEra"));
            Assert.That(draft.TryDuplicate(first, out _), Is.Not.Null);
            draft.FactionId = "mul:5";
            draft.Year = 3057;
            Assert.That(draft.SelectionBlock("early"), Does.Contain("BeforeIntroduction"));
            draft.Year = 3061;
            Assert.That(first.Pv, Is.EqualTo(35));
            Assert.That(draft.TrySetSkill(first, 3), Is.Null);
            Assert.That(first.Pv, Is.EqualTo(42));
            Assert.That(draft.ToggleSpa(first, "Sniper"), Is.Null);
            Assert.That(first.Definition.Profile.PilotTraining.Cost, Is.EqualTo(3));
            Assert.That(first.Pv, Is.EqualTo(42));
            Assert.That(draft.TrySetSkill(first, 4), Does.Contain("Skill 4"));
            Assert.That(draft.TryDuplicate(first, out var duplicate), Is.Null);
            Assert.That(duplicate, Is.Not.SameAs(first));
            Assert.That(draft.TryReplace(duplicate, "later"), Is.Not.Null);
            draft.Historical = false;
            Assert.That(draft.TryReplace(duplicate, "later"), Is.Null);
            Assert.That(duplicate.Skill, Is.EqualTo(3));
            Assert.That(duplicate.Definition.Profile.PilotTraining.Cost, Is.EqualTo(3));
            Assert.That(duplicate.Definition.Profile.Pv, Is.EqualTo(40));
            Assert.That(duplicate.Pv, Is.EqualTo(48));
            Assert.That(draft.TryReplace(duplicate, "blocked"), Is.Not.Null);
            Assert.That(draft.TryAdd("blocked", out _), Is.Not.Null);
            Assert.That(duplicate.Definition.Id, Is.EqualTo("later"));
            draft.CycleOfficer(first);
            draft.ToggleCommand(CommandAbility.SmallUnitActions);
            draft.SupportBudget = 5;
            Assert.That(draft.ChangeSupport(BattlefieldSupport.LightMines, true, rules), Is.True);
            Assert.That(draft.SpentBsp, Is.EqualTo(.5m));
            draft.Budget = 89;
            Assert.That(draft.TotalPv, Is.EqualTo(90));
            Assert.That(draft.Blocks(rules), Has.Some.Contains("Over the PV limit by 1"));
            draft.AllowSandboxPvOverage = true;
            Assert.That(draft.PvOverage, Is.EqualTo(1));
            Assert.That(draft.Blocks(rules), Is.Empty);
            Assert.That(draft.TryAdd("blocked", out _), Is.Not.Null);
            Assert.That(draft.TryReplace(duplicate, "blocked"), Is.Not.Null);
            draft.Historical = true;
            Assert.That(draft.PvLimitWaived, Is.False);
            Assert.That(draft.Blocks(rules), Has.Some.Contains("Over the PV limit by 1"));
            Assert.That(draft.Blocks(rules), Has.Some.Contains("Past configured introduction year"));
            draft.Historical = false;
            draft.Budget = 90;
            Assert.That(draft.Blocks(rules), Is.Empty);
            var frozen = draft.Snapshot();
            Assert.That(frozen.Commander, Is.EqualTo(0));
            draft.Remove(first);
            Assert.That(draft.Blocks(rules), Has.Some.Contains("force commander"));
            Assert.That(frozen.Units.Count, Is.EqualTo(2));
            Assert.That(frozen.Units[0].Id, Is.EqualTo("early"));
        }

        [Test]
        public void ArmyBuilderBrowserUsesTheConfiguredForceAndVerifiedFactionYears()
        {
            const string card = "{\"id\":\"league\",\"chassisId\":\"chassis\",\"unitClass\":\"BattleMech\"," +
                "\"introductionYear\":3058,\"metadata\":{\"chassis\":\"Synthetic\",\"model\":\"SYN-A\"}," +
                "\"card\":{\"TP\":\"BM\",\"PV\":35,\"SZ\":2,\"Arm\":4,\"Str\":2,\"TMM\":1,\"OV\":1," +
                "\"dmg\":{\"dmgS\":\"3\",\"dmgM\":\"2\",\"dmgL\":\"0\"}}," +
                "\"movement\":[{\"mode\":\"\",\"inches\":8,\"primary\":true}],\"simulationAbilities\":[]}";
            const string history = ",\"nativeAvailability\":{\"factions\":[{\"id\":30,\"name\":\"Free Worlds League\"}," +
                "{\"id\":74,\"name\":\"Marik-Stewart Commonwealth (FWL)\"},{\"id\":5,\"name\":\"Capellan Confederation\"},{\"id\":34,\"name\":\"Mercenary\"}]}," +
                "\"historyFactions\":[{\"id\":\"FWL\",\"name\":\"Free Worlds League\",\"mulIds\":[30],\"periods\":[{\"start\":2271}]}," +
                "{\"id\":\"MSC\",\"name\":\"Marik-Stewart Commonwealth\",\"mulIds\":[74],\"periods\":[{\"start\":3082,\"end\":3138}]}," +
                "{\"id\":\"CC\",\"name\":\"Capellan Confederation\",\"mulIds\":[5],\"periods\":[{\"start\":2367}]}]," +
                "\"availability\":[{\"variantId\":\"league\",\"nativeKnown\":true,\"eraRows\":[{\"era\":\"CLAN\",\"factionIds\":[30,34]}]}," +
                "{\"variantId\":\"successor\",\"nativeKnown\":true,\"eraRows\":[{\"era\":\"CLAN\",\"factionIds\":[74,5]}," +
                "{\"era\":\"REP\",\"factionIds\":[74]}]}]";
            var successor = card.Replace("\"league\"", "\"successor\"").Replace("SYN-A", "SYN-B");
            var future = card.Replace("\"league\"", "\"future\"").Replace("3058", "3062").Replace("SYN-A", "SYN-F");
            var locked = card.Replace("\"league\"", "\"locked\"").Replace("SYN-A", "SYN-Z")
                .Replace("\"simulationAbilities\":[]", "\"simulationAbilities\":[],\"unsupportedAbilities\":[\"TEST\"]");
            var database = Read($"[{card},{successor},{future},{locked}]", extra: history);
            Assert.That(database.HistoricalFactions(3061).Select(option => option.Key), Is.EquivalentTo(new[] { "mul:30", "mul:5", "mul:34" }));
            Assert.That(database.HistoricalFactions(3057).Any(option => option.Key == "mul:34"), Is.False);
            Assert.That(database.HistoricalFactions(3058).Any(option => option.Key == "mul:34"), Is.True);
            Assert.That(database.HistoricalFactions(3081).Any(option => option.Key == "mul:74"), Is.False);
            Assert.That(database.HistoricalFactions(3082).Any(option => option.Key == "mul:74"), Is.True);
            Assert.That(database.HistoricalFactions(3139).Any(option => option.Key == "mul:74"), Is.False);
            Assert.That(database.GetHistoricalAvailability("successor", 3061, factionId: "mul:74"),
                Is.EqualTo(HistoricalAvailability.FactionInactive));
            Assert.That(database.GetHistoricalAvailability("successor", 3082, factionId: "MSC"),
                Is.EqualTo(HistoricalAvailability.ListedInEra));
            var draft = new ArmyDraft(database) { FactionId = "mul:74" };
            Assert.That(draft.TryAdd("successor", out _), Does.Contain("inactive"));
            draft.Historical = false;
            Assert.That(draft.TryAdd("successor", out _), Is.Null);
            Assert.That(draft.TryAdd("locked", out _), Is.Not.Null);

            var screen = new GameObject("Historical army UI test canvas", typeof(Canvas));
            try
            {
                T Find<T>(string name) where T : Component =>
                    screen.GetComponentsInChildren<T>().Single(item => item.name == name);
                void Click(string name) => Find<UnityEngine.UI.Button>(name).onClick.Invoke();
                string Results() => Find<HudText>("Result count").text;
                void Faction(string side, string expected)
                {
                    Click(side + " faction");
                    var options = screen.GetComponentsInChildren<UnityEngine.UI.Button>()
                        .Where(button => button.name.StartsWith("Available options row", StringComparison.Ordinal)).ToArray();
                    if (expected != "Marik-Stewart Commonwealth (FWL)")
                        Assert.That(options.Select(o => o.GetComponentInChildren<HudText>().text),
                            Has.None.Contains("Marik-Stewart"));
                    options.Single(button => button.GetComponentInChildren<HudText>().text == expected).onClick.Invoke();
                }

                var builder = new ArmyBuilderView((RectTransform)screen.transform, database,
                    () => new ArmySetupRules(true, true, true, true), _ => true, () => { });
                builder.Open(1280, 720, 42);
                foreach (string side in new[] { "BLUFOR", "REDFOR" })
                    Assert.That(Find<UnityEngine.UI.Button>(side + " faction").GetComponentInChildren<HudText>().text, Is.EqualTo("Mercenary"));
                Assert.That(Results(), Does.StartWith("4 variants"));
                Faction("BLUFOR", "Free Worlds League");
                Faction("REDFOR", "Capellan Confederation");
                Assert.That(Results(), Does.StartWith("4 variants"));

                var input = Find<TMPro.TMP_InputField>("Battle year");
                input.text = "3082";
                Assert.That(Results(), Does.StartWith("4 variants"));
                Faction("REDFOR", "Marik-Stewart Commonwealth (FWL)");
                Assert.That(Results(), Does.StartWith("4 variants"));
                input.text = "3061";
                Assert.That(Results(), Does.StartWith("4 variants"));
                Assert.That(Find<UnityEngine.UI.Button>("REDFOR faction").GetComponentInChildren<HudText>().text,
                    Does.Contain("Unavailable"));
                Faction("REDFOR", "Capellan Confederation");

                var pointer = new UnityEngine.EventSystems.PointerEventData(null)
                    { button = UnityEngine.EventSystems.PointerEventData.InputButton.Left };
                void Drop(string row, string target)
                {
                    var handle = Find<ArmyDragHandle>(row);
                    pointer.pointerDrag = handle.gameObject;
                    handle.OnBeginDrag(pointer);
                    var rect = Find<RectTransform>(target + " column");
                    pointer.position = RectTransformUtility.WorldToScreenPoint(null, rect.TransformPoint(rect.rect.center));
                    pointer.pointerDrag.GetComponent<ArmyDragSurface>().OnEndDrag(pointer);
                }
                void CheckLocked(string row, string reason)
                {
                    var handle = Find<ArmyDragHandle>(row);
                    pointer.pointerDrag = handle.gameObject;
                    Assert.That(Find<UnityEngine.UI.Button>(row).GetComponentInChildren<HudText>().color,
                        Is.EqualTo(HudWidgets.Secondary));
                    Assert.That(Find<HudHint>(row).Explanation, Does.Contain(reason));
                    handle.OnBeginDrag(pointer);
                    Assert.That(pointer.pointerDrag, Is.SameAs(handle.gameObject));
                    handle.OnEndDrag(pointer);
                }

                Click("Unit list row 1");
                CheckLocked("Unit list row 4", "introduction year");
                CheckLocked("Unit list row 5", "SUA");
                Assert.That(Find<HudHint>("Unit list row 2").Explanation,
                    Does.Contain("BLUFOR · Available").And.Contain("REDFOR · Historical availability"));
                Click("Hide illegal units");
                Assert.That(Results(), Does.StartWith("2 variants"));
                Assert.That(Find<HudHint>("Unit list row 2").Explanation, Does.Contain("BLUFOR · Available"));
                Faction("REDFOR", "Free Worlds League");
                Assert.That(Results(), Does.StartWith("1 variant"));
                Faction("REDFOR", "Capellan Confederation");
                Assert.That(Results(), Does.StartWith("2 variants"));
                Click("Hide illegal units");
                Assert.That(Results(), Does.StartWith("4 variants"));
                Drop("Unit list row 2", "REDFOR");
                Assert.That(Find<HudText>("REDFOR tally").text, Does.Contain("0 units"));
                Assert.That(Find<HudText>("Message").text, Does.Contain("REDFOR").And.Contain("UnlistedInEra"));
                Drop("Unit list row 2", "BLUFOR");
                Drop("Unit list row 3", "REDFOR");
                Assert.That(Find<HudText>("BLUFOR tally").text, Does.Contain("1 unit"));
                Assert.That(Find<HudText>("REDFOR tally").text, Does.Contain("1 unit"));

                Find<TMPro.TMP_InputField>("PV budget").text = "25";
                Assert.That(Find<HudText>("BLUFOR PV").text, Is.EqualTo("35/25 PV"));
                Assert.That(Find<HudText>("REDFOR PV").text, Is.EqualTo("35/25 PV"));
                Assert.That(Find<UnityEngine.UI.Button>("Start army battle").interactable, Is.False);
                Click("Selection mode");
                Assert.That(Results(), Does.StartWith("4 variants"));
                Click("Sandbox PV limit");
                Assert.That(Find<UnityEngine.UI.Button>("Start army battle").interactable, Is.True);
                Assert.That(Find<HudHint>("Unit list row 5").Explanation, Does.Contain("SUA"));
                CheckLocked("Unit list row 5", "SUA");
                Click("Hide illegal units");
                Assert.That(Results(), Does.StartWith("3 variants"));
                Click("Toggle catalog filters");
                Assert.That(Find<TMPro.TMP_InputField>("Historical year").interactable, Is.False);
                Click("Reset browser filters");
                Click("Toggle catalog filters");
                Assert.That(Results(), Does.StartWith("4 variants"));
            }
            finally { UnityEngine.Object.DestroyImmediate(screen); }
        }

        [Test]
        public void ArmyDeploymentUsesDistinctHomeZonesUpToCapacity()
        {
            var map = BattlefieldMap.Create(MapSize.Large, _ => new Tile("clear", 0));
            var cells = new System.Collections.Generic.HashSet<Hex>();
            foreach (Team side in new[] { Team.Allied, Team.Enemy })
                for (int slot = 0; slot < ArmyDraft.MaxUnits; slot++)
                {
                    var hex = ArmyBattleSetup.DeploymentHex(map, side, slot, ArmyDraft.MaxUnits);
                    Assert.That(map.Contains(hex), Is.True);
                    Assert.That(cells.Add(hex), Is.True);
                }
        }

        [Test]
        public void InvalidSchemaAndDuplicateIdsAreRejected()
        {
            const string row = "{\"id\":\"duplicate\",\"chassisId\":\"chassis\",\"unitClass\":\"BattleMech\"," +
                "\"metadata\":{\"year\":3050}}";
            Assert.Throws<InvalidDataException>(() => Read("[]", schema: 1));
            Assert.Throws<InvalidDataException>(() => Read("[" + row + "," + row + "]"));
        }

        private static LocalUnitDatabase Read(string rows, string classification = "BattleMech", int schema = LocalUnitDatabase.SchemaVersion,
            UnitUnlockPolicy policy = null, string extra = "")
        {
            string file = Path.Combine(Path.GetTempPath(), "AlphaStrike-CatalogTest-" + Guid.NewGuid() + ".json");
            try
            {
                File.WriteAllText(file, "{\"schemaVersion\":" + schema + "," +
                    "\"modelReferences\":[{\"id\":\"model\",\"assetKey\":\"test-model\"}]," +
                    "\"chassis\":[{\"id\":\"chassis\",\"name\":\"Synthetic\",\"unitClass\":\"" + classification +
                    "\",\"modelReferenceId\":\"model\"}],\"variants\":" + rows + extra + "}");
                return LocalUnitDatabase.Load(file, policy);
            }
            finally { File.Delete(file); }
        }
    }
}
