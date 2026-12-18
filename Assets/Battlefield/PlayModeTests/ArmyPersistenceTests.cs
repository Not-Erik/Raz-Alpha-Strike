using System;
using System.IO;
using System.Linq;
using NUnit.Framework;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace AlphaStrike.Battlefield
{
    public sealed class ArmyPersistenceTests
    {
        private static readonly ArmySetupRules Rules = new(true, true, true, true);
        private string root;
        private ArmyLibrary library;

        [SetUp]
        public void SetUp()
        {
            root = Path.Combine(Path.GetTempPath(), "AlphaStrike-ArmyTest-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(root);
            library = new ArmyLibrary(Path.Combine(root, "Armies"));
        }

        [TearDown]
        public void TearDown() => Directory.Delete(root, recursive: true);

        [Test]
        public void RoundTripRepricesAndKeepsAllConfigurationInTheBattleSnapshot()
        {
            var draft = Draft(Catalog(35), out var slot);
            draft.Year = 3059;
            draft.FactionId = "mul:5";
            draft.Budget = 40;
            draft.AllowSandboxPvOverage = true;
            draft.Organization = ArmyOrganization.Lance;
            draft.SupportBudget = 5;
            Assert.That(draft.ChangeSupport(BattlefieldSupport.LightMines, true, Rules), Is.True);
            var pilot = new BattlePilot(slot.Pilot.Id, "Dara Vale", "Beacon", 3,
                new[] { PilotRules.Tag("Lucky (3)") }, new[] { new PortraitLayerChoice("hair", "swept", "ash") });
            Assert.That(draft.ApplyPilot(slot, pilot, ArmyOfficer.Commander, new[] { CommandAbility.SmallUnitActions }, Rules), Is.Null);
            Assert.That(draft.SetLoadout(slot, SpecialMunitions.Precision, ArtilleryAmmo.Cluster, Rules), Is.Null);
            var id = Guid.NewGuid();
            var saved = library.Save(draft.ToFile(id, "Étoile"));
            var raw = File.ReadAllText(Path.Combine(library.DirectoryPath, $"{id:N}.json"));
            Assert.That(raw, Does.Contain("\"version\": 1").And.Contain("\"weaponAmmo\": \"Precision\"").And.Not.Contain("combatPv"));

            var loaded = ArmyDraft.FromFile(Catalog(40), library.Read(saved.Id).File);
            var unit = loaded.Slots.Single();
            Assert.That(loaded.TotalPv, Is.EqualTo(48));
            Assert.That(loaded.Blocks(Rules), Is.Empty);
            Assert.That(loaded.Budget, Is.EqualTo(40));
            Assert.That(loaded.Year, Is.EqualTo(3059));
            Assert.That(loaded.FactionId, Is.EqualTo("mul:5"));
            Assert.That(loaded.Organization, Is.EqualTo(ArmyOrganization.Lance));
            Assert.That(loaded.PvLimitWaived, Is.True);
            Assert.That(unit.Id, Is.EqualTo(slot.Id));
            Assert.That(unit.Pilot.Id, Is.EqualTo(pilot.Id));
            Assert.That(unit.Pilot.DisplayName, Is.EqualTo("Dara Vale · Beacon"));
            Assert.That(unit.Pilot.Portrait, Is.EqualTo(pilot.Portrait));
            Assert.That(unit.Training.Single().Code, Is.EqualTo("Lucky (3)"));
            var force = loaded.Snapshot();
            Assert.That(force.Units[0].Munitions, Is.EqualTo(SpecialMunitions.Precision));
            Assert.That(force.Units[0].ArtilleryAmmunition, Is.EqualTo(ArtilleryAmmo.Cluster));
            Assert.That(force.Pilots[0].Id, Is.EqualTo(pilot.Id));
            Assert.That(force.Commander, Is.Zero);
            Assert.That(force.Commands.Single(), Is.EqualTo(CommandAbility.SmallUnitActions));
            Assert.That(force.SupportBudget, Is.EqualTo(5));
            Assert.That(force.Support[(int)BattlefieldSupport.LightMines], Is.EqualTo(1));
            Assert.That(loaded.Blocks(new ArmySetupRules(true, true, true, true, false)), Has.Some.Contains("ammunition is disabled"));
        }

        [Test]
        public void UnavailableEntriesKeepIdentityDataAndBlockDeploymentUntilRepaired()
        {
            var draft = Draft(Catalog(35), out _);
            Assert.That(draft.TryAdd("two", out _), Is.Null);
            var file = draft.ToFile(Guid.NewGuid(), "Repair");
            var missing = file.Units[0];
            missing.VariantId = "older-variant";
            missing.Pilot.Spa = new[] { "Unrecognized old training" };
            missing.Pilot.Portrait = new[] { new ArmyPortraitPart { LayerId = "legacy", VariantId = "unsupported", ColorId = "teal" } };
            var locked = file.Units[1];
            locked.WeaponAmmo = SpecialMunitions.Inferno;
            var entry = library.Save(file);
            var loaded = ArmyDraft.FromFile(Catalog(35, lockSecond: true), library.Read(entry.Id).File);
            Assert.That(loaded.Slots.Count, Is.EqualTo(2));
            Assert.That(loaded.HasUnpricedUnits, Is.True);
            Assert.That(loaded.Slots.Select(loaded.EntryBlock), Has.All.Not.Null);
            Assert.Throws<InvalidOperationException>(() => loaded.Snapshot());
            var carried = loaded.ToFile(file.ArmyId, file.Name);
            Assert.That(carried.Units[0].Pilot.Spa.Single(), Is.EqualTo("Unrecognized old training"));
            Assert.That(carried.Units[0].Pilot.Portrait.Single().VariantId, Is.EqualTo("unsupported"));
            Assert.That(carried.Units[1].WeaponAmmo, Is.EqualTo(SpecialMunitions.Inferno));

            var missingSlot = loaded.Slots[0];
            var fixedPilot = new BattlePilot(missingSlot.Pilot.Id, "Preserved", "", 4, portrait: missingSlot.Pilot.Portrait);
            Assert.That(loaded.ApplyPilot(missingSlot, fixedPilot, ArmyOfficer.None, null, Rules), Is.Null);
            Assert.That(loaded.TryReplace(missingSlot, "one"), Is.Null);
            Assert.That(missingSlot.Id, Is.EqualTo(missing.Id));
            Assert.That(missingSlot.Pilot.Id, Is.EqualTo(missing.Pilot.Id));

            var compatibleCatalog = ArmyDraft.FromFile(Catalog(35), carried);
            var incompatibleAmmo = compatibleCatalog.Slots[1];
            Assert.That(compatibleCatalog.EntryBlock(incompatibleAmmo), Does.Contain("cannot equip"));
            Assert.That(compatibleCatalog.SetLoadout(incompatibleAmmo, SpecialMunitions.None, ArtilleryAmmo.Standard, Rules), Is.Null);
            Assert.That(compatibleCatalog.EntryBlock(incompatibleAmmo), Is.Null);
        }

        [Test]
        public void RenameDuplicateDeleteAndExchangeRespectRevisionsAndDoNotOverwrite()
        {
            var draft = Draft(Catalog(35), out var original);
            var file = draft.ToFile(Guid.NewGuid(), "Original");
            var saved = library.Save(file);
            var renamed = library.Rename(saved, "Renamed");
            Assert.Throws<IOException>(() => library.Save(file, saved.Revision));
            Assert.Throws<IOException>(() => library.Delete(saved));
            Assert.That(renamed.Id, Is.EqualTo(saved.Id));
            Assert.That(library.Read(renamed.Id).File.Units[0].Id, Is.EqualTo(original.Id));
            var copy = library.Duplicate(renamed, "Copy");
            var duplicate = library.Read(copy.Id).File;
            Assert.That(duplicate.ArmyId, Is.Not.EqualTo(saved.Id));
            Assert.That(duplicate.Units[0].Id, Is.Not.EqualTo(original.Id));
            Assert.That(duplicate.Units[0].Pilot.Id, Is.Not.EqualTo(original.Pilot.Id));
            string export = Path.Combine(root, "portable.json");
            library.Export(renamed, export);
            Assert.Throws<IOException>(() => library.Export(renamed, export));
            var text = File.ReadAllText(export);
            var imported = library.Import(export);
            Assert.That(imported.Id, Is.Not.EqualTo(renamed.Id));
            Assert.That(library.Read(imported.Id).File.Units[0].Pilot.Id, Is.EqualTo(original.Pilot.Id));
            Assert.That(File.ReadAllText(export), Is.EqualTo(text));

            library.Delete(renamed);
            Assert.That(library.List().Select(entry => entry.Id), Is.EquivalentTo(new[] { copy.Id, imported.Id }));
            Assert.That(Directory.EnumerateFiles(Path.Combine(library.DirectoryPath, "Trash")).Single(), Does.Contain(renamed.Id.ToString("N")));
            Assert.That(Directory.EnumerateFiles(library.DirectoryPath, "*.tmp"), Is.Empty);
        }

        [Test]
        public void MalformedFilesAndUnsupportedVersionsStayIntact()
        {
            Directory.CreateDirectory(library.DirectoryPath);
            var id = Guid.NewGuid();
            string path = Path.Combine(library.DirectoryPath, $"{id:N}.json");
            const string future = "{\"version\":99,\"future\":{\"rules\":[1,2]}}";
            File.WriteAllText(path, future);
            Assert.That(library.List().Single().Error, Does.Contain("Unsupported army format version"));
            Assert.Throws<InvalidDataException>(() => library.Import(path));
            Assert.That(File.ReadAllText(path), Is.EqualTo(future));
            const string ambiguous = "{\"version\":1,\"version\":1}";
            File.WriteAllText(path, ambiguous);
            Assert.That(library.List().Single().Error, Is.Not.Empty);
            Assert.That(File.ReadAllText(path), Is.EqualTo(ambiguous));
        }

        [Test]
        public void BuilderSavesLoadsAndDistinguishesUnsavedDrafts()
        {
            var catalog = Catalog(35);
            var canvas = new GameObject("Army persistence canvas", typeof(Canvas));
            try
            {
                var builder = new ArmyBuilderView((RectTransform)canvas.transform, catalog, () => Rules, _ => true, () => { }, library);
                builder.Open(1920, 1080, 48);
                void Click(string name)
                {
                    var button = canvas.GetComponentsInChildren<Button>().Single(item => item.name == name);
                    Assert.That(button.interactable, Is.True, name);
                    button.onClick.Invoke();
                }
                void Name(string value) => canvas.GetComponentsInChildren<TMP_InputField>()
                    .Single(item => item.name == "Library value").text = value;

                Click("Open army library");
                Click("New army draft");
                Name("Draft");
                Click("Confirm library operation");
                Click("Open army library");
                Click("Save army draft");
                Name("Saved");
                Click("Confirm library operation");
                Assert.That(library.List().Single().Name, Is.EqualTo("Saved"));
                Click("Rename saved army");
                Name("Renamed");
                Click("Confirm library operation");
                Click("Close army library");
                Click("Edit Enemy army");
                Click("Open army library");
                Click("Saved armies row 1");
                Click("Load saved army");
                Click("Cancel library operation");
                Assert.That(canvas.GetComponentsInChildren<TMP_Text>().Any(label => label.text == "Army Builder · Enemy draft"), Is.True);
                Click("Load saved army");
                Click("Confirm library operation");
                Assert.That(canvas.GetComponentsInChildren<TMP_Text>().Any(label => label.text == "Army Builder · Renamed"), Is.True);
            }
            finally { UnityEngine.Object.DestroyImmediate(canvas); }
        }

        private static ArmyDraft Draft(LocalUnitDatabase catalog, out ArmySlot slot)
        {
            var army = new ArmyDraft(catalog) { Historical = false };
            Assert.That(army.TryAdd("one", out slot), Is.Null);
            return army;
        }

        private LocalUnitDatabase Catalog(int pv, bool lockSecond = false)
        {
            string variant = "{\"id\":\"one\",\"chassisId\":\"chassis\",\"unitClass\":\"BattleMech\",\"introductionYear\":3059," +
                "\"metadata\":{\"chassis\":\"Test\"},\"card\":{\"TP\":\"BM\",\"PV\":" + pv +
                ",\"SZ\":2,\"TMM\":2,\"OV\":1,\"Arm\":5,\"Str\":3,\"dmg\":{\"dmgS\":\"3\",\"dmgM\":\"2\",\"dmgL\":\"0\"}}," +
                "\"movement\":[{\"mode\":\"\",\"inches\":10,\"primary\":true}],\"simulationAbilities\":[\"AC2/1/0\",\"ART-AIS\"]}";
            string second = variant.Replace("\"one\"", "\"two\"");
            if (lockSecond) second = second.Insert(1, "\"implementationBlock\":\"Incompatible profile\",");
            string path = Path.Combine(root, "catalog.json");
            File.WriteAllText(path, "{\"schemaVersion\":3,\"chassis\":[{\"id\":\"chassis\",\"name\":\"Test\"," +
                "\"unitClass\":\"BattleMech\",\"modelReferenceId\":\"model\"}]," +
                "\"modelReferences\":[{\"id\":\"model\",\"assetKey\":\"test-model\"}]," +
                "\"variants\":[" + variant + "," + second + "]}");
            return LocalUnitDatabase.Load(path);
        }
    }
}
