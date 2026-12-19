using System;
using System.Collections.Generic;
using System.Linq;

namespace AlphaStrike.Battlefield
{
    internal sealed class ForceGroup
    {
        internal Guid Id { get; }
        internal string Label { get; set; }
        internal ArmyOrganization Kind { get; set; }
        internal int Size { get; set; }
        internal TacticalRole Role { get; set; }
        internal bool Collapsed { get; set; }

        internal ForceGroup(Guid id, string label, ArmyOrganization kind, int size, TacticalRole role, bool collapsed = false) =>
            (Id, Label, Kind, Size, Role, Collapsed) = (id, label, kind, size, role, collapsed);
    }

    internal sealed partial class ArmyDraft
    {
        private readonly List<ForceGroup> groups = new();
        internal IReadOnlyList<ForceGroup> Groups => groups;

        internal static int StandardGroupSize(ArmyOrganization kind) => kind switch
        {
            ArmyOrganization.MechStar => 5, ArmyOrganization.LevelII => 6, _ => 4
        };

        internal static string OrganizationLabel(ArmyOrganization kind) => kind switch
        {
            ArmyOrganization.MechStar => "Star", ArmyOrganization.LevelII => "Level II",
            ArmyOrganization.Custom => "Group", _ => "Lance"
        };

        internal ForceGroup AddGroup(ArmyOrganization kind)
        {
            if (groups.Count >= MaxUnits) return null;
            if (kind == ArmyOrganization.Ungrouped) kind = ArmyOrganization.Custom;
            var group = new ForceGroup(Guid.NewGuid(), $"{OrganizationLabel(kind)} {groups.Count + 1}", kind,
                StandardGroupSize(kind), TacticalRole.Generalist);
            groups.Add(group);
            return group;
        }

        internal void RemoveGroup(ForceGroup group)
        {
            if (!groups.Remove(group)) return;
            foreach (var slot in slots)
                if (slot.GroupId == group.Id) slot.GroupId = null;
        }

        internal void MoveGroup(ForceGroup group, int offset)
        {
            int from = groups.IndexOf(group), next = from + offset;
            if (from < 0 || (uint)next >= groups.Count) return;
            (groups[from], groups[next]) = (groups[next], groups[from]);
        }

        internal void MoveGroupBefore(ForceGroup group, Guid? destination)
        {
            if (destination == group.Id || !groups.Remove(group)) return;
            int index = groups.FindIndex(other => other.Id == destination);
            groups.Insert(index < 0 ? groups.Count : index, group);
        }

        internal bool AssignGroup(ArmySlot slot, Guid? id)
        {
            if (!slots.Contains(slot) || id.HasValue && !groups.Exists(group => group.Id == id)) return false;
            slot.GroupId = id;
            return true;
        }

        internal void AutoOrganize(ArmyOrganization kind, int customSize = 4)
        {
            if (kind == ArmyOrganization.Ungrouped)
            {
                string name = OriginLabel(FactionId) ?? "";
                kind = name.IndexOf("Clan ", StringComparison.OrdinalIgnoreCase) >= 0 ? ArmyOrganization.MechStar :
                    name.IndexOf("ComStar", StringComparison.OrdinalIgnoreCase) >= 0 ||
                    name.IndexOf("Word of Blake", StringComparison.OrdinalIgnoreCase) >= 0 ? ArmyOrganization.LevelII : ArmyOrganization.Lance;
            }
            Organization = kind;
            groups.Clear();
            foreach (var slot in slots) slot.GroupId = null;
            int size = kind == ArmyOrganization.Custom ? Math.Clamp(customSize, 1, MaxUnits) : StandardGroupSize(kind);
            var remaining = slots.Where(slot => slot.Definition != null)
                .Select(slot => (Slot: slot, Traits: new ForceUnitTraits(slot.Definition))).ToList();
            while (remaining.Count > 0)
            {
                var group = AddGroup(kind);
                group.Size = size;
                var anchor = remaining[0];
                remaining.RemoveAt(0);
                anchor.Slot.GroupId = group.Id;
                group.Role = anchor.Traits.Role;
                var roles = new HashSet<TacticalRole> { group.Role };
                for (int member = 1; member < size && remaining.Count > 0; member++)
                {
                    int best = 0;
                    double score = double.NegativeInfinity;
                    for (int i = 0; i < remaining.Count; i++)
                    {
                        var option = remaining[i].Traits;
                        double value = ForceCohesion.Movement(anchor.Traits, option) + (roles.Contains(option.Role) ? 0 : 0.65);
                        if (value <= score) continue;
                        (score, best) = (value, i);
                    }
                    remaining[best].Slot.GroupId = group.Id;
                    roles.Add(remaining[best].Traits.Role);
                    remaining.RemoveAt(best);
                }
            }
        }

        internal void MigrateGroups()
        {
            if (Organization == ArmyOrganization.Ungrouped) return;
            int size = StandardGroupSize(Organization);
            ForceGroup group = null;
            for (int i = 0; i < slots.Count; i++)
            {
                if (i % size == 0) group = AddGroup(Organization);
                if (group != null) slots[i].GroupId = group.Id;
            }
        }
    }
}
