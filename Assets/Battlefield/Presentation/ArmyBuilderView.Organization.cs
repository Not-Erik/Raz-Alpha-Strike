using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using UnityEngine;
using UnityEngine.UI;

namespace AlphaStrike.Battlefield
{
    internal sealed partial class ArmyBuilderView
    {
        private void ReadCapacity(string input)
        {
            bool empty = string.IsNullOrWhiteSpace(input);
            int halfUnits = 0;
            invalidCapacity = !empty && !TryCapacity(input, out halfUnits);
            if (!invalidCapacity) customCapacity = empty ? null : halfUnits;
            Changed();
        }

        private static bool TryCapacity(string input, out int halfUnits)
        {
            halfUnits = 0;
            if (!decimal.TryParse(input.Replace(',', '.'), NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out var value) ||
                value < 0 || value > ArmyDraft.MaxUnits || value * 2 % 1 != 0) return false;
            halfUnits = (int)(value * 2);
            return true;
        }

        private void PickScale() => Pick("Shared force scale", Enum.GetValues(typeof(ForceScale)).Cast<ForceScale>().Where(value => battleMode != TacticalMode.Skirmish || value != ForceScale.Custom).Select(value =>
        {
            var definition = ForceScaleDefinition.For(value);
            return (value.ToString(), definition is { } preset
                ? $"{ScaleName(value)} · {preset.TrackPv} Track PV · {preset.ContractPv} Contract PV" : "Custom");
        }), scale.ToString(), key =>
        {
            scale = Enum.Parse<ForceScale>(key);
            invalidBudget = invalidCapacity = false;
            Changed();
        });

        private void PickMap() => Pick("Shared map size", new (string, string)[] { ("Auto", "Automatic · scale or roster size") }
            .Concat(Enum.GetValues(typeof(MapSize)).Cast<MapSize>().Select(value => (value.ToString(), $"{value} · {(int)value}×17"))),
            mapOverride?.ToString() ?? "Auto", key =>
            {
                mapOverride = Enum.TryParse<MapSize>(key, out var value) ? value : null;
                Changed();
            });

        private void RefreshScale()
        {
            var preset = ForceScaleDefinition.For(scale);
            Caption(scaleButton, scale == ForceScale.Custom ? "Scale · Custom" : ScaleName(scale));
            Caption(mapButton, $"Map · {playtestMap?.Size.ToString() ?? mapOverride?.ToString() ?? (preset.HasValue ? preset.Value.DefaultMap + " (auto)" : "Auto")}");
            budget.interactable = capacity.interactable = !preset.HasValue;
            if (!budget.isFocused && !invalidBudget)
                budget.SetTextWithoutNotify((preset?.TrackPv ?? battle.Budget)?.ToString(CultureInfo.InvariantCulture) ?? "");
            if (!capacity.isFocused && !invalidCapacity)
                capacity.SetTextWithoutNotify((preset?.CapacityHalfUnits ?? customCapacity) is int half ? ForceScaleDefinition.DisplayCapacity(half) : "");
        }

        private static string ScaleName(ForceScale value) => value == ForceScale.Custom ? "Custom" : $"Scale {(int)value}";

        private void PickOrganization(ArmyDraft draft)
        {
            var choices = new List<(string, string)>
            {
                ("add", "Add group"), ("auto", "Auto-group · faction default"), ("template", "Auto-group · choose template")
            };
            choices.AddRange(draft.Groups.Select(group => (group.Id.ToString(), group.Label)));
            Pick("Force organization", choices, null, key =>
            {
                if (key == "add")
                    PickGroupKind("New group", kind => { var group = draft.AddGroup(kind); Changed(); if (group != null) EditGroup(draft, group); });
                else if (key == "auto") ConfirmRegroup(draft, ArmyOrganization.Ungrouped);
                else if (key == "template")
                    PickGroupKind("Group template", kind =>
                    {
                        if (kind == ArmyOrganization.Custom)
                            EditGroupText("Custom target size", "4", value =>
                            {
                                if (!TryNumber(value, out int size) || size is < 1 or > ArmyDraft.MaxUnits)
                                    throw new InvalidDataException("Enter a valid group size.");
                                ConfirmRegroup(draft, kind, size);
                            });
                        else ConfirmRegroup(draft, kind);
                    });
                else if (Guid.TryParse(key, out var id) && draft.Groups.FirstOrDefault(group => group.Id == id) is { } selected)
                    EditGroup(draft, selected);
            });
        }

