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
        public void PortraitsRespectDependenciesAndBindColoredSprites()
        {
            var catalog = PortraitCatalog.Shared;
            Assert.That(catalog.Layers.Count, Is.EqualTo(8));
            var prior = new[]
            {
                new PortraitLayerChoice("skin", "angular", "ebony"),
                new PortraitLayerChoice("hair", "swept", "ash"),
                new PortraitLayerChoice("facial-hair", "beard", "ash"),
                new PortraitLayerChoice("accessories", "headset", "blue"),
            };
            var resolved = catalog.Normalize(prior);
            Assert.That(resolved.Single(p => p.LayerId == "skin").VariantId, Is.EqualTo("oval"));
            Assert.That(resolved.Single(p => p.LayerId == "skin").ColorId, Is.EqualTo("ebony"));
            Assert.That(resolved.Single(p => p.LayerId == "facial-hair").VariantId, Is.EqualTo("none"));
            Assert.That(resolved.Single(p => p.LayerId == "accessories").VariantId, Is.EqualTo("none"));
            var random = new System.Random(16);
            for (int i = 0; i < 100; i++)
            {
                var rolled = catalog.Normalize(null, random);
                Assert.That(catalog.Normalize(rolled), Is.EqualTo(rolled));
                Assert.That(rolled.Count(part => catalog.Sprite(catalog.Find(part)) != null), Is.GreaterThanOrEqualTo(5));
            }
            Assert.That(PilotRandomizer.Name(new System.Random(13)),
                Is.EqualTo(PilotRandomizer.Name(new System.Random(13))));

            var background = catalog.Find(resolved[0]);
            var stale = catalog.Sprite(background);
            UnityEngine.Object.DestroyImmediate(stale);
            Assert.That(catalog.Sprite(background) != null, Is.True);

            var root = new GameObject("Portrait test", typeof(RectTransform));
            try
            {
                var view = new PilotPortraitView(root.transform);
                view.Bind(resolved);
                var images = view.Root.GetComponentsInChildren<Image>().Where(image => image.sprite != null && image.enabled).ToArray();
                Assert.That(images.Length, Is.EqualTo(6));
                Assert.That(images[3].color, Is.EqualTo(catalog.Tint("ebony")));
                Assert.That(images.All(image => !image.raycastTarget && image.preserveAspect), Is.True);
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
                root.GetComponentsInChildren<TMP_InputField>().Single(field => field.name == "Callsign input").text = "Kite";
                Click("Apply pilot");
                Assert.That(editor.IsOpen, Is.False);
                Assert.That(slot.Pilot.Skill, Is.Not.EqualTo(4));
                Assert.That(slot.Pilot.Id, Is.EqualTo(original.Id));
                Assert.That(draft.Blocks(Enabled), Is.Empty);
                Assert.That(slot.Pilot.DisplayName, Is.EqualTo("Ari Reyes · Kite"));
                Assert.That(slot.Pilot.Portrait.Count, Is.EqualTo(8));
            }
            finally { UnityEngine.Object.DestroyImmediate(root); }
        }

        private static ArmyDraft Draft(out ArmySlot slot)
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
                var draft = new ArmyDraft(LocalUnitDatabase.Load(file)) { Historical = false };
                Assert.That(draft.TryAdd("unit", out slot), Is.Null);
                return draft;
            }
            finally { File.Delete(file); }
        }
    }
}
