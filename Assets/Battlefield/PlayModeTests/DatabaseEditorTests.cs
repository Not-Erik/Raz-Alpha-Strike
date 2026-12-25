using System;
using System.Collections;
using System.IO;
using System.Linq;
using NUnit.Framework;
using TMPro;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using UnityEngine.UI;
using static AlphaStrike.Battlefield.DatabaseOverrides;

namespace AlphaStrike.Battlefield
{
    public sealed class DatabaseEditorTests
    {
        private const string Chassis = "custom:steel";
        private const string Unit = "custom:steel-a";
        private const string Asset = "painting-pilot/steel:asset";

        [UnityTest]
        public IEnumerator DatabaseCategoryCaptionsFitAtBothUiScaleLimits()
        {
            const string key = "AlphaStrike.HudScale";
            float? previous = PlayerData.HasKey(key) ? PlayerData.GetFloat(key) : null;
            try
            {
                foreach (float scale in new[] { 1f, 1.625f })
                {
                    PlayerData.SetFloat(key, scale);
                    yield return SceneManager.LoadSceneAsync("Battlefield");
                    MainMenuTestNavigation.Open();
                    GameObject.Find("Editors").GetComponent<Button>().onClick.Invoke();
                    GameObject.Find("Database Editor").GetComponent<Button>().onClick.Invoke();
                    Canvas.ForceUpdateCanvases();

                    var first = GameObject.Find("Database tabs").GetComponentsInChildren<TMP_Text>();
                    var second = GameObject.Find("Strategic database tabs").GetComponentsInChildren<TMP_Text>();
                    Assert.That(first.Select(label => label.text), Is.EqualTo(new[] { "Units", "Unit Models", "Pilots", "Objects" }));
                    Assert.That(second.Select(label => label.text), Is.EqualTo(new[] { "Systems", "Factions", "Events" }));
                    foreach (var label in first.Concat(second))
                        Assert.That(label.rectTransform.rect.width, Is.GreaterThanOrEqualTo(label.GetPreferredValues(label.text).x),
                            $"{label.text} at scale {scale}");
                    var placeholder = (TMP_Text)GameObject.Find("Search entries").GetComponent<TMP_InputField>().placeholder;
                    Assert.That(placeholder.rectTransform.rect.height, Is.GreaterThanOrEqualTo(placeholder.GetPreferredValues(placeholder.text).y),
                        $"Search hint at scale {scale}");
                }
            }
            finally
            {
                if (previous.HasValue) PlayerData.SetFloat(key, previous.Value);
                else PlayerData.DeleteKey(key);
            }
        }

        [Test]
        public void ProjectsOverridesWithoutWritingOrMutatingTheBaseline()
        {
            var baseline = LocalUnitDatabase.EmptyForEditor();
            var data = Sample();
            var effective = baseline.WithOverrides(data);
            Assert.That(baseline.VariantIds, Is.Empty);
            Assert.That(effective.TryCreateDefinition(Unit, 4, out var unit, out string error), Is.True, error);
            Assert.That(unit.Profile.Pv, Is.EqualTo(25));
            Assert.That(unit.GroundMove, Is.EqualTo(8));
            Assert.That(unit.Profile.MediumDamage, Is.EqualTo("0*"));
            Assert.That(effective.GetHistoricalAvailability(Unit, 3061, factionId: "mul:34"),
                Is.Not.EqualTo(HistoricalAvailability.ListedInEra));

            data.Entries.Single(row => row.Kind == Kind.Units).Disabled = true;
            effective.AdoptOverrides(baseline.WithOverrides(data));
            Assert.That(effective.VariantIds, Does.Contain(Unit));
            Assert.That(effective.GetEligibility(Unit, false).Block, Does.Contain("Disabled"));
            Assert.That(baseline.VariantIds, Is.Empty);
        }

        [Test]
        public void RejectsUnknownReferencesAndProtectedRules()
        {
            var baseline = LocalUnitDatabase.EmptyForEditor();
            Assert.Throws<InvalidDataException>(() => baseline.WithOverrides(Sample("missing")));
            Assert.Throws<InvalidDataException>(() => baseline.WithOverrides(Sample(Chassis, ",\"implementationBlock\":\"\"")));
            var data = Sample();
            data.VariantModels["missing"] = Asset;
            Assert.Throws<InvalidDataException>(() => baseline.WithOverrides(data));
        }