        private void ConfirmRegroup(ArmyDraft draft, ArmyOrganization kind, int size = 4)
        {
            if (draft.Groups.Count > 0)
                Pick("Replace existing group assignments?", new[] { ("apply", "Replace groups"), ("cancel", "Cancel") },
                    null, key => { if (key == "apply") Apply(); });
            else Apply();
            void Apply() { draft.AutoOrganize(kind, size); Changed(); }
        }

        private void PickGroupKind(string title, Action<ArmyOrganization> choice) =>
            Pick(title, Enum.GetValues(typeof(ArmyOrganization)).Cast<ArmyOrganization>()
                .Where(kind => kind != ArmyOrganization.Ungrouped).Select(kind => (kind.ToString(), OrganizationName(kind))),
                null, key => choice(Enum.Parse<ArmyOrganization>(key)));

        internal void EditGroup(Team team, ForceGroup group) => EditGroup(drafts[(int)team], group);

        private void EditGroup(ArmyDraft draft, ForceGroup group) =>
            Pick(group.Label, new[] { ("name", "Rename"), ("role", "Role · " + group.Role), ("size", "Target size · " + group.Size),
                ("up", "Move group up"), ("down", "Move group down"), ("remove", "Ungroup members and remove") }, null, key =>
            {
                switch (key)
                {
                    case "name":
                        EditGroupText("Group name", group.Label, value => { group.Label = ArmyFile.CheckedName(value); Changed(); });
                        break;
                    case "role":
                        Pick("Group role", Enum.GetValues(typeof(TacticalRole)).Cast<TacticalRole>().Select(role => (role.ToString(), role.ToString())),
                            group.Role.ToString(), value => { group.Role = Enum.Parse<TacticalRole>(value); Changed(); });
                        break;
                    case "size":
                        EditGroupText("Group target size", group.Size.ToString(CultureInfo.InvariantCulture), value =>
                        {
                            if (!TryNumber(value, out int size) || size is < 1 or > ArmyDraft.MaxUnits)
                                throw new InvalidDataException("Enter a valid group size.");
                            group.Size = size;
                            Changed();
                        });
                        break;
                    case "up": draft.MoveGroup(group, -1); Changed(); break;
                    case "down": draft.MoveGroup(group, 1); Changed(); break;
                    case "remove": draft.RemoveGroup(group); Changed(); break;
                }
            });

        private void EditGroupText(string heading, string initial, Action<string> accept)
        {
            ClosePopup();
            popup = Panel(root, "Group edit overlay", new Color(0, 0, 0, .62f));
            HudWidgets.Fill(popup);
            var panel = Panel(popup, heading, HudWidgets.Graphite);
            float w = Mathf.Min(330, width - 24);
            HudWidgets.Place(panel, (width - w) / 2, (height - 150) / 2, w, 150);
            var title = HudWidgets.Label(panel, "Group field title", heading, 18);
            HudWidgets.Place(title.rectTransform, 8, 3, w - 16, 30);
            var input = HudWidgets.Input(panel, "Group field", initial);
            input.SetTextWithoutNotify(initial);
            input.characterLimit = 60;
            HudWidgets.Place((RectTransform)input.transform, 8, 38, w - 16, 38);
            var error = HudWidgets.Label(panel, "Group field error", "", 13, HudWidgets.Damage);
            HudWidgets.Place(error.rectTransform, 8, 77, w - 16, 32);
            var apply = HudWidgets.Button(panel, "Apply group field", "Apply", () =>
            {
                var edit = popup;
                try { accept(input.text); if (popup == edit) ClosePopup(); RecordArmy(finishedText: true); }
                catch (InvalidDataException issue) { error.text = issue.Message; }
            }, HudWidgets.Amber);
            var cancel = HudWidgets.Button(panel, "Cancel group field", "Cancel", ClosePopup);
            Put(apply, w - 170, 112, 78, 30);
            Put(cancel, w - 86, 112, 78, 30);
        }
    }
}
