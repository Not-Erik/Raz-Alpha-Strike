using System;
using System.Linq;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace AlphaStrike.Battlefield
{
    internal sealed class CampaignWorkshopView
    {
        private readonly RectTransform root, panel, detail;
        private readonly HudText summary;
        private readonly CampaignSession session;
        private readonly CampaignWorkshop workshop;
        private readonly Action<CampaignState> committed;
        private readonly CampaignEquipmentList cards;
        private readonly CampaignPersonnel personnel;
        private readonly LocalUnitDatabase catalog;
        private readonly Action<string, string, string, Action<string>, Team, float> painter;
        private RectTransform modal;
        private Guid selected;

        private SpecialMunitions weapon;
        private ArtilleryAmmo artillery;

        internal bool IsOpen => root != null && root.gameObject.activeSelf;

        internal CampaignWorkshopView(RectTransform parent, CampaignSession session, CampaignWorkshop workshop, Action<CampaignState> committed,
            LocalUnitDatabase catalog, CampaignPersonnel personnel, Action<string, string, string, Action<string>, Team, float> painter)
        {
            (this.session, this.workshop, this.committed) = (session, workshop, committed);
            (this.catalog, this.personnel, this.painter) = (catalog, personnel, painter);
            root = HudWidgets.Rect(parent, "Campaign Units");
            HudWidgets.Fill(root);
            HudWidgets.Surface(root, new Color(.09f, .10f, .12f, .88f));
            panel = HudWidgets.Rect(root, "Workshop panel");
            panel.anchorMin = new Vector2(.08f, .08f);
            panel.anchorMax = new Vector2(.92f, .92f);
            panel.offsetMin = panel.offsetMax = Vector2.zero;
            HudWidgets.Surface(panel, HudWidgets.Graphite);
            var header = Strip(panel, "Workshop title", 0, 38);
            HudWidgets.Surface(header, HudWidgets.Title);
            Label(header, "Units", 0, 38, 20);
            var close = (RectTransform)HudWidgets.Button(header, "Close campaign units", "Return", Back).transform;
            HudWidgets.Anchor(close, 1, 1);
            HudWidgets.Place(close, -5, 3, 94, 32);
            summary = Label(header, "", 0, 38);
            summary.rectTransform.offsetMin = new Vector2(115, 0);
            summary.rectTransform.offsetMax = new Vector2(-110, 0);
            detail = Scroll("Unit details and orders", .65f, 1);
            cards = new CampaignEquipmentList(panel, catalog, ShowUnit, Paint);
            Draw();
        }

        internal void Back()
        {
            if (modal != null) { CloseModal(); return; }
            root.gameObject.SetActive(false);
            UnityEngine.Object.Destroy(root.gameObject);
        }

        private void Draw()
        {
            try
            {
                var state = session.Snapshot();
                var ledger = CampaignWorkshop.Read(state);
                summary.text = $"{CampaignWorkshop.MonthText(state.Month)}   ·   {state.Treasury:N0} C-Bills";
                var entries = state.Units.OrderBy(row => row.VariantId, StringComparer.Ordinal).ThenBy(row => row.Id)
                    .Select(unit => CampaignCard.Owned(state, unit, personnel, ledger, catalog)).ToArray();
                cards.Bind(entries, selected);
            }
            catch (Exception error) when (ArmyLibrary.FileError(error)) { summary.text = error.Message; }
        }

        private void ShowUnit(CampaignCard card)
        {
            Clear(detail);
            var state = session.Snapshot();
            if (card == null)
            {
                selected = Guid.Empty;
                Label(detail, state.Units.Length == 0 ? "No owned equipment." : "No matching units.", 0, 30);
                return;
            }
            var unit = state.Units.Single(row => row.Id == card.Slot.Id);
            if (selected != unit.Id)
            {
                selected = unit.Id;
                (weapon, artillery) = (card.Condition.WeaponAmmo, card.Condition.ArtilleryAmmo);
            }
            if (workshop.Equipment(unit.VariantId, out var equipment))
                Details(state, unit, card.Condition, equipment, card.Block);
            else Label(detail, "This profile is missing or incompatible.", 0, 30);
        }

        private void Paint(ArmySlot slot)
        {
            var asset = MechGameplayVisuals.AssetIdFor(slot.Definition, slot.DisplayAsset);
            if (asset == null || painter == null) { summary.text = "No installed model is available for painting."; return; }
            var state = session.Snapshot();
            if (CampaignContracts.DeploymentLocked(state, slot.Id) || state.Travel.HasValue ||
                CampaignWorkshop.TrackCondition(state, slot.Id)?.Job != null)
            { summary.text = "The unit is unavailable for painting."; return; }
            painter(asset, ArmyDraft.RosterPaintFor(slot), "Unit-" + Guid.NewGuid().ToString("N"), scheme =>
            {
                var proposal = session.PreviewAction(workshop.Paint(slot.Id, asset, scheme));
                if (!proposal.CanConfirm) { summary.text = string.Join(" ", proposal.Blockers); return; }
                bool saved = session.Confirm(proposal);
                if (!saved) session.Reload();
                committed(session.Snapshot());
                MechGameplayVisuals.InvalidateSavedVisuals();
                Draw();
                if (!saved) summary.text = "The save changed. Review the unit before painting again.";
            }, Team.Allied, slot.Definition.Profile.Kind == UnitKind.BattleMech
                ? MechGameplayVisuals.HeightMm(slot.VariantId, slot.Definition.Profile.Size) : 0);
        }
        private void SelectLoadout(CampaignState state, WorkshopLedger ledger)
        {
            var unit = state.Units.FirstOrDefault(row => row.Id == selected);
            if (unit.Id == Guid.Empty) return;
            var condition = CampaignWorkshop.Unit(state, ledger, unit);
            (weapon, artillery) = (condition.WeaponAmmo, condition.ArtilleryAmmo);
        }

        private void Details(CampaignState state, CampaignUnit unit, WorkshopUnit condition, WorkshopEquipment equipment, string block)
        {
            var definition = equipment.Definition;
            var profile = definition.Profile;
            float y = 0;
            Info(equipment.Name, 20);
            Info(block ?? "Eligible to deploy");
            if (unit.PilotId is Guid pilotId)
                Button(detail, "Send crew to reserve", () => Review("Release crew", personnel.Assign(pilotId, null)), ref y);
            else
            {
                var ledger = CampaignPersonnel.Read(state);
                var reserves = state.Pilots.Where(p => !state.Units.Any(u => u.PilotId == p.Id))
                    .Where(p => ledger.Find(p.Id) is not { Dead: true } and not { Departed: true } and not { Temporary: true })
                    .Where(p => ledger.Find(p.Id)?.Specialty is not { } specialty || specialty == CampaignPersonnel.Specialty(profile.Kind))
                    .Select(p => (p.Id.ToString(), $"{p.Name} · Skill {p.Skill}")).ToArray();
                if (reserves.Length == 0) Info("No compatible reserve crew.");
                else Button(detail, "Assign crew", () => Choose("Assign crew", reserves, key =>
                    Review("Confirm assignment", personnel.Assign(Guid.Parse(key), unit.Id))), ref y);
            }
            Info((equipment.Tons is decimal tons ? $"{tons:0.##} t" : "Tonnage unavailable") +
                (equipment.ClanOrMixed ? " · Clan / Mixed" : "") + (equipment.Omni ? " · Omni" : ""));
            Info("Condition · " + ArmyBuilderView.Readable(condition.Damage.ToString()));
            Info($"Damage · Armor {condition.Armor} / {profile.Armor} · Structure {condition.Structure} / {profile.Structure}");
            if (condition.Damage >= CampaignRepairLevel.StructureOrCritical)
                Info($"Criticals · Engine {condition.Engine} · FC {condition.FireControl} · Move {condition.Movement} · Weapon {condition.Weapon}");
            if (condition.Motive > 0) Info($"Motive damage · {condition.Motive}");
            if (condition.Job is { } job)
                Info("Available " + CampaignWorkshop.MonthText(job.DueMonth) +
                    (job.TargetVariant == null ? "" : " · Refit to " + catalog.EconomyUnitName(job.TargetVariant)));
            else if (CampaignPersonnel.Read(state).Ended) Info("Campaign ended");
            else if (state.Travel.HasValue) Info("Workshop services are unavailable in transit.");
            else
            {
                if (workshop.RepairQuote(equipment, condition.Damage, state) is long repair)
                    Button(detail, $"Repair · {repair:N0} C-Bills · " +
                        (CampaignMaintenanceRules.ImmediateRepair(condition.Damage, equipment.Omni) ? "Immediate" : "1 month"),
                        () => Review("Repair", workshop.Repair(unit.Id)), ref y);
                else if (condition.Damage != CampaignRepairLevel.Fit) Info("A repair quote requires verified data.");
                if (!condition.Destroyed)
                {
                    Info(profile.HasAbility("ENE") ? "Energy · no standard ammunition required" :
                        condition.StandardLoaded ? "Standard ammunition · Ready" : "Standard ammunition · Depleted · −1 weapon damage");
                    var weapons = Enum.GetValues(typeof(SpecialMunitions)).Cast<SpecialMunitions>()
                        .Where(value => ArmyDraft.LoadoutBlock(definition, value, ArtilleryAmmo.Standard) == null).ToArray();
                    var shells = Enum.GetValues(typeof(ArtilleryAmmo)).Cast<ArtilleryAmmo>()
                        .Where(value => ArmyDraft.LoadoutBlock(definition, SpecialMunitions.None, value) == null).ToArray();
                    if (weapons.Length > 1)
                        Button(detail, "Weapon load · " + ArmyBuilderView.Readable(weapon.ToString()) +
                            (weapon == condition.WeaponAmmo && !condition.WeaponLoaded ? " · Depleted" : ""),
                            () => Choose("Weapon load", weapons.Select(value => (value.ToString(), ArmyBuilderView.Readable(value.ToString()))).ToArray(),
                                key => { weapon = Enum.Parse<SpecialMunitions>(key); Draw(); }), ref y);
                    if (shells.Length > 1)
                        Button(detail, "Artillery load · " + artillery + (artillery == condition.ArtilleryAmmo && !condition.ArtilleryLoaded ? " · Depleted" : ""),
                            () => Choose("Artillery load", shells.Select(value => (value.ToString(), value.ToString())).ToArray(),
                                key => { artillery = Enum.Parse<ArtilleryAmmo>(key); Draw(); }), ref y);
                    if (!condition.StandardLoaded || !condition.WeaponLoaded || !condition.ArtilleryLoaded ||
                        weapon != condition.WeaponAmmo || artillery != condition.ArtilleryAmmo)
                    {
                        long price = workshop.RearmQuote(condition, equipment, weapon, artillery, state);
                        Button(detail, $"Load ammunition · {price:N0} C-Bills", () => Review("Load ammunition",
                            workshop.Rearm(unit.Id, weapon, artillery)), ref y);
                    }
                    if (condition.Damage == CampaignRepairLevel.Fit)
                    {
                        var refits = workshop.Variants(equipment.Chassis)
                            .Select(id => workshop.Equipment(id, out var target) && workshop.RefitQuote(equipment, target, state) is { } quote &&
                                workshop.RefitBlock(state, unit, equipment, id, quote.Omni) == null
                                ? (id, target.Name + $" · {quote.Price:N0} C-Bills · " + (quote.Omni ? "Immediate" : "1 month"))
                                : default)
                            .Where(item => item.id != null).OrderBy(item => item.Item2, StringComparer.OrdinalIgnoreCase).ToArray();
                        if (refits.Length > 0)
                            Button(detail, "Change variant", () => Choose("Same-chassis variants", refits,
                                key => Review("Change variant", workshop.Refit(unit.Id, key))), ref y);
                        else Info("No compatible refit at this location.");
                    }
                }
            }
            detail.sizeDelta = new Vector2(0, y);
            void Info(string text, int size = 14)
            {
                var line = Label(detail, text, y, 27, size);
                line.textWrappingMode = TextWrappingModes.Normal;
                y += CampaignRowLayout.Fit((RectTransform)line.transform.parent, line, 27, 7);
            }
        }

        private void Choose(string title, (string, string)[] options, Action<string> apply) =>
            modal = HudChoicePopup.Open(root, root.rect.width, root.rect.height, 32, title, options, null,
                (key, _) => { CloseModal(); apply(key); }, CloseModal);

        private void Review(string title, ICampaignMonthlyRule action)
        {
            if (modal != null) return;
            try
            {
                var plan = session.PreviewAction(action);
                modal = HudWidgets.Rect(root, "Workshop confirmation");
                HudWidgets.Fill(modal);
                HudWidgets.Surface(modal, new Color(0, 0, 0, .65f));
                var box = HudWidgets.Rect(modal, title);
                HudWidgets.Anchor(box, .5f, .5f);
                HudWidgets.Place(box, 0, 0, Mathf.Min(470, root.rect.width - 24), 200);
                HudWidgets.Surface(box, HudWidgets.Graphite);
                var banner = Strip(box, title, 0, 36);
                HudWidgets.Surface(banner, HudWidgets.Title);
                Label(banner, title, 0, 36, 18);
                var text = Label(box, plan.CanConfirm
                    ? string.Join("\n", plan.Events.Select(row => row.Label + (row.Amount == 0 ? "" : $" · {row.Amount:N0} C-Bills"))) +
                        $"\nBalance · {plan.ProjectedBalance:N0} C-Bills"
                    : string.Join("\n", plan.Blockers), 42, 102);
                text.textWrappingMode = TextWrappingModes.Normal;
                float y = 152;
                var controls = Strip(box, "Workshop confirmation controls", y, 34);
                var confirm = HudWidgets.Button(controls, "Confirm Workshop order", "Confirm", () =>
                {
                    try
                    {
                        bool applied = session.Confirm(plan);
                        if (!applied) session.Reload();
                        var state = session.Snapshot();
                        committed(state);
                        CloseModal();
                        SelectLoadout(state, CampaignWorkshop.Read(state));
                        Draw();
                        if (!applied) summary.text = "The save changed. Review a new order.";
                    }
                    catch (Exception error) when (ArmyLibrary.FileError(error)) { CloseModal(); summary.text = error.Message; }
                }, HudWidgets.Amber);
                confirm.interactable = plan.CanConfirm;
                HudWidgets.Place((RectTransform)confirm.transform, 7, 0, 110, 34);
                var cancel = HudWidgets.Button(controls, "Cancel Workshop order", "Cancel", CloseModal);
                HudWidgets.Place((RectTransform)cancel.transform, 120, 0, 110, 34);
            }
            catch (Exception error) when (ArmyLibrary.FileError(error) || error is OverflowException) { summary.text = error.Message; }
        }

        private void CloseModal()
        {
            if (modal == null) return;
            modal.gameObject.SetActive(false);
            UnityEngine.Object.Destroy(modal.gameObject);
            modal = null;
        }

        private RectTransform Scroll(string name, float left, float right)
        {
            var scroll = HudWidgets.Scroll(panel, name, out var content);
            scroll.anchorMin = new Vector2(left, 0);
            scroll.anchorMax = new Vector2(right, 1);
            scroll.offsetMin = new Vector2(5, 6);
            scroll.offsetMax = new Vector2(-5, -143);
            return content;
        }

        private static RectTransform Strip(RectTransform parent, string name, float y, float height)
        {
            var rect = HudWidgets.Rect(parent, name);
            rect.anchorMax = Vector2.one;
            HudWidgets.Place(rect, 0, y, 0, height);
            return rect;
        }

        private static HudText Label(RectTransform parent, string text, float y, float height, int size = 14)
        {
            var line = HudWidgets.Label(Strip(parent, "Workshop text", y, height), "Text", text, size);
            HudWidgets.Fill(line.rectTransform);
            line.rectTransform.offsetMin = new Vector2(5, 0);
            line.rectTransform.offsetMax = new Vector2(-5, 0);
            line.richText = false;
            line.alignment = TextAlignmentOptions.MidlineLeft;
            return line;
        }

        private static void Button(RectTransform parent, string text, Action click, ref float y, bool active = false)
        {
            var row = Strip(parent, "Unit order row", y, 30);
            var button = HudWidgets.Button(row, text, text, click);
            HudWidgets.Fill((RectTransform)button.transform);
            var label = button.GetComponentInChildren<HudText>();
            label.richText = false;
            label.alignment = TextAlignmentOptions.MidlineLeft;
            label.overflowMode = TextOverflowModes.Ellipsis;
            if (active) label.color = HudWidgets.Amber;
            y += 32;
        }

        private static void Clear(RectTransform content)
        {
            content.GetComponent<CampaignRowLayout>()?.Clear();
            foreach (Transform child in content) { child.gameObject.SetActive(false); UnityEngine.Object.Destroy(child.gameObject); }
        }
    }
}