        [Test]
        public void PersistsOnlyOverridesWithVersionAndStableModelIds()
        {
            string folder = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(folder);
            try
            {
                string path = Path.Combine(folder, "Overrides.json");
                var data = Sample();
                data.ChassisModels[Chassis] = Asset;
                data.ModelYaw[Asset] = 359;
                data.VariantPaint[Unit] = new PaintBinding { Model = Asset, Scheme = "Unit-" + Guid.NewGuid().ToString("N") };
                var store = new DatabaseOverrides(path);
                store.Save(data);
                var loaded = Read(path);
                Assert.That(loaded.ModelYaw[Asset], Is.EqualTo(359));
                Assert.That(loaded.ChassisModels[Chassis], Is.EqualTo(Asset));
                Assert.That(loaded.VariantPaint[Unit].Scheme, Is.EqualTo(data.VariantPaint[Unit].Scheme));
                Assert.That(loaded.Entries.Select(entry => entry.Id), Is.EquivalentTo(new[] { Chassis, Unit }));
                Assert.Throws<IOException>(() => Write(path, loaded, false));
                Assert.Throws<InvalidDataException>(() => { loaded.ModelYaw[Asset] = 360; store.Save(loaded); });
                Assert.That(Read(path).ModelYaw[Asset], Is.EqualTo(359));
            }
            finally { Directory.Delete(folder, true); }
        }

        [Test]
        public void RosterVisualsRoundTripWithoutChangingProfileOrPilot()
        {
            var catalog = LocalUnitDatabase.EmptyForEditor().WithOverrides(Sample());
            var draft = new ArmyDraft(catalog) { Historical = false };
            Assert.That(draft.TryAdd(Unit, out var slot), Is.Null);
            var stats = slot.Definition.Profile;
            slot.ModelAsset = Asset;
            slot.PaintAsset = Asset;
            slot.PaintScheme = "Unit-" + Guid.NewGuid().ToString("N");
            var snapshot = draft.Snapshot().Units.Single();
            Assert.That(snapshot.VisualAsset, Is.EqualTo(Asset));
            Assert.That(snapshot.Profile, Is.SameAs(stats));
            var loaded = ArmyDraft.FromFile(catalog, draft.ToFile(Guid.NewGuid(), "Model test")).Slots.Single();
            Assert.That(loaded.ModelAsset, Is.EqualTo(slot.ModelAsset));
            Assert.That(loaded.PaintScheme, Is.EqualTo(slot.PaintScheme));
            Assert.That(loaded.PaintAsset, Is.EqualTo(slot.PaintAsset));
            Assert.That(loaded.Pilot.Id, Is.EqualTo(slot.Pilot.Id));
        }

        [Test]
        public void DraftSnapshotsKeepBothSidesOfAnEditingStepAndDiscardAnOldRedoBranch()
        {
            var catalog = LocalUnitDatabase.EmptyForEditor().WithOverrides(Sample());
            var draft = new ArmyDraft(catalog) { Historical = false };
            var edits = new EditorHistory<ArmyDraft>((a, b) => a.SameContents(b));
            edits.Reset(draft.ForHistory());
            Assert.That(draft.TryAdd(Unit, out var slot), Is.Null);
            edits.Record(draft.ForHistory());
            Guid pilot = slot.Pilot.Id;
            slot.ModelAsset = Asset;
            edits.Record(draft.ForHistory());
            Assert.That(edits.Step(false, state => { draft = state.ForHistory(); return true; }), Is.True);
            Assert.That(draft.Slots.Single().ModelAsset, Is.Null);
            Assert.That(edits.Step(true, state => { draft = state.ForHistory(); return true; }), Is.True);
            Assert.That(draft.Slots.Single().ModelAsset, Is.EqualTo(Asset));
            Assert.That(draft.Slots.Single().Pilot.Id, Is.EqualTo(pilot));
            Assert.That(edits.Step(false, state => { draft = state.ForHistory(); return true; }), Is.True);
            draft.Slots.Single().ModelAsset = "painting-pilot/other:asset";
            edits.Record(draft.ForHistory());
            Assert.That(edits.CanRedo, Is.False);
        }

        private static Document Sample(string chassis = Chassis, string extra = "")
        {
            string file = Path.Combine(Path.GetTempPath(), "database-test-" + Guid.NewGuid().ToString("N") + ".json");
            try
            {
                File.WriteAllText(file, "{\"Version\":1,\"Entries\":[" +
                    "{\"Kind\":1,\"Id\":\"custom:steel\",\"Properties\":{\"name\":\"Steel\",\"unitClass\":\"BattleMech\"}}," +
                    "{\"Kind\":0,\"Id\":\"custom:steel-a\",\"Properties\":{\"chassisId\":\"" + chassis + "\",\"unitClass\":\"BattleMech\",\"introductionYear\":3061," +
                    "\"metadata\":{\"chassis\":\"Steel\",\"model\":\"ST-A\"},\"movement\":[{\"mode\":\"\",\"inches\":8,\"primary\":true}]," +
                    "\"card\":{\"PV\":25,\"SZ\":2,\"TMM\":1,\"OV\":0,\"Arm\":3,\"Str\":2,\"dmg\":{\"dmgS\":\"2\",\"dmgM\":\"0*\",\"dmgL\":\"0\"}}" + extra + "}}]}");
                return Read(file);
            }
            finally { File.Delete(file); }
        }
    }
}
