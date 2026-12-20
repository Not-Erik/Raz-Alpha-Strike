using System;
using System.Collections.Generic;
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
                var buttons = canvas.GetComponentsInChildren<Button>(true).Select(button => button.name).ToArray();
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
        public void PilotDraftUndoAndRedoPreserveIdentityAndRestoreTrainingEdits()
        {
            var draft = Draft(out var slot);
            var root = new GameObject("Pilot history", typeof(RectTransform), typeof(Canvas));
            try
            {
                var editor = new PilotEditorView(root.transform, () => Enabled, _ => { });
                int before = slot.Pilot.Skill;
                editor.Open(draft, slot, 1280, 720, 32);
                var change = root.GetComponentsInChildren<Button>(true).Single(button =>
                    button.name == (before < 7 ? "Increase pilot skill rating" : "Decrease pilot skill rating"));
                change.onClick.Invoke();
                var value = root.GetComponentsInChildren<HudText>(true).Single(field => field.name == "Pilot skill");
                string edited = value.text;
                Assert.That(edited, Is.Not.EqualTo(before.ToString()));
                editor.StepHistory(false);
                Assert.That(value.text, Is.EqualTo(before.ToString()));
                editor.StepHistory(true);
                Assert.That(value.text, Is.EqualTo(edited));
                Assert.That(slot.Pilot.Skill, Is.EqualTo(before));
            }
            finally { UnityEngine.Object.DestroyImmediate(root); }
        }

        [Test]
        public void EditorTabsShareTheArmyCardCropAndKeepIrisChannelsIndependent()
        {
            var catalog = PortraitCatalog.Shared;
            if (catalog.Collection == null) Assert.Ignore("Local portrait collection is not imported.");
            var draft = Draft(out var slot);
            slot.Pilot = new BattlePilot(slot.Pilot.Id, slot.Pilot.Name, slot.Pilot.Callsign, 4, portrait: catalog.Normalize(null));
            var root = new GameObject("Pilot editor tabs test", typeof(RectTransform), typeof(Canvas));
            try
            {
                var editor = new PilotEditorView(root.transform, () => Enabled, _ => { });
                var armyPortrait = new PilotPortraitView(root.transform);
                armyPortrait.Bind(slot.Pilot.Portrait);
                editor.Open(draft, slot, 1920, 1080, 48);
                var modal = (RectTransform)root.transform.Find("Pilot editor overlay/Pilot editor");
                var left = modal.Find("Live pilot summary");
                var preview = left.GetComponentInChildren<PilotPortraitImage>();
                var card = armyPortrait.Root.GetComponentInChildren<PilotPortraitImage>();
                var normalized = catalog.Normalize(slot.Pilot.Portrait);
                var expected = catalog.Collection.HeadshotFrame(catalog.Collection.Composition(normalized));
                Assert.That(preview.uvRect, Is.EqualTo(expected).And.EqualTo(card.uvRect));
                Assert.That(preview.texture, Is.SameAs(card.texture));
                foreach (var label in left.GetComponentsInChildren<HudText>().Where(text => text.name.StartsWith("Live ")))
                {
                    label.ForceMeshUpdate();
                    Assert.That(label.textInfo.characterInfo.Take(label.textInfo.characterCount).Any(glyph => glyph.isVisible),
                        Is.True, label.name);
                }
                var size = modal.sizeDelta;
                void Click(string name) => modal.GetComponentsInChildren<Button>().Single(button => button.name == name).onClick.Invoke();
                foreach (var (tab, control) in new[]
                {
                    ("Pilot", "Shuffle pilot name"), ("Face", "Choose portrait Noses"), ("Hair", "Choose portrait Hair"),
                    ("Gear", "Choose portrait Headgear"), ("Colors", "Choose portrait color tint:eyeRight")
                })
                {
                    Click(tab + " tab");
                    Assert.That(modal.sizeDelta, Is.EqualTo(size));
                    Assert.That(preview.isActiveAndEnabled, Is.True);
                    Assert.That(modal.GetComponentsInChildren<Button>().Any(button => button.name == control), Is.True);
                    Assert.That(modal.GetComponentsInChildren<ScrollRect>().Length, Is.EqualTo(1));
                }

                string Iris(IReadOnlyList<PortraitLayerChoice> parts, string side) =>
                    PortraitCatalog.FindChoice(parts, "tint:eye" + side).ColorId;
                Click("Next tint:eyeLeft");
                Assert.That(preview.texture, Is.Not.SameAs(card.texture));
                Click("Previous tint:eyeLeft");
                Assert.That(preview.texture, Is.SameAs(card.texture));
                Click("Next tint:eyeLeft");
                Click("Choose portrait color tint:eyeRight");
                Assert.That(root.GetComponentsInChildren<HudText>().Any(text => text.text == "Right iris"), Is.True);
                editor.Back();
                Assert.That(editor.IsOpen, Is.True);
                Click("Pilot tab");
                modal.GetComponentsInChildren<TMP_InputField>().Single(field => field.name == "Pilot name input").text = "Live name";
                Assert.That(left.GetComponentsInChildren<HudText>().Single(text => text.name == "Live pilot name").text, Is.EqualTo("Live name"));
                Click("Apply pilot");
                Assert.That(slot.Pilot.Name, Is.EqualTo("Live name"));
                Assert.That(Iris(slot.Pilot.Portrait, "Left"), Is.Not.EqualTo(Iris(normalized, "Left")));
                Assert.That(Iris(slot.Pilot.Portrait, "Right"), Is.EqualTo(Iris(normalized, "Right")));
            }
            finally { UnityEngine.Object.DestroyImmediate(root); }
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
                var origin = root.GetComponentsInChildren<TMP_InputField>().Single(field => field.name == "Pilot origin input");
                origin.text = "Independent homeworld";
                Click("Apply pilot");
                Assert.That(editor.IsOpen, Is.True, "New birthplaces must reference a faction ID.");
                origin.text = "Magistracy of Canopus";
                root.GetComponentsInChildren<TMP_InputField>().Single(field => field.name == "Callsign input").text = "Kite";
                Click("Apply pilot");
                Assert.That(editor.IsOpen, Is.False);
                Assert.That(slot.Pilot.Skill, Is.Not.EqualTo(4));
                Assert.That(slot.Pilot.Id, Is.EqualTo(original.Id));
                Assert.That(draft.Blocks(Enabled), Is.Empty);
                Assert.That(slot.Pilot.DisplayName, Is.EqualTo("Ari Reyes · Kite"));
                Assert.That(slot.Pilot.FactionBorn, Is.EqualTo("mul:33"));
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
            bool updated = collection.Assets.Any(asset => asset.category == PortraitCollection.AnimalEars);
            Assert.That(collection.Assets.Count(), Is.EqualTo(updated ? 163 : 110));
            Assert.That(collection.Layers.Where(layer => layer.palette.Length == 0)
                .Sum(layer => layer.variants.Count(variant => variant.id != "none")), Is.EqualTo(updated ? 151 : 108));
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
        public void CanopusBirthGatesCatEarsAndLegacyJawRemainsRenderable()
        {
            var catalog = PortraitCatalog.Shared;
            var collection = catalog.Collection;
            if (collection?.Assets.Any(asset => asset.category == PortraitCollection.AnimalEars) != true)
                Assert.Ignore("Local portrait update is not installed.");
            const string canopus = "mul:33";
            var portrait = Replace(catalog.Normalize(null), new PortraitLayerChoice(PortraitCollection.AnimalEars, "cat_ears_001", null));
            Assert.That(catalog.Choices(PortraitCollection.AnimalEars, portrait, canopus).Select(item => item.id),
                Is.EqualTo(new[] { "none", "cat_ears_001", "cat_ears_002" }));
            Assert.That(catalog.Choices(PortraitCollection.AnimalEars, portrait, "mul:34").Select(item => item.id), Is.EqualTo(new[] { "none" }));
            Assert.That(collection.Composition(portrait, canopus).Single(asset => asset.category == PortraitCollection.AnimalEars).slots,
                Is.EqualTo(new[] { "hairPrimary" }));
            Assert.That(collection.Composition(portrait).Any(asset => asset.category == PortraitCollection.AnimalEars), Is.False);
            foreach (var gear in collection.Assets.Where(asset => asset.category == "Headgear"))
            {
                Assert.That(gear.hiddenCategories, Does.Contain(PortraitCollection.AnimalEars));
                var covered = Replace(portrait, new PortraitLayerChoice("Headgear", gear.id, null));
                Assert.That(PortraitCatalog.FindChoice(covered, PortraitCollection.AnimalEars).VariantId, Is.EqualTo("cat_ears_001"));
                Assert.That(collection.Composition(covered, canopus).Any(asset => asset.category == PortraitCollection.AnimalEars), Is.False);
            }

            var legacy = Replace(catalog.Normalize(null), new PortraitLayerChoice("Cybernetics", "cyber_jaw_001", null));
            Assert.That(collection.Composition(legacy).Select(asset => asset.id), Does.Contain("cyber_jaw_001"));
            Assert.That(catalog.Choices("Cybernetics", legacy).Select(variant => variant.id), Does.Not.Contain("cyber_jaw_001"));
            var legacySave = ArmyFilePilot.From(new BattlePilot(Guid.NewGuid(), "Legacy", "", 4, portrait: legacy));
            legacySave.Validate();
            Assert.That(catalog.Normalize(legacySave.ToPilot().Portrait), Is.EqualTo(legacy));
            Assert.That(collection.Assets.Where(asset => asset.category == "Eyes").All(asset =>
                asset.slots.SequenceEqual(new[] { "eyeLeft", "eyeRight", "skin" })), Is.True);
            var parts = collection.Assets.ToDictionary(asset => asset.id);
            foreach (var front in parts.Values.Where(asset => asset.category == "Hair" && asset.layerRole != "rear"))
            {
                foreach (string pair in front.pairedPartIds ?? Array.Empty<string>())
                    Assert.That(parts[pair].layerRole, Is.EqualTo("rear"), front.id);
            }
            foreach (var beard in parts.Values.Where(asset => asset.category == "FacialHair"))
            foreach (string head in beard.compatibleHeadFamilies)
            foreach (string mouth in parts.Values.Where(asset => asset.category == "Mouths").Select(asset => asset.id))
            {
                var baseParts = new[] { new PortraitLayerChoice("Bases", "head_" + head, null),
                    new PortraitLayerChoice("Mouths", mouth, null) };
                Assert.That(catalog.Choices("FacialHair", baseParts).Any(choice => choice.id == beard.id),
                    Is.EqualTo(beard.compatibleMouthIds.Contains(mouth)), $"{head} {mouth} {beard.id}");
            }

            var random = new System.Random(31);
            var variants = new System.Collections.Generic.HashSet<string>();
            for (int i = 0; i < 60; i++)
            {
                string Ears(string origin, bool optIn) => PortraitCatalog.FindChoice(
                    PilotRandomizer.Portrait(random, factionBorn: origin, rollAnimalEars: optIn), PortraitCollection.AnimalEars).VariantId;
                Assert.That(Ears(canopus, false), Is.EqualTo("none"));
                Assert.That(Ears(null, true), Is.EqualTo("none"));
                Assert.That(Ears("mul:34", true), Is.EqualTo("none"));
                variants.Add(Ears(canopus, true));
            }
            Assert.That(variants, Is.EquivalentTo(new[] { "none", "cat_ears_001", "cat_ears_002" }));
        }

        [Test]
        public void BirthplaceChangesInvalidateThePortraitAcrossRosterEditorAndTacticalCard()
        {
            var catalog = PortraitCatalog.Shared;
            if (catalog.Collection?.Assets.Any(asset => asset.category == PortraitCollection.AnimalEars) != true)
                Assert.Ignore("Local portrait update is not installed.");
            var draft = Draft(out var slot, out var database);
            const string canopus = "mul:33";
            Assert.That(database.NativeFactionName(33), Is.EqualTo("Magistracy of Canopus"));
            var portrait = Replace(catalog.Normalize(null), new PortraitLayerChoice(PortraitCollection.AnimalEars, "cat_ears_002", null));
            var pilot = new BattlePilot(slot.Pilot.Id, "Canopus", "", 4, portrait: portrait, originFaction: canopus);
            slot.Pilot = pilot;
            var saved = ArmyFilePilot.From(pilot);
            saved.Validate();
            Assert.That(saved.ToPilot().FactionBorn, Is.EqualTo(canopus));
            saved.OriginFaction = null;
            Assert.Throws<InvalidDataException>(saved.Validate);
            saved.OriginFaction = canopus;
            saved.Portrait.Single(part => part.LayerId == PortraitCollection.AnimalEars).LayerId = "LegacyExtra";
            Assert.Throws<InvalidDataException>(saved.Validate);
            var invalid = new BattlePilot(pilot.Id, pilot.Name, pilot.Callsign, pilot.Skill, portrait: portrait);
            Assert.That(draft.ValidatePilot(slot, invalid, ArmyOfficer.None, null, Enabled, out _),
                Does.Contain("Magistracy of Canopus"));

            var root = new GameObject("Faction born portrait test", typeof(RectTransform), typeof(Canvas));
            try
            {
                var army = new PilotPortraitView(root.transform);
                army.Bind(portrait, pilot.Name);
                var portraitImage = army.Root.GetComponentInChildren<PilotPortraitImage>();
                var unknown = portraitImage.texture;
                army.Bind(portrait, pilot.Name, canopus);
                var eligible = portraitImage.texture;
                Assert.That(eligible, Is.Not.SameAs(unknown));
                var armyCard = new ArmyUnitCard(root.transform, _ => { }, _ => { }, _ => { }, _ => { }, _ => { });
                armyCard.Bind(slot, selected: true, expanded: true, trained: true, group: null, blocked: null,
                    catalog: database, width: 470);
                Assert.That(armyCard.Root.GetComponentInChildren<PilotPortraitImage>().texture, Is.SameAs(eligible));
                var editor = new PilotEditorView(root.transform, () => Enabled, _ => { });
                editor.Open(draft, slot, 1920, 1080, 48);
                Assert.That(root.transform.Find("Pilot editor overlay/Pilot editor/Live pilot summary")
                    .GetComponentInChildren<PilotPortraitImage>().texture, Is.SameAs(eligible));
                var card = new TacticalUnitCard(root.transform, () => { }, _ => { }, _ => { });
                var roster = new UnitRoster(BattlefieldMap.Create(MapSize.Small, _ => new Tile("clear", 0)));
                Assert.That(roster.TryPlace(slot.Definition, Team.Allied, Hex.FromOffset(3, 4), HexDirection.North,
                    out var piece, pilot: pilot), Is.True);
                card.Bind(piece);
                Assert.That(card.Root.GetComponentInChildren<PilotPortraitImage>().texture, Is.SameAs(eligible));

                var changedHair = Replace(portrait, new PortraitLayerChoice("tint:hairPrimary", "color", "gold"));
                army.Bind(changedHair, pilot.Name, canopus);
                var recolored = portraitImage.texture;
                Assert.That(recolored, Is.Not.SameAs(eligible));
                var bare = Pixels((RenderTexture)unknown);
                var original = Pixels((RenderTexture)eligible);
                var tinted = Pixels((RenderTexture)recolored);
                var earPixels = Enumerable.Range(0, original.Length).Where(i => !original[i].Equals(bare[i])).ToArray();
                Assert.That(earPixels.Any(i => !original[i].Equals(tinted[i])), Is.True, "Hair tint changes outer fur.");
                Assert.That(earPixels.Any(i => original[i].Equals(tinted[i])), Is.True, "The untinted part of the ear retains its color.");
                army.Bind(portrait, pilot.Name, "mul:34");
                Assert.That(portraitImage.texture, Is.SameAs(unknown));
            }
            finally { UnityEngine.Object.DestroyImmediate(root); }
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
                Assert.That(first[^1].r, Is.EqualTo(0x20).Within(2));
                Assert.That(first[^1].g, Is.EqualTo(0x20).Within(2));
                Assert.That(first[^1].b, Is.EqualTo(0x24).Within(2));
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

        }

        private static Color32[] Pixels(RenderTexture target)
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

        [Test]
        public void NameCatalogMeetsUniqueCoverageAndUsesLocalNameOrder()
        {
            var catalog = PilotNameCatalog.Shared;
            int Count(Func<PilotNameCatalog.Culture, IEnumerable<string>> values) =>
                catalog.Cultures.SelectMany(values).Distinct(StringComparer.OrdinalIgnoreCase).Count();
            Assert.That(catalog.Cultures.Count, Is.GreaterThanOrEqualTo(25));
            Assert.That(Count(c => c.masculine), Is.GreaterThanOrEqualTo(2000));
            Assert.That(Count(c => c.feminine), Is.GreaterThanOrEqualTo(2000));
            Assert.That(Count(c => c.neutral), Is.GreaterThanOrEqualTo(500));
            Assert.That(Count(c => c.surnames.Concat(c.masculineSurnames).Concat(c.feminineSurnames)), Is.GreaterThanOrEqualTo(4000));
            Assert.That(catalog.Callsigns.Distinct().Count(), Is.GreaterThanOrEqualTo(1000));

            var japanese = catalog.Cultures.Single(c => c.id == "japanese");
            var spanish = catalog.Cultures.Single(c => c.id == "spanish");
            Assert.That(catalog.Name(new FirstDraw(), japanese, "Draconis Combine", 3061),
                Is.EqualTo($"{japanese.surnames[0]} {japanese.masculine[0]}"));
            Assert.That(catalog.Name(new FirstDraw(), spanish, "Mercenary", 3061),
                Is.EqualTo($"{spanish.masculine[0]} {spanish.surnames[0]} {spanish.surnames[1]}"));

            var random = new System.Random(118);
            var unique = Enumerable.Range(0, 2000).Select(_ =>
                catalog.Name(random, catalog.Background(random), "Mercenary", 3061)).ToHashSet();
            Assert.That(unique.Count, Is.GreaterThan(1900));
        }

        [TestCase("Other",60,30,10)]
        [TestCase("Mercenary",60,10,30)]
        [TestCase("Draconis Combine",45,45,10)]
        [TestCase("Capellan Confederation",45,45,10)]
        [TestCase("Federated Suns",60,30,10)]
        [TestCase("Lyran Commonwealth",55,35,10)]
        [TestCase("Free Worlds League",60,25,15)]
        [TestCase("Magistracy of Canopus",60,20,20)]
        [TestCase("Clan Jade Falcon",30,60,10)]
        public void NamingPoolFrequenciesTrackConfiguredWeights(string faction, int background, int aligned, int unrestricted)
        {
            var catalog = PilotNameCatalog.Shared;
            var profile = catalog.FactionProfile(faction);
            var prior = catalog.Cultures.Single(c => c.id == "japanese");
            var random = new System.Random(392);
            const int trials = 10000;
            var counts = new int[3];
            for (int i = 0; i < trials; i++)
            {
                var sample = catalog.NamingCulture(random, prior, profile);
                counts[(int)sample.Pool]++;
                if (sample.Pool == PilotNameCatalog.Pool.Background && sample.Culture != prior)
                    Assert.Fail("Background draws must retain the pilot's actual culture.");
                if (sample.Pool == PilotNameCatalog.Pool.Faction && !profile.cultures.Contains(sample.Culture.id))
                    Assert.Fail("Faction draws must use its configured cultural pools.");
            }
            int[] expected = {background, aligned, unrestricted};
            for (int i = 0; i < expected.Length; i++)
                Assert.That(100d * counts[i] / trials, Is.EqualTo(expected[i]).Within(1.5));
        }

        [Test]
        public void ProminentSurnamesAreRareAndBloodrightsRequireExplicitEligibility()
        {
            var catalog = PilotNameCatalog.Shared;
            Assert.That(catalog.Reserved("HanSe", "Davion"), Is.True);
            Assert.That(catalog.Reserved("Sun-Tzu", "Liao"), Is.True);
            Assert.That(catalog.Reserved("Victor Ian", "Steiner Davion"), Is.True);
            foreach (var record in catalog.CanonSurnames.Where(record => !record.bloodname))
                Assert.That(record.weight, Is.LessThan(catalog.OrdinarySurnameWeight / 10));

            var rng = new System.Random(37);
            int rare = 0;
            var merc = catalog.Cultures.Single(c => c.id == "anglophone");
            for (int i = 0; i < 40000; i++)
            {
                string name = catalog.Name(rng, merc, "Mercenary", 3061);
                if (name.EndsWith(" Kell", StringComparison.Ordinal)) rare++;
                Assert.That(name, Is.Not.EqualTo("Morgan Kell"));
            }
            Assert.That(rare, Is.InRange(1, 100));

            var uncrowned = catalog.Name(new FirstDraw(), merc, "Clan Jade Falcon", 3061);
            Assert.That(uncrowned, Is.EqualTo(merc.masculine[0]));
            var earned = new PilotNameCatalog.Bloodright("pryde", "mech", true, true);
            Assert.That(catalog.Name(new FirstDraw(), merc, "Clan Jade Falcon", 3061, earned), Does.EndWith(" Pryde"));
            Assert.That(catalog.AwardedBloodname("Clan Wolf", 3061, earned), Is.Null);
            Assert.That(catalog.AwardedBloodname("Clan Jade Falcon", 3000, earned), Is.Null);
            foreach (var entry in new[] {
                new PilotNameCatalog.Bloodright("pryde", "mech", true, false),
                new PilotNameCatalog.Bloodright("pryde", "mech", false, true),
                new PilotNameCatalog.Bloodright("pryde", "elemental", true, true)})
                Assert.That(catalog.AwardedBloodname("Clan Jade Falcon", 3061, entry), Is.Null);
        }

        [Test]
        public void PilotOriginAndBackgroundSurviveEditingTransferAndSave()
        {
            var source = Draft(out _, out var catalog);
            source.FactionId = "mul:33";
            Assert.That(source.TryAdd("other", out var slot), Is.Null);
            var original = slot.Pilot;
            Assert.That(original.FactionBorn, Is.EqualTo("mul:33"));
            Assert.That(original.CultureId, Is.Not.Empty);
            var destination = new ArmyDraft(catalog) { Historical = false, FactionId = "mul:34" };
            Assert.That(source.TransferTo(destination, slot, 0), Is.Null);
            Assert.That(destination.TrySetSkill(slot, 3), Is.Null);
            Assert.That(slot.Pilot.OriginFaction, Is.EqualTo(original.OriginFaction));
            Assert.That(destination.TryDuplicate(slot, out var copy), Is.Null);
            Assert.That(copy.Pilot.Id, Is.Not.EqualTo(original.Id));
            Assert.That(copy.Pilot.CultureId, Is.EqualTo(original.CultureId));

            var root = Path.Combine(Path.GetTempPath(), "AlphaStrike-Origin-" + Guid.NewGuid());
            try
            {
                var library = new ArmyLibrary(root);
                var entry = library.Save(destination.ToFile(Guid.NewGuid(), "Origins"));
                var saved = library.Read(entry.Id).File;
                Assert.That(saved.Units[0].Pilot.OriginFaction, Is.EqualTo("mul:33"));
                Assert.That(saved.Units[0].Pilot.CultureId, Is.EqualTo(original.CultureId));
                saved.Units[0].Pilot.OriginFaction = null;
                saved.Units[0].Pilot.CultureId = null;
                var legacy = ArmyDraft.FromFile(catalog, saved).Slots[0].Pilot;
                Assert.That(legacy.Name, Is.EqualTo(original.Name));
                Assert.That(legacy.OriginFaction, Is.Empty);
                Assert.That(legacy.CultureId, Is.Empty);
            }
            finally { Directory.Delete(root, true); }
        }

        [Test]
        public void FictionalBackgroundsShareTheEntireSkinPalette()
        {
            var catalog = PilotNameCatalog.Shared;
            var random = new System.Random(721);
            foreach (var culture in catalog.Cultures)
            {
                var tones = Enumerable.Range(0, 600)
                    .Select(_ => catalog.PortraitColor("tint:skin", null, null, culture, random)).ToHashSet();
                Assert.That(tones, Is.EquivalentTo(PortraitCollection.SkinPalette), culture.id);
            }
        }

        private sealed class FirstDraw : System.Random
        {
            public override int Next(int maxValue) => 0;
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
                    "\"variants\":[" + variant + "," + variant.Replace("\"id\":\"unit\"", "\"id\":\"other\"") + "]," +
                    "\"nativeAvailability\":{\"factions\":[{\"id\":33,\"name\":\"Magistracy of Canopus\"},{\"id\":34,\"name\":\"Mercenary\"}]}}");
                catalog = LocalUnitDatabase.Load(file);
                var draft = new ArmyDraft(catalog) { Historical = false };
                Assert.That(draft.TryAdd("unit", out slot), Is.Null);
                return draft;
            }
            finally { File.Delete(file); }
        }
    }
}
