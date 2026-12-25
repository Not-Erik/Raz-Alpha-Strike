using System;
using System.IO;
using System.Linq;
using NUnit.Framework;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using UnityEngine.EventSystems;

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
            Assert.That(unit.Pilot.Portrait, Is.EqualTo(PortraitCatalog.Shared.MigrateSavedPilot(pilot).Portrait));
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
        public void NamedSaveRequiresConsentAndRejectsStaleConfirmation()
        {
            var draft = Draft(Catalog(35), out _);
            var saved = library.SaveNamed(draft.ToFile(Guid.NewGuid(), "Patrol"), null);
            Assert.That(library.FindNamedSave(" patrol ")?.Id, Is.EqualTo(saved.Id));
            Assert.Throws<IOException>(() => library.SaveNamed(draft.ToFile(Guid.NewGuid(), "patrol"), null));
            draft.Year = 3050;
            var changed = library.Save(draft.ToFile(saved.Id, "Patrol"), saved.Revision);
            draft.Year = 3040;
            Assert.Throws<IOException>(() => library.SaveNamed(draft.ToFile(saved.Id, "PATROL"), saved));
            Assert.That(library.Read(saved.Id).File.Restrictions.Year, Is.EqualTo(3050));
            var replaced = library.SaveNamed(draft.ToFile(saved.Id, "PATROL"), changed);
            Assert.That(replaced.Id, Is.EqualTo(saved.Id));
            Assert.That(library.Read(saved.Id).File.Restrictions.Year, Is.EqualTo(3040));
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
                TMP_InputField NameField() => canvas.GetComponentsInChildren<TMP_InputField>()
                    .Single(item => item.name == "Library value");
                void Name(string value) => NameField().text = value;

                TMP_InputField ForceName(string side) => canvas.GetComponentsInChildren<TMP_InputField>()
                    .Single(item => item.name == side + " force name");
                ForceName("BLUFOR").onEndEdit.Invoke("Saved");
                Click("BLUFOR Save");
                Assert.That(NameField().text, Is.EqualTo("Saved"));
                Assert.That(library.List(), Is.Empty);
                Name(" ");
                Click("Confirm library operation");
                Assert.That(library.List(), Is.Empty);
                Name("bad/name");
                Click("Confirm library operation");
                Assert.That(library.List(), Is.Empty);
                Name("NUL.json");
                Click("Confirm library operation");
                Assert.That(library.List(), Is.Empty);
                Name("Saved");
                Click("Confirm library operation");
                Assert.That(library.List().Single().Name, Is.EqualTo("Saved"));
                Click("BLUFOR Load");
                Click("Saved armies row 1");
                Click("Rename saved army");
                Name("Renamed");
                Click("Confirm library operation");
                Click("Close army library");
                Assert.That(ForceName("BLUFOR").text, Is.EqualTo("Renamed"));
                Click("REDFOR Load");
                Click("Saved armies row 1");
                Click("Load saved army");
                Click("Cancel library operation");
                Assert.That(ForceName("REDFOR").text, Is.EqualTo("REDFOR"));
                var year = canvas.GetComponentsInChildren<TMP_InputField>().Single(item => item.name == "Battle year");
                // The open library modal leaves the battle context in place when replacing a force.
                year.text = "3050";
                Click("Load saved army");
                Click("Confirm library operation");
                Assert.That(ForceName("REDFOR").text, Is.EqualTo("Renamed"));
                Assert.That(year.text, Is.EqualTo("3050"));
                Assert.That(library.Read(library.List().Single().Id).File.Restrictions.Year, Is.EqualTo(3061));
                var original = library.List().Single();
                Click("REDFOR Save");
                Assert.That(NameField().text, Is.EqualTo("Renamed"));
                Name("renamed");
                Click("Confirm library operation");
                Assert.That(library.List().Single().Revision, Is.EqualTo(original.Revision));
                Click("Cancel library operation");
                Assert.That(NameField().text, Is.EqualTo("renamed"));
                Assert.That(library.List().Single().Revision, Is.EqualTo(original.Revision));
                Click("Confirm library operation");
                Click("Confirm library operation");
                var replaced = library.List().Single();
                Assert.That(replaced.Id, Is.EqualTo(original.Id));
                Assert.That(library.Read(replaced.Id).File.Restrictions.Year, Is.EqualTo(3050));
                Assert.That(ForceName("BLUFOR").text, Is.EqualTo("Renamed"));
                Assert.That(ForceName("REDFOR").text, Is.EqualTo("renamed"));
            }
            finally { UnityEngine.Object.DestroyImmediate(canvas); }
        }

        [Test]
        public void ArmyCardsStackCollapseSelectAndRecycleWithoutChangingDraft()
        {
            var catalog = Catalog(35, armor: 40);
            var draft = Draft(catalog, out var first);
            for (int i = 1; i < 18; i++) Assert.That(draft.TryDuplicate(first, out _), Is.Null);
            var canvas = new GameObject("Army grid test canvas", typeof(Canvas));
            try
            {
                ArmySlot picked = null, edited = null;
                var grid = new ArmyCardGrid((RectTransform)canvas.transform, catalog, slot => picked = slot,
                    slot => edited = slot, _ => { }, _ => { });
                grid.Layout(0, 0, 460, 500);
                grid.Bind(draft, null, true, true);
                Canvas.ForceUpdateCanvases();
                var cards = ActiveCards();
                Assert.That(cards.Length, Is.InRange(2, 4));
                Assert.That(cards[0].anchoredPosition.y, Is.Zero);
                Assert.That(cards[1].anchoredPosition.y, Is.LessThan(0));
                Assert.That(cards.Select(card => card.rect.width).Distinct().Count(), Is.EqualTo(1));
                float cardWidth = cards[0].rect.width;
                var firstPreview = cards[0].GetComponentsInChildren<RawImage>().Single(image => image.name == "Army miniature");
                Assert.That(firstPreview.texture, Is.TypeOf<RenderTexture>());
                var secondPreview = cards[1].GetComponentsInChildren<RawImage>().Single(image => image.name == "Army miniature");
                Assert.That(secondPreview.texture, Is.Not.SameAs(firstPreview.texture));
                var sua = cards[0].GetComponentsInChildren<ScrollRect>().Single();
                Assert.That(sua.viewport.rect.height, Is.EqualTo(sua.transform.parent.GetComponent<RectTransform>().rect.height).Within(.01f));
                var stats = cards[0].GetComponentsInChildren<HudText>().Single(label => label.name == "Army movement statistics");
                foreach (var line in cards[0].GetComponentsInChildren<HudText>()
                    .Where(label => label.name is "Army movement statistics" or "Army damage statistics" or "Unit type and assignment"))
                {
                    line.ForceMeshUpdate();
                    Assert.That(line.textInfo.characterInfo.Take(line.textInfo.characterCount).Any(character => character.isVisible),
                        Is.True, line.name);
                }
                var armor = cards[0].GetComponentsInChildren<SegmentTrack>().Single(track => track.name == "Army Armor segments");
                Assert.That(armor.Capacity, Is.EqualTo(40));
                Assert.That(armor.RowCount, Is.EqualTo(1));
                Assert.That(armor.rectTransform.rect.width, Is.GreaterThan(stats.rectTransform.rect.width));
                var pane = (RectTransform)sua.transform.parent;
                var portrait = cards[0].GetComponentsInChildren<RectTransform>().Single(rect => rect.name == "Pilot portrait");
                Assert.That(portrait.rect.width, Is.EqualTo(portrait.rect.height).Within(.01f));
                Assert.That(portrait.anchoredPosition.x,
                    Is.GreaterThan(stats.rectTransform.anchoredPosition.x + stats.rectTransform.rect.width));
                Assert.That(pane.anchoredPosition.x, Is.GreaterThan(portrait.anchoredPosition.x + portrait.rect.width));
                var structure = cards[0].GetComponentsInChildren<HudText>().Single(label => label.name == "Army Structure value");
                float Bottom(RectTransform rect) => rect.TransformPoint(new Vector3(0, rect.rect.yMin, 0)).y;
                Assert.That(Bottom(pane), Is.EqualTo(Bottom(firstPreview.rectTransform)).Within(.01f));
                Assert.That(Bottom(portrait), Is.GreaterThan(Bottom(armor.rectTransform)));
                var art = cards[0].GetComponentInChildren<PilotPortraitImage>();
                if (art != null)
                {
                    Assert.That(art.uvRect.width, Is.EqualTo(art.uvRect.height));
                    Assert.That(art.uvRect.width, Is.LessThan(1), "Imported portraits should use the headshot frame.");
                }
                Assert.That(Bottom(structure.rectTransform), Is.EqualTo(Bottom(firstPreview.rectTransform)).Within(.01f));
                Click(cards[0], "Toggle unit card");
                Assert.That(picked, Is.Null);
                Assert.That(cards[0].rect.height, Is.EqualTo(ArmyUnitCard.HeaderHeight));
                Assert.That(cards[0].rect.width, Is.EqualTo(cardWidth));
                Assert.That(firstPreview.gameObject.activeInHierarchy, Is.False);
                Assert.That(cards[0].GetComponentsInChildren<Button>().Any(button => button.name == "Select army unit"), Is.False);
                Click(cards[0], "Toggle unit card");
                Click(cards[0], "Unit card body");
                Assert.That(picked, Is.SameAs(first));
                Click(cards[0], "Edit card pilot");
                Assert.That(edited, Is.SameAs(first));
                Assert.That(cards[0].rect.height, Is.EqualTo(ArmyUnitCard.ExpandedHeight));

                var scroll = grid.Root.GetComponent<ScrollRect>();
                scroll.verticalNormalizedPosition = 0;
                scroll.onValueChanged.Invoke(scroll.normalizedPosition);
                Assert.That(scroll.content.anchoredPosition.y, Is.GreaterThan(0));
                Assert.That(ActiveCards().Any(card => card.anchoredPosition.y == 0), Is.False);
                Assert.That(draft.Slots.First(), Is.SameAs(first));
                Assert.That(draft.Slots.Count, Is.EqualTo(18));

                grid.Layout(0, 0, 345, 500);
                grid.Bind(draft, first, true, true);
                Assert.That(ActiveCards().Count(card => card.anchoredPosition.y == 0), Is.EqualTo(1));

                RectTransform[] ActiveCards() => canvas.GetComponentsInChildren<RectTransform>()
                    .Where(rect => rect.name == "Army unit card").ToArray();
                void Click(RectTransform card, string name) =>
                    card.GetComponentsInChildren<Button>().Single(button => button.name == name).onClick.Invoke();
            }
            finally { UnityEngine.Object.DestroyImmediate(canvas); }
        }

        [Test]
        public void RosterDragReordersTransfersRejectsAndRestoresStableIdentity()
        {
            var catalog = Catalog(35, lockSecond: true);
            var left = Draft(catalog, out var first);
            Assert.That(left.TryDuplicate(first, out var second), Is.Null);
            var right = new ArmyDraft(catalog) { Historical = true };
            var pilot = new BattlePilot(first.Pilot.Id, "Eve Park", "Arc", 3, portrait: first.Pilot.Portrait);
            Assert.That(left.ApplyPilot(first, pilot, ArmyOfficer.None, null, Rules), Is.Null);
            Assert.That(left.TransferTo(left, first, 2), Is.Null);
            Assert.That(left.Slots, Is.EqualTo(new[] { second, first }));

            Assert.That(left.TransferTo(right, first, 0), Does.Contain("faction"));
            Assert.That(left.Slots, Has.Member(first));
            Assert.That(right.TryInsert("two", 0, out _), Is.Not.Null);
            right.Historical = false;
            Assert.That(left.TransferTo(right, first, 0), Is.Null);
            Assert.That(left.Slots, Is.EqualTo(new[] { second }));
            Assert.That(right.Slots.Single(), Is.SameAs(first));
            Assert.That(right.Slots.Single().Pilot, Is.SameAs(pilot));
            Assert.That(right.TotalPv, Is.EqualTo(CombatPointValue.Adjust(35, 3)));
            Assert.That(right.Remove(first), Is.True);
            Assert.That(right.Restore(first, 0), Is.True);
            Assert.That(right.Restore(first, 0), Is.False);
            Assert.That(right.Slots.Single().Pilot, Is.SameAs(pilot));
        }

        [Test]
        public void DragHandleDisablesClickAndBuilderCancelsOrAppliesDrop()
        {
            var catalog = Catalog(35);
            var canvas = new GameObject("Army drag test canvas", typeof(Canvas));
            var events = new GameObject("Army drag test events", typeof(EventSystem));
            try
            {
                var builder = new ArmyBuilderView((RectTransform)canvas.transform, catalog, () => Rules, _ => true, () => { }, library);
                builder.Open(1280, 720, 42);
                T Find<T>(string name) where T : Component =>
                    canvas.GetComponentsInChildren<T>().First(item => item.name == name);
                void Click(string name) => Find<Button>(name).onClick.Invoke();
                Click("Selection mode");
                Canvas.ForceUpdateCanvases();

                // The first row is a chassis group. Use the actual drag handler of its expanded variant.
                Click("Unit list row 1");
                var variant = Find<ArmyDragHandle>("Unit list row 2");
                var data = new PointerEventData(events.GetComponent<EventSystem>())
                    { button = PointerEventData.InputButton.Left, eligibleForClick = true, pointerDrag = variant.gameObject };
                Vector2 Point(RectTransform rect) => RectTransformUtility.WorldToScreenPoint(null, rect.TransformPoint(rect.rect.center));
                void Start(ArmyDragHandle handle)
                {
                    data.pointerDrag = handle.gameObject;
                    data.eligibleForClick = true;
                    data.position = Point((RectTransform)handle.transform);
                    handle.OnBeginDrag(data);
                    Assert.That(data.eligibleForClick, Is.False);
                }
                void Drop(Vector2 position)
                {
                    data.position = position;
                    data.pointerDrag.GetComponent<ArmyDragSurface>().OnEndDrag(data);
                    Canvas.ForceUpdateCanvases();
                }
                var blue = Find<RectTransform>("BLUFOR column");
                var red = Find<RectTransform>("REDFOR column");
                Start(variant);
                Drop(Point(blue));
                Start(variant);
                Drop(Point(red));
                var blueCard = blue.GetComponentInChildren<ArmyDragHandle>();
                blue.GetComponentsInChildren<Button>().Single(button => button.name == "Edit card pilot").onClick.Invoke();
                Find<TMP_InputField>("Pilot name input").text = "Transfer test pilot";
                Click("Apply pilot");
                var redCard = red.GetComponentInChildren<ArmyDragHandle>();
                Assert.That(blueCard, Is.Not.Null);
                Assert.That(redCard, Is.Not.Null);
                string Pilot(ArmyDragHandle handle) => handle.transform.parent.GetComponentsInChildren<HudText>()
                    .Single(label => label.name == "Army pilot name").text;
                string incomingPilot = Pilot(blueCard);
                var card = blueCard;
                Assert.That(card.transform.IsChildOf(blue), Is.True);
                Start(card);
                builder.Tick(true);
                var shield = Find<UnityEngine.UI.Image>("Army drag input shield");
                Assert.That(shield.raycastTarget, Is.True);
                data.pointerDrag.GetComponent<ArmyDragSurface>().OnEndDrag(new PointerEventData(events.GetComponent<EventSystem>())
                    { button = PointerEventData.InputButton.Right, position = Point(red) });
                Assert.That(shield.gameObject.activeSelf, Is.True);
                Drop(Point(red));
                Assert.That(shield.gameObject.activeSelf, Is.False);
                Assert.That(Find<ArmyDragHandle>("Toggle unit card").transform.IsChildOf(blue), Is.True);
                Start(card);
                Drop(Point(red));
                Assert.That(blue.GetComponentsInChildren<ArmyDragHandle>(), Is.Empty);
                Assert.That(red.GetComponentsInChildren<ArmyDragHandle>().Length, Is.EqualTo(2));
                card = red.GetComponentsInChildren<ArmyDragHandle>().Single(handle => Pilot(handle) == incomingPilot);
                Start(card);
                Drop(RectTransformUtility.WorldToScreenPoint(null, red.TransformPoint(new Vector2(red.rect.center.x, red.rect.yMax - 2))));
                Assert.That(Pilot(red.GetComponentInChildren<ArmyDragHandle>()), Is.EqualTo(incomingPilot));
                Start(red.GetComponentInChildren<ArmyDragHandle>());
                Drop(Point(blue));
                Assert.That(Pilot(blue.GetComponentInChildren<ArmyDragHandle>()), Is.EqualTo(incomingPilot));
                Start(blue.GetComponentInChildren<ArmyDragHandle>());
                Drop(Point(Find<RectTransform>("Battle configuration and Unit Browser")));
                Assert.That(blue.GetComponentsInChildren<ArmyDragHandle>(), Is.Empty);
                Click("Undo roster change");
                Assert.That(Pilot(blue.GetComponentInChildren<ArmyDragHandle>()), Is.EqualTo(incomingPilot));
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(events);
                UnityEngine.Object.DestroyImmediate(canvas);
            }
        }

        [Test]
        public void AdjacentAbilityCaptionsHaveSpaceBeforeTheFirstCanvasLayout()
        {
            var canvas = new GameObject("Army ability canvas", typeof(Canvas));
            try
            {
                var tags = new UnitAbilityTags((RectTransform)canvas.transform, "Army SUA scroll", _ => { }, _ => { }, true);
                tags.Add("SUA", new[] { new AbilityTag("IF1", "Indirect"), new AbilityTag("REAR1/1/-", "Rear") });
                HudWidgets.Place(tags.Root, 0, 0, 184, 102);
                tags.LayoutThreeLines(184, 102);
                Canvas.ForceUpdateCanvases();
                var buttons = tags.Root.GetComponentsInChildren<Button>();
                Assert.That(buttons, Has.Length.EqualTo(2));
                foreach (var button in buttons)
                {
                    var label = button.GetComponentInChildren<HudText>();
                    label.ForceMeshUpdate();
                    Assert.That(label.rectTransform.rect.width, Is.GreaterThanOrEqualTo(label.preferredWidth), button.name);
                }
                var first = (RectTransform)buttons[0].transform;
                var second = (RectTransform)buttons[1].transform;
                Assert.That(second.anchoredPosition.x, Is.GreaterThan(first.anchoredPosition.x + first.rect.width));
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(canvas);
            }
        }

        [Test]
        public void ArmyAbilityWheelIsHandledByItsOwnScrollRect()
        {
            var canvas = new GameObject("Army nested scroll canvas", typeof(Canvas));
            var events = new GameObject("Army nested scroll events", typeof(EventSystem));
            try
            {
                var outer = BrowserList.CreateScroll((RectTransform)canvas.transform, "Grid scroll", out var content);
                HudWidgets.Place((RectTransform)outer.transform, 0, 0, 500, 280);
                content.sizeDelta = new Vector2(0, 1000);
                var tags = new UnitAbilityTags(content, "Army SUA scroll", _ => { }, _ => { }, showScrollbar: true);
                var inner = tags.Root.GetComponent<ScrollRect>();
                const float wide = 184, height = 102;
                var gold = HudWidgets.Amber;
                var blue = new Color32(0xA0, 0xBE, 0xD5, 255);
                tags.Add("SUA", new[] { new AbilityTag("FLK", "Flak") }, color: gold);
                tags.Add("SPA", new[] { new AbilityTag("Lucky", "Luck") }, color: blue);
                HudWidgets.Place(tags.Root, 0, 16, wide, height);
                tags.LayoutThreeLines(wide, height);
                Assert.That(inner.viewport.offsetMax.x, Is.Zero);
                Assert.That(inner.content.sizeDelta.y, Is.EqualTo(height / 3).Within(.01f));
                Assert.That(inner.content.GetComponentsInChildren<Button>().Single(b => b.name == "Lucky")
                    .GetComponentInChildren<HudText>().color, Is.EqualTo((Color)blue));
                tags.Add("SUA", Enumerable.Range(0, 15).Select(index => new AbilityTag("TEST" + index, "Test")).ToArray(), color: gold);
                tags.LayoutThreeLines(wide, height);
                Canvas.ForceUpdateCanvases();
                Assert.That(inner.viewport.offsetMax.x, Is.EqualTo(-14));
                Assert.That(inner.content.sizeDelta.y, Is.GreaterThan(height));
                var child = tags.Root.GetComponentsInChildren<Button>().First().gameObject;
                var target = ExecuteEvents.ExecuteHierarchy(child, new PointerEventData(events.GetComponent<EventSystem>())
                    { scrollDelta = new Vector2(0, -3) }, ExecuteEvents.scrollHandler);
                Assert.That(target, Is.SameAs(tags.Root.gameObject));
                Assert.That(tags.Root.GetComponent<ScrollRect>().content.anchoredPosition.y, Is.GreaterThan(0));
                Assert.That(content.anchoredPosition.y, Is.Zero);
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(events);
                UnityEngine.Object.DestroyImmediate(canvas);
            }
        }

        [Test]
        public void QuickForceGenerationUsesConfiguredCountAndCurrentCapAndRestoresOnlyItsSide()
        {
            var canvas = new GameObject("Quick force canvas", typeof(Canvas));
            try
            {
                var builder = new ArmyBuilderView((RectTransform)canvas.transform, Catalog(35, lockSecond: true),
                    () => Rules, _ => true, () => { }, library);
                builder.Open(1920, 1080, 42);
                T Find<T>(string name) where T : Component =>
                    canvas.GetComponentsInChildren<T>().First(item => item.name == name);
                void Click(string name) => Find<Button>(name).onClick.Invoke();
                RectTransform Column(string side) => Find<RectTransform>(side + " column");
                string[] Names(string side) => Column(side).GetComponentsInChildren<HudText>()
                    .Where(text => text.name == "Army pilot name").Select(text => text.text).ToArray();

                Click("Selection mode");
                Click("BLUFOR quick random force");
                Click("REDFOR quick random force");
                var blue = Names("BLUFOR");
                var red = Names("REDFOR");
                Assert.That(blue.Length, Is.EqualTo(4));
                Assert.That(red.Length, Is.EqualTo(4));
                Assert.That(red, Has.None.EqualTo("Unnamed pilot"));

                Click("REDFOR random force");
                Find<TMP_InputField>("Unit count").text = "2";
                Click("Preview random force");
                builder.Tick(true);
                var cap = Find<TMP_InputField>("PV budget");
                cap.text = "69";
                Click("REDFOR quick random force");
                Assert.That(Names("REDFOR"), Is.EqualTo(red), "A failed generation must leave the roster intact.");
                cap.text = "70";
                Click("REDFOR quick random force");
                Assert.That(Names("REDFOR").Length, Is.EqualTo(2));
                Assert.That(Find<HudText>("REDFOR PV").text, Is.EqualTo("70/70 PV"));
                Assert.That(Names("BLUFOR"), Is.EqualTo(blue));
                Click("Undo roster change");
                Assert.That(Names("REDFOR"), Is.EqualTo(red));
                Assert.That(Names("BLUFOR"), Is.EqualTo(blue));

                var name = Find<TMP_InputField>("REDFOR force name");
                name.onEndEdit.Invoke("Vanguard");
                Assert.That(name.text, Is.EqualTo("Vanguard"));
            }
            finally { UnityEngine.Object.DestroyImmediate(canvas); }
        }

        [Test]
        public void RandomForcePreviewRespectsBudgetAndLocksWithoutChangingEitherForce()
        {
            var catalog = Catalog(35, lockSecond: true);
            var draft = Draft(catalog, out var previous);
            var other = Draft(catalog, out var opposing);
            ArmyDraft.RandomSettings Settings(int pv) =>
                new ArmyDraft.RandomSettings(pv, 2, 4, new[] { "BattleMech" }, new[] { 0, 1, 0, 0, 0 }, true, false);
            Assert.That(draft.Generate(Settings(69), default, new System.Random(7), out _), Is.Not.Null);
            Assert.That(draft.Generate(Settings(70), default, new System.Random(7), out var preview), Is.Null);
            Assert.That(preview.Select(unit => unit.VariantId), Is.EqualTo(new[] { "one", "one" }));
            Assert.That(preview.Sum(unit => unit.Pv), Is.EqualTo(70));
            Assert.That(draft.Slots.Single(), Is.SameAs(previous));
            Assert.That(draft.ApplyGeneratedRoster(preview), Is.True);
            Assert.That(draft.Slots, Is.EqualTo(preview));
            Assert.That(other.Slots.Single(), Is.SameAs(opposing));
        }

        [Test]
        public void GroupsMigratePersistAndTransferWithoutChangingPilotIdentity()
        {
            var catalog = Catalog(25);
            var source = Draft(catalog, out var original);
            source.Organization = ArmyOrganization.Lance;
            var old = source.ToFile(Guid.NewGuid(), "Legacy");
            old.Groups = null;
            var migrated = ArmyDraft.FromFile(catalog, old);
            var slot = migrated.Slots.Single();
            var group = migrated.Groups.Single();
            Assert.That(slot.GroupId, Is.EqualTo(group.Id));
            Assert.That(slot.Pilot.Id, Is.EqualTo(original.Pilot.Id));
            group.Label = "Screen";
            group.Role = TacticalRole.Scout;
            group.Size = 7;
            group.Collapsed = true;
            migrated.Scale = ForceScale.Scale1;
            migrated.MapOverride = MapSize.Large;
            var entry = library.Save(migrated.ToFile(Guid.NewGuid(), "Grouped"));
            var loaded = ArmyDraft.FromFile(catalog, library.Read(entry.Id).File);
            Assert.That(loaded.Groups.Single().Role, Is.EqualTo(TacticalRole.Scout));
            Assert.That(loaded.Groups.Single().Size, Is.EqualTo(7));
            Assert.That(loaded.Groups.Single().Collapsed, Is.True);
            Assert.That(loaded.Budget, Is.EqualTo(100));
            Assert.That(loaded.MapOverride, Is.EqualTo(MapSize.Large));
            Assert.That(loaded.SupportBudget, Is.EqualTo(15));
            Assert.That(loaded.Snapshot().Membership.Single(), Is.EqualTo(group.Id));
            var fork = library.Read(library.Duplicate(entry, "Fork").Id).File;
            Assert.That(fork.Units.Single().GroupId, Is.EqualTo(fork.Groups.Single().Id).And.Not.EqualTo(group.Id));

            var receiving = Draft(catalog, out _);
            var destination = receiving.AddGroup(ArmyOrganization.LevelII);
            var transferring = loaded.Slots.Single();
            Assert.That(loaded.TransferTo(receiving, transferring, 0), Is.Null);
            Assert.That(transferring.GroupId, Is.Null);
            Assert.That(receiving.AssignGroup(transferring, destination.Id), Is.True);
            Assert.That(transferring.Pilot.Id, Is.EqualTo(original.Pilot.Id));
            Assert.That(receiving.Snapshot().Membership[0], Is.EqualTo(destination.Id));
            receiving.RemoveGroup(destination);
            Assert.That(transferring.GroupId, Is.Null);
        }

        [Test]
        public void ScaleControlsValidateBothForcesAndRetainManualMapAndCustomLimits()
        {
            var canvas = new GameObject("Scale controls canvas", typeof(Canvas));
            try
            {
                var builder = new ArmyBuilderView((RectTransform)canvas.transform, Catalog(10),
                    () => Rules, _ => true, () => { }, library);
                builder.Open(1920, 1080, 42);
                void Click(string name) => canvas.GetComponentsInChildren<Button>().First(item => item.name == name).onClick.Invoke();
                void Pick(string text)
                {
                    Canvas.ForceUpdateCanvases();
                    canvas.GetComponentsInChildren<Button>().First(button =>
                        button.GetComponentInChildren<HudText>()?.text.StartsWith(text, StringComparison.Ordinal) == true).onClick.Invoke();
                }
                Click("Selection mode");
                var budget = canvas.GetComponentsInChildren<TMP_InputField>().Single(item => item.name == "PV budget");
                budget.text = "180";
                Click("Battle map size");
                Pick("Large ·");
                Click("Battle scale");
                Pick("Scale 1 · 100");
                Assert.That(budget.text, Is.EqualTo("100"));
                Assert.That(budget.interactable, Is.False);
                Assert.That(canvas.GetComponentsInChildren<HudText>().Count(label => label.text.Contains("/4 · 15 BSP")), Is.EqualTo(2));
                Assert.That(canvas.GetComponentsInChildren<HudText>().Any(label => label.text == "Map · Large"), Is.True);
                Click("Battle scale");
                Pick("Custom");
                Assert.That(budget.text, Is.EqualTo("180"));
                Assert.That(budget.interactable, Is.True);
            }
            finally { UnityEngine.Object.DestroyImmediate(canvas); }
        }

        private static ArmyDraft Draft(LocalUnitDatabase catalog, out ArmySlot slot)
        {
            var army = new ArmyDraft(catalog) { Historical = false };
            Assert.That(army.TryAdd("one", out slot), Is.Null);
            return army;
        }

        private LocalUnitDatabase Catalog(int pv, bool lockSecond = false, int armor = 5)
        {
            string variant = "{\"id\":\"one\",\"chassisId\":\"chassis\",\"unitClass\":\"BattleMech\",\"introductionYear\":3059," +
                "\"metadata\":{\"chassis\":\"Test\"},\"card\":{\"TP\":\"BM\",\"PV\":" + pv +
                ",\"SZ\":2,\"TMM\":2,\"OV\":1,\"Arm\":" + armor + ",\"Str\":3,\"dmg\":{\"dmgS\":\"3\",\"dmgM\":\"2\",\"dmgL\":\"0\"}}," +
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
