using System;
using System.IO;
using System.Linq;
using NUnit.Framework;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace AlphaStrike.Battlefield
{
    public sealed class PilotCustomizationTests
    {
        private static readonly ArmySetupRules Enabled = new(true, true, true, true);

        [Test]
        public void EditedPilotDeploysThroughFrozenSnapshotWithoutChangingCatalog()
        {
            var draft = Draft(out var original);
            var pilot = new BattlePilot(original.Pilot.Id, " Dara Vale ", "Beacon", 3,
                new[] { PilotRules.Tag("Tactical Genius") }, PortraitCatalog.Shared.Normalize(null));
            Assert.That(draft.ApplyPilot(original, pilot, ArmyOfficer.Commander,
                new[] { CommandAbility.SmallUnitActions }, Enabled), Is.Null);
            Assert.That(original.Pv, Is.EqualTo(40));
            Assert.That(original.Definition.Profile.PilotTraining.Cost, Is.EqualTo(3));

            Assert.That(draft.TryDuplicate(original, out var duplicate), Is.Null);
            Assert.That(duplicate.Pilot.Id, Is.Not.EqualTo(original.Pilot.Id));
            Assert.That(duplicate.Pilot.Portrait, Is.EqualTo(original.Pilot.Portrait));
            Assert.That(duplicate.Officer, Is.EqualTo(ArmyOfficer.None));
            Assert.That(draft.TryReplace(duplicate, "other"), Is.Null);
            Assert.That(duplicate.Pilot.DisplayName, Is.EqualTo(pilot.DisplayName));
            draft.Remove(duplicate);
            var frozen = draft.Snapshot();
            var newPilot = new BattlePilot(pilot.Id, "Another name", "", 4);
            Assert.That(draft.ApplyPilot(original, newPilot, ArmyOfficer.None, null, Enabled), Is.Null);

            var roster = new UnitRoster(BattlefieldMap.CreateFixture(MapSize.Small));
            var hex = Hex.FromOffset(0, 0);
            Assert.That(roster.TryPlace(original.Definition, Team.Allied, hex, HexDirection.North, out _, pilot: pilot), Is.False);
            Assert.That(roster.TryPlace(frozen.Units[0], Team.Allied, hex, HexDirection.North, out var state, pilot: frozen.Pilots[0]), Is.True);
            Assert.That(state.Pilot, Is.SameAs(pilot));
            Assert.That(state.PilotName, Is.EqualTo("Dara Vale · Beacon"));
            Assert.That(state.Definition.Profile.Skill, Is.EqualTo(3));
            Assert.That(frozen.Commands, Is.EqualTo(new[] { CommandAbility.SmallUnitActions }));
            Assert.That(frozen.Commander, Is.Zero);
            Assert.That(Draft(out var fresh).TotalPv, Is.EqualTo(33));
            Assert.That(fresh.Definition.Profile.Spa, Is.Empty);
        }

        [Test]
        public void IneligibleTrainingAndCommandChangesAreAtomic()
        {
            var draft = Draft(out var slot);
            var before = slot.Pilot;
            var lucky = new BattlePilot(before.Id, "", "", 4, new[] { PilotRules.Tag("Lucky (3)") });
            Assert.That(draft.ApplyPilot(slot, lucky, ArmyOfficer.None, null, Enabled), Does.Contain("2 points"));
            var jump = new BattlePilot(before.Id, "", "", 4, new[] { PilotRules.Tag("Jumping Jack") });
            Assert.That(draft.ApplyPilot(slot, jump, ArmyOfficer.None, null, Enabled), Does.Contain("jump movement"));
            var genius = new BattlePilot(before.Id, "", "", 3, new[] { PilotRules.Tag("Tactical Genius") });
            Assert.That(draft.ApplyPilot(slot, genius, ArmyOfficer.None, null, Enabled), Does.Contain("commander"));
            Assert.That(draft.ApplyPilot(slot, genius, ArmyOfficer.Commander, null,
                new ArmySetupRules(false, true, true, true)), Does.Contain("disabled"));
            Assert.That(draft.ApplyPilot(slot, before, ArmyOfficer.Commander,
                new[] { CommandAbility.SmallUnitActions, CommandAbility.FastWithdrawal }, Enabled), Does.Contain("up to 1"));
            Assert.That(slot.Pilot, Is.SameAs(before));
            Assert.That(slot.Officer, Is.EqualTo(ArmyOfficer.None));
            Assert.That(draft.Commands, Is.Empty);
        }

        [Test]
        public void LegacySaveMigratesToModularEditorWithoutWritingTheOriginalFile()
        {
            var catalog = PortraitCatalog.Shared;
            if (catalog.Collection == null) Assert.Ignore("Local portrait collection is not imported.");
            var draft = Draft(out var slot, out var units);
            var legacy = new[]
            {
                new PortraitLayerChoice("background", "field", "slate"),
                new PortraitLayerChoice("face", "angular", null),
                new PortraitLayerChoice("skin", "angular", "ebony"),
                new PortraitLayerChoice("eyes", "narrow", "ice"),
                new PortraitLayerChoice("hair", "swept", "ash"),
                new PortraitLayerChoice("clothing", "dress", "olive"),
                new PortraitLayerChoice("custom-part", "unknown", "teal")
            };
            slot.Pilot = new BattlePilot(slot.Pilot.Id, "Legacy", "Pilot", 4, portrait: legacy);
            string folder = Path.Combine(Path.GetTempPath(), "AlphaStrike-PortraitMigration-" + Guid.NewGuid().ToString("N"));
            var canvas = new GameObject("Migration test", typeof(RectTransform));
            try
            {
                var library = new ArmyLibrary(folder);
                var entry = library.Save(draft.ToFile(Guid.NewGuid(), "Pre-modular army"));
                var loaded = ArmyDraft.FromFile(units, library.Read(entry.Id).File);
                var pilot = loaded.Slots[0].Pilot;
                Assert.That(library.Read(entry.Id).Entry.Revision, Is.EqualTo(entry.Revision));
                Assert.That(library.Read(entry.Id).File.Units[0].Pilot.ToPilot().Portrait, Is.EqualTo(legacy));
                Assert.That(pilot.Id, Is.EqualTo(slot.Pilot.Id));
                Assert.That(PortraitCatalog.FindChoice(pilot.Portrait, "Bases").VariantId, Is.EqualTo("head_m_002"));
                Assert.That(PortraitCatalog.FindChoice(pilot.Portrait, "Hair").VariantId, Is.EqualTo("hair_sidepart_001_front"));
                Assert.That(PortraitCatalog.FindChoice(pilot.Portrait, "tint:eyeLeft").ColorId, Is.EqualTo("ice"));
                Assert.That(PortraitCatalog.FindChoice(pilot.Portrait, "tint:eyeRight").ColorId, Is.EqualTo("ice"));
                Assert.That(PortraitCatalog.FindChoice(pilot.Portrait, "tint:skin").ColorId, Is.EqualTo("ebony"));
                Assert.That(PortraitCatalog.FindChoice(pilot.Portrait, "custom-part").VariantId, Is.EqualTo("unknown"));

                var editor = new PilotEditorView(canvas.transform, () => Enabled, _ => { });
                editor.Open(loaded, loaded.Slots[0], 1600, 900, 48);
                var buttons = canvas.GetComponentsInChildren<Button>().Select(button => button.name).ToArray();
                Assert.That(buttons.Count(name => name.StartsWith("Choose portrait color tint:", StringComparison.Ordinal)), Is.EqualTo(10));
                Assert.That(buttons, Does.Contain("Choose portrait Bases").And.Not.Contain("Choose portrait background"));
                Assert.That(canvas.GetComponentsInChildren<PilotPortraitImage>().Single().texture, Is.TypeOf<RenderTexture>());

                var saved = library.Save(loaded.ToFile(entry.Id, entry.Name), entry.Revision);
                var roundTrip = ArmyDraft.FromFile(units, library.Read(saved.Id).File).Slots[0].Pilot;
                Assert.That(roundTrip.Portrait, Is.EqualTo(pilot.Portrait));
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(canvas);
                if (Directory.Exists(folder)) Directory.Delete(folder, true);
            }
        }

        [Test]
        public void EditorCancelDiscardsInputsAndApplySavesIdentityAndPortrait()
        {
            var draft = Draft(out var slot);
            var root = new GameObject("Pilot editor test", typeof(RectTransform));
            try
            {
                var editor = new PilotEditorView(root.transform, () => Enabled, _ => { });
                TMP_InputField Name() => root.GetComponentsInChildren<TMP_InputField>().Single(field => field.name == "Pilot name input");
                void Click(string name) => root.GetComponentsInChildren<Button>().Single(button => button.name == name).onClick.Invoke();
                editor.Open(draft, slot, 1920, 1080, 48);
                var original = slot.Pilot;
                Name().text = "Discarded";
                Click("Cancel pilot editor");
                Assert.That(slot.Pilot, Is.SameAs(original));
                Assert.That(original.Name, Is.Not.Empty);
                Assert.That(original.Callsign, Is.Not.Empty);
                Assert.That(original.Skill, Is.EqualTo(4));
                Assert.That(original.Abilities, Is.Empty);
                editor.Open(draft, slot, 1920, 1080, 48);
                Click("Randomize pilot");
                Assert.That(Name().text, Is.Not.Empty);
                Name().text = "Ari Reyes";
                root.GetComponentsInChildren<TMP_InputField>().Single(field => field.name == "Callsign input").text = "Kite";
                Click("Apply pilot");
                Assert.That(editor.IsOpen, Is.False);
                Assert.That(slot.Pilot.Skill, Is.Not.EqualTo(4));
                Assert.That(slot.Pilot.Id, Is.EqualTo(original.Id));
                Assert.That(draft.Blocks(Enabled), Is.Empty);
                Assert.That(slot.Pilot.DisplayName, Is.EqualTo("Ari Reyes · Kite"));
                Assert.That(slot.Pilot.Portrait.Count, Is.EqualTo(PortraitCatalog.Shared.Layers.Count));
            }
            finally { UnityEngine.Object.DestroyImmediate(root); }
        }

        [Test]
        public void CollectionKeepsLinkedHairAndHiddenChoicesAcrossSaveLoad()
        {
            var catalog = PortraitCatalog.Shared;
            var collection = catalog.Collection;
            if (collection == null) Assert.Ignore("Local portrait collection is not imported.");
            Assert.That(collection.Assets.Count(), Is.EqualTo(110));
            Assert.That(collection.Layers.Where(layer => layer.palette.Length == 0)
                .Sum(layer => layer.variants.Count(variant => variant.id != "none")), Is.EqualTo(108));
            var appearance = catalog.Normalize(new[]
            {
                new PortraitLayerChoice("Bases", "head_m_001", null),
                new PortraitLayerChoice("Mouths", "mouth_001", null),
                new PortraitLayerChoice("FacialHair", "beard_001", null),
                new PortraitLayerChoice("Hair", "hair_ponytail_001_front", null),
                new PortraitLayerChoice("Eyebrows", "eyebrows_001", null)
            });
            Assert.That(appearance.Count(part => part.ColorId != null), Is.EqualTo(10));
            var bare = collection.Composition(appearance);
            Assert.That(bare[0].id, Is.EqualTo("hair_ponytail_001_rear"));
            Assert.That(bare.Select(asset => asset.sortingOrder), Is.Ordered);
            Assert.That(bare.Single(asset => asset.category == "Eyebrows").slots, Is.EqualTo(new[] { "hairPrimary" }));
            Assert.That(bare.Single(asset => asset.category == "FacialHair").slots, Is.EqualTo(new[] { "hairPrimary" }));
            var helmet = Replace(appearance, new PortraitLayerChoice("Headgear", "helmet_sealed_001", null));
            Assert.That(collection.Composition(helmet).Select(asset => asset.category), Is.EqualTo(new[] { "Bases", "Clothing", "Headgear" }));
            var draft = Draft(out var slot);
            slot.Pilot = new BattlePilot(slot.Pilot.Id, "Test", "Pilot", 4, portrait: helmet);
            string directory = Path.Combine(Path.GetTempPath(), "AlphaStrike-Portrait-" + Guid.NewGuid().ToString("N"));
            try
            {
                var library = new ArmyLibrary(directory);
                var entry = library.Save(draft.ToFile(Guid.NewGuid(), "Test appearance"));
                var loaded = library.Read(entry.Id).File.Units.Single().Pilot.ToPilot();
                Assert.That(loaded.Portrait, Is.EqualTo(helmet));
                var restored = Replace(loaded.Portrait, new PortraitLayerChoice("Headgear", "none", null));
                Assert.That(collection.Composition(restored).Select(asset => asset.id), Is.EqualTo(bare.Select(asset => asset.id)));
            }
            finally { Directory.Delete(directory, true); }
            var random = new System.Random(61);
            for (int i = 0; i < 100; i++)
            {
                var choices = catalog.Normalize(null, random);
                Assert.That(catalog.Normalize(choices), Is.EqualTo(choices));
                var selected = choices.Select(part => part.VariantId).ToHashSet();
                foreach (var asset in collection.Assets.Where(asset => selected.Contains(asset.id)))
                    Assert.That((asset.conflictsWithIds ?? Array.Empty<string>()).Any(selected.Contains), Is.False);
            }
        }

        [Test]
        public void WeightedPortraitColorsRetainDiversityAndUsuallyMatchHairAccents()
        {
            var catalog = PortraitCatalog.Shared;
            if (catalog.Collection == null) Assert.Ignore("Local portrait collection is not imported.");
            var random = new System.Random(98);
            var samples = Enumerable.Range(0, 600).Select(_ => catalog.Normalize(null, random)).ToArray();
            string Color(PortraitLayerChoice[] sample, string slot) => PortraitCatalog.FindChoice(sample, "tint:" + slot).ColorId;
            Assert.That(samples.Select(sample => Color(sample, "skin")).Distinct().Count(), Is.EqualTo(7));
            Assert.That(samples.Count(sample => Color(sample, "hairPrimary") == Color(sample, "hairSecondary")), Is.GreaterThan(480));
            Assert.That(samples.Count(sample => Color(sample, "hairPrimary") is "blue" or "violet"), Is.InRange(1, 35));
        }

        [Test]
        public void PortraitBakingCachesAndRecolorsTheScreenLeftIrisIndependently()
        {
            var catalog = PortraitCatalog.Shared;
            if (catalog.Collection == null) Assert.Ignore("Local portrait collection is not imported.");
            var appearance = Replace(catalog.Normalize(null), new PortraitLayerChoice("tint:eyeLeft", "color", "blue"));
            var changed = Replace(appearance, new PortraitLayerChoice("tint:eyeLeft", "color", "amber"));
            var a = PilotPortraitCache.Acquire(appearance);
            var duplicate = PilotPortraitCache.Acquire(appearance.ToArray());
            var b = PilotPortraitCache.Acquire(changed);
            try
            {
                Assert.That(duplicate.Texture, Is.SameAs(a.Texture));
                Assert.That(b.Texture, Is.Not.SameAs(a.Texture));
                var first = Pixels(a.Texture);
                var second = Pixels(b.Texture);
                Assert.That(first[^1].r, Is.EqualTo(56).Within(2));
                Assert.That(first[^1].g, Is.EqualTo(60).Within(2));
                Assert.That(first[^1].b, Is.EqualTo(66).Within(2));
                Assert.That(first.All(pixel => pixel.a == 255), Is.True, "A composited portrait has an opaque background.");
                int left = 0, right = 0;
                for (int i = 0; i < first.Length; i++)
                {
                    if (first[i].Equals(second[i])) continue;
                    if (i % a.Texture.width < a.Texture.width / 2) left++;
                    else right++;
                }
                Assert.That(left, Is.GreaterThan(5));
                Assert.That(right, Is.Zero);
            }
            finally
            {
                PilotPortraitCache.Release(a);
                PilotPortraitCache.Release(duplicate);
                PilotPortraitCache.Release(b);
            }

            static Color32[] Pixels(RenderTexture target)
            {
                var previous = RenderTexture.active;
                var pixels = new Texture2D(target.width, target.height, TextureFormat.RGBA32, false);
                try
                {
                    RenderTexture.active = target;
                    pixels.ReadPixels(new Rect(0, 0, target.width, target.height), 0, 0);
                    return pixels.GetPixels32();
                }
                finally
                {
                    RenderTexture.active = previous;
                    UnityEngine.Object.DestroyImmediate(pixels);
                }
            }
        }

        private static PortraitLayerChoice[] Replace(System.Collections.Generic.IReadOnlyList<PortraitLayerChoice> current,
            PortraitLayerChoice change) => PortraitCatalog.Shared.Normalize(current.Where(part => part.LayerId != change.LayerId)
                .Append(change).ToArray());

        private static ArmyDraft Draft(out ArmySlot slot) => Draft(out slot, out _);

        private static ArmyDraft Draft(out ArmySlot slot, out LocalUnitDatabase catalog)
        {
            const string variant = "{\"id\":\"unit\",\"chassisId\":\"chassis\",\"unitClass\":\"BattleMech\"," +
                "\"introductionYear\":3060,\"metadata\":{\"chassis\":\"Test\"}," +
                "\"card\":{\"TP\":\"BM\",\"PV\":33,\"SZ\":2,\"TMM\":2,\"OV\":1,\"Arm\":5,\"Str\":3," +
                "\"dmg\":{\"dmgS\":\"3\",\"dmgM\":\"0*\",\"dmgL\":\"0\"}}," +
                "\"movement\":[{\"mode\":\"\",\"inches\":10,\"primary\":true}],\"simulationAbilities\":[]}";
            string file = Path.Combine(Path.GetTempPath(), "AlphaStrike-PilotTest-" + Guid.NewGuid() + ".json");
            try
            {
                File.WriteAllText(file, "{\"schemaVersion\":" + LocalUnitDatabase.SchemaVersion +
                    ",\"modelReferences\":[{\"id\":\"model\",\"assetKey\":\"test-model\"}]," +
                    "\"chassis\":[{\"id\":\"chassis\",\"name\":\"Test\",\"unitClass\":\"BattleMech\",\"modelReferenceId\":\"model\"}]," +
                    "\"variants\":[" + variant + "," + variant.Replace("\"id\":\"unit\"", "\"id\":\"other\"") + "]}");
                catalog = LocalUnitDatabase.Load(file);
                var draft = new ArmyDraft(catalog) { Historical = false };
                Assert.That(draft.TryAdd("unit", out slot), Is.Null);
                return draft;
            }
            finally { File.Delete(file); }
        }
    }
}
