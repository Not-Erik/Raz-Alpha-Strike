using System;
using System.Collections.Generic;
using System.Linq;

namespace AlphaStrike.Battlefield
{
    internal enum ArmyOrganization { Ungrouped, Lance, MechStar, LevelII }
    internal enum ArmyOfficer { None, Commander, Deputy }

    internal readonly struct ArmySetupRules
    {
        internal readonly bool Pilots, Commands, Support, Mines;

        internal ArmySetupRules(bool pilots, bool commands, bool support, bool mines) =>
            (Pilots, Commands, Support, Mines) = (pilots, commands, support, mines);
    }

    internal sealed class ArmySlot
    {
        internal UnitDefinition Definition { get; set; }
        internal ArmyOfficer Officer { get; set; }
        internal BattlePilot Pilot { get; set; }
        internal int Skill => Pilot.Skill;
        internal long Pv => CombatPointValue.Adjust(Definition.Profile.Pv, Skill);
        internal IReadOnlyList<AbilityTag> Training => Pilot.Abilities;

        internal ArmySlot(UnitDefinition definition, BattlePilot pilot = null)
        {
            Definition = definition;
            Pilot = pilot ?? new BattlePilot(Guid.NewGuid(), "", "", definition.Profile.Skill, definition.Profile.Spa);
        }
    }

    internal sealed class ArmyDraft
    {
        internal const int DeploymentRows = 4;
        internal const int MaxUnits = 48 * DeploymentRows;
        private readonly LocalUnitDatabase catalog;
        private readonly List<ArmySlot> slots = new();
        private readonly int[] support = new int[SupportRules.Count];
        private readonly HashSet<CommandAbility> commands = new();

        internal IReadOnlyList<ArmySlot> Slots { get; }
        internal IReadOnlyList<int> Support { get; }
        internal IReadOnlyCollection<CommandAbility> Commands => commands;
        internal int? Budget { get; set; } = 200;
        internal int Year { get; set; } = 3061;
        internal string FactionId { get; set; }
        internal bool Historical { get; set; } = true;
        internal int SupportBudget { get; set; }
        internal ArmyOrganization Organization { get; set; }
        internal long TotalPv => slots.Sum(slot => slot.Pv);
        internal decimal SpentBsp
        {
            get
            {
                decimal total = 0;
                for (int i = 0; i < support.Length; i++) total += support[i] * SupportRules.Profile((BattlefieldSupport)i).Cost;
                return total;
            }
        }

        internal int CommandLimit => BattleTurn.CommandSlots(slots.Sum(slot => slot.Skill), slots.Count,
            commands.Count == 1 ? commands.First() : null);

        internal ArmyDraft(LocalUnitDatabase catalog)
        {
            this.catalog = catalog;
            Slots = slots.AsReadOnly();
            Support = Array.AsReadOnly(support);
        }

        internal string SelectionBlock(string id)
        {
            if (catalog == null) return "Load the private schema v3 catalog.";
            if (id == LocalUnitDatabase.GenericInfantryId) return "Generic infantry needs a verified base PV.";
            var eligibility = catalog.GetEligibility(id, applyCutoff: Historical);
            if (!eligibility.CanDeploy) return eligibility.Block;
            if (!Historical) return null;
            if (!catalog.HasNativeFaction(FactionId)) return "Choose a faction for historical selection.";
            if (catalog.EraForYear(Year) == null) return "Choose a year covered by the MUL era calendar.";
            var evidence = catalog.GetHistoricalAvailability(id, Year, factionId: FactionId);
            return evidence == HistoricalAvailability.ListedInEra ? null : "Historical availability: " + evidence + ".";
        }

        internal string TryAdd(string id, out ArmySlot slot)
        {
            slot = null;
            if (slots.Count >= MaxUnits) return "Deployment capacity reached.";
            string error = Prepare(id, 4, Array.Empty<AbilityTag>(), out var definition);
            if (error != null) return error;
            slot = new ArmySlot(definition);
            slots.Add(slot);
            return null;
        }

        internal string TryDuplicate(ArmySlot source, out ArmySlot slot)
        {
            slot = null;
            if (!slots.Contains(source)) return "Select a roster entry.";
            if (slots.Count >= MaxUnits) return "Deployment capacity reached.";
            string error = SelectionBlock(source.Definition.Id);
            if (error != null) return error;
            slot = new ArmySlot(source.Definition, new BattlePilot(Guid.NewGuid(), source.Pilot.Name,
                source.Pilot.Callsign, source.Skill, source.Training, source.Pilot.Portrait));
            slots.Insert(slots.IndexOf(source) + 1, slot);
            return null;
        }

        internal string TryReplace(ArmySlot slot, string id) =>
            slots.Contains(slot) ? Change(slot, id, slot.Skill, slot.Training.ToArray()) : "Select a roster entry.";

        internal string TrySetSkill(ArmySlot slot, int skill) =>
            slots.Contains(slot) ? Change(slot, slot.Definition.Id, skill, slot.Training.ToArray()) : "Select a roster entry.";

        internal string ToggleSpa(ArmySlot slot, string name)
        {
            if (!slots.Contains(slot)) return "Select a roster entry.";
            var training = slot.Training.ToList();
            int existing = training.FindIndex(ability => ability.Code == name);
            if (existing >= 0) training.RemoveAt(existing);
            else training.Add(PilotRules.Tag(name));
            return Change(slot, slot.Definition.Id, slot.Skill, training.ToArray());
        }

        private string Change(ArmySlot slot, string id, int skill, AbilityTag[] abilities)
        {
            string error = Prepare(id, skill, abilities, out var definition);
            if (error == null)
            {
                slot.Definition = definition;
                slot.Pilot = new BattlePilot(slot.Pilot.Id, slot.Pilot.Name, slot.Pilot.Callsign, skill, abilities, slot.Pilot.Portrait);
            }
            return error;
        }

        internal string ApplyPilot(ArmySlot slot, BattlePilot pilot, ArmyOfficer officer,
            CommandAbility[] selectedCommands, ArmySetupRules rules)
        {
            if (!slots.Contains(slot) || pilot == null || pilot.Id != slot.Pilot.Id) return "Select a pilot assignment.";
            if (!rules.Pilots && pilot.Abilities.Count != 0) return "Special Pilot Abilities are disabled.";
            if (!Enum.IsDefined(typeof(ArmyOfficer), officer)) return "Select a valid officer role.";

            string error = Prepare(slot.Definition.Id, pilot.Skill, pilot.Abilities.ToArray(), out var definition);
            if (error != null) return error;
            if (officer != ArmyOfficer.Commander && definition.Profile.PilotTraining.ActiveAbilities.HasFlag(PilotAbility.TacticalGenius))
                return "Tactical Genius requires the force commander.";
            if (officer == ArmyOfficer.Commander && slots.Any(other => other != slot &&
                other.Officer == ArmyOfficer.Commander && other.Definition.Profile.PilotTraining.ActiveAbilities.HasFlag(PilotAbility.TacticalGenius)))
                return "Remove Tactical Genius from the current commander before reassigning command.";
            int officers = slots.Count(other => other != slot && other.Officer != ArmyOfficer.None &&
                !(officer == ArmyOfficer.Commander && other.Officer == ArmyOfficer.Commander));
            if (officer != ArmyOfficer.None && officers >= BattleTurn.OfficerSlots(slots.Count))
                return "Too many key officers for this force.";
            if (selectedCommands != null)
            {
                if (officer != ArmyOfficer.Commander) return "Select command abilities on the commander.";
                if (!rules.Commands && selectedCommands.Length != 0) return "Special Command Abilities are disabled.";
                int totalSkill = slots.Sum(other => other.Skill) - slot.Skill + pilot.Skill;
                int limit = BattleTurn.CommandSlots(totalSkill, slots.Count,
                    selectedCommands.Length == 1 ? selectedCommands[0] : null);
                if (selectedCommands.Length > limit || selectedCommands.Distinct().Count() != selectedCommands.Length ||
                    selectedCommands.Any(ability => !Enum.IsDefined(typeof(CommandAbility), ability) ||
                        ability == CommandAbility.RegionalSpecialization))
                    return $"Select up to {limit} compatible command abilities for this force.";
            }

            slot.Definition = definition;
            slot.Pilot = pilot;
            SetOfficer(slot, officer);
            if (selectedCommands != null)
            {
                commands.Clear();
                commands.UnionWith(selectedCommands);
            }
            return null;
        }

        private string Prepare(string id, int skill, AbilityTag[] abilities, out UnitDefinition definition)
        {
            definition = null;
            if (skill is < 0 or > 7) return "Skill must be between 0 and 7.";
            string error = SelectionBlock(id);
            if (error != null) return error;
            if (!catalog.TryCreateDefinition(id, skill, out definition, out error, applyCutoff: Historical, spa: abilities))
                return error;
            if (definition.Profile.Pv < 1) return "A positive printed PV is required.";
            var training = definition.Profile.PilotTraining;
            if ((training.ActiveAbilities & PilotAbility.JumpingJack) != 0 && definition.JumpMove == 0)
                return "Jumping Jack requires jump movement.";
            return training.Restriction;
        }

        internal bool Remove(ArmySlot slot) => slots.Remove(slot);

        internal void Move(ArmySlot slot, int delta)
        {
            int from = slots.IndexOf(slot), target = from + delta;
            if (from < 0 || (uint)target >= slots.Count) return;
            (slots[from], slots[target]) = (slots[target], slots[from]);
        }

        internal void CycleOfficer(ArmySlot slot)
        {
            if (!slots.Contains(slot)) return;
            SetOfficer(slot, slot.Officer switch
            {
                ArmyOfficer.None => ArmyOfficer.Commander,
                ArmyOfficer.Commander => ArmyOfficer.Deputy,
                _ => ArmyOfficer.None
            });
        }

        private void SetOfficer(ArmySlot slot, ArmyOfficer officer)
        {
            if (officer == ArmyOfficer.Commander)
                foreach (var other in slots)
                    if (other != slot && other.Officer == ArmyOfficer.Commander) other.Officer = ArmyOfficer.None;
            slot.Officer = officer;
        }

        internal void ToggleCommand(CommandAbility ability)
        {
            if (!commands.Remove(ability)) commands.Add(ability);
        }

        internal bool ChangeSupport(BattlefieldSupport kind, bool increase, ArmySetupRules rules)
        {
            int index = (int)kind;
            if ((uint)index >= support.Length) return false;
            if (!increase)
            {
                if (support[index] == 0) return false;
                support[index]--;
                return true;
            }
            var profile = SupportRules.Profile(kind);
            if (!rules.Support || profile.Target == SupportTarget.Minefield && !rules.Mines ||
                SpentBsp + profile.Cost > SupportBudget) return false;
            support[index]++;
            return true;
        }

        internal IEnumerable<string> Blocks(ArmySetupRules rules)
        {
            if (slots.Count == 0) yield return "Add at least one unit.";
            if (Historical && !Budget.HasValue) yield return "Set a PV limit for historical play.";
            if (Budget is int budget && TotalPv > budget) yield return $"Over the PV limit by {TotalPv - budget}.";
            if (Historical && catalog?.HasNativeFaction(FactionId) != true) yield return "Set a historical faction.";
            if (Historical && catalog?.EraForYear(Year) == null) yield return "Set a year covered by the MUL calendar.";
            foreach (var slot in slots)
            {
                string blocked = SelectionBlock(slot.Definition.Id);
                if (blocked != null) yield return slot.Definition.DisplayName + " · " + blocked;
            }

            bool genius = slots.Any(slot => slot.Definition.Profile.PilotTraining.ActiveAbilities.HasFlag(PilotAbility.TacticalGenius));
            if (!rules.Pilots && slots.Any(slot => slot.Training.Count != 0)) yield return "Special Pilot Abilities are disabled in battle settings.";
            if (!rules.Commands && commands.Count > 0) yield return "Special Command Abilities are disabled in battle settings.";
            var commander = slots.FirstOrDefault(slot => slot.Officer == ArmyOfficer.Commander);
            int officers = slots.Count(slot => slot.Officer != ArmyOfficer.None);
            if (officers > BattleTurn.OfficerSlots(slots.Count)) yield return "Too many key officers for this force.";
            if ((officers != 0 || commands.Count > 0 || genius) && commander == null) yield return "Designate a force commander.";
            if (genius && slots.Any(slot => slot != commander &&
                slot.Definition.Profile.PilotTraining.ActiveAbilities.HasFlag(PilotAbility.TacticalGenius)))
                yield return "Tactical Genius must be assigned to the commander only.";
            if (commands.Count > CommandLimit) yield return $"Average Skill allows {CommandLimit} selected command abilities.";
            if (!rules.Support && SupportBudget > 0) yield return "Battlefield Support is disabled in battle settings.";
            if (SpentBsp > SupportBudget) yield return "Reserved support exceeds the BSP budget.";
            if (!rules.Mines && support.Skip((int)BattlefieldSupport.LightMines).Any(count => count != 0))
                yield return "Minefield support is disabled in battle settings.";
        }

        internal string Advisor()
        {
            int trained = slots.Count(slot => slot.Training.Count != 0);
            if (trained > 1 && trained * 4 > slots.Count) return "SPA density exceeds the AS:CE p. 92 rule of thumb.";
            if (Organization == ArmyOrganization.MechStar && slots.Any(slot => !slot.Definition.Profile.IsMech))
                return "Mixed groups use neutral labels. A ’Mech Star is five ’Mechs.";
            return null;
        }

        internal string GroupLabel(int index) => Organization switch
        {
            ArmyOrganization.Lance => $"Lance {index / 4 + 1}",
            ArmyOrganization.MechStar => slots.Skip(index / 5 * 5).Take(5).All(slot => slot.Definition.Profile.IsMech)
                ? $"Star {index / 5 + 1}" : $"Group {index / 5 + 1}",
            ArmyOrganization.LevelII => $"Level II {index / 6 + 1}",
            _ => null
        };

        internal ArmyBattleForce Snapshot() => new(slots.Select(slot => slot.Definition).ToArray(),
            slots.Select(slot => slot.Pilot).ToArray(),
            slots.FindIndex(slot => slot.Officer == ArmyOfficer.Commander),
            Enumerable.Range(0, slots.Count).Where(index => slots[index].Officer == ArmyOfficer.Deputy).ToArray(),
            commands.OrderBy(ability => ability).ToArray(), SupportBudget, (int[])support.Clone());
    }

    internal sealed class ArmyBattleForce
    {
        internal IReadOnlyList<UnitDefinition> Units { get; }
        internal IReadOnlyList<BattlePilot> Pilots { get; }
        internal int Commander { get; }
        internal IReadOnlyList<int> Deputies { get; }
        internal IReadOnlyList<CommandAbility> Commands { get; }
        internal int SupportBudget { get; }
        internal IReadOnlyList<int> Support { get; }

        internal ArmyBattleForce(UnitDefinition[] units, BattlePilot[] pilots, int commander, int[] deputies, CommandAbility[] commands,
            int supportBudget, int[] support)
        {
            Units = Array.AsReadOnly(units);
            Pilots = Array.AsReadOnly(pilots);
            Commander = commander;
            Deputies = Array.AsReadOnly(deputies);
            Commands = Array.AsReadOnly(commands);
            SupportBudget = supportBudget;
            Support = Array.AsReadOnly(support);
        }
    }

    internal sealed class ArmyBattleSetup
    {
        private readonly ArmyBattleForce[] forces;
        internal ArmyBattleForce Force(Team side) => forces[(int)side];
        internal int LargestForce => Math.Max(forces[0].Units.Count, forces[1].Units.Count);
        internal MapSize BoardSize => LargestForce <= 16 * ArmyDraft.DeploymentRows ? MapSize.Small :
            LargestForce <= 32 * ArmyDraft.DeploymentRows ? MapSize.Standard : MapSize.Large;

        internal ArmyBattleSetup(ArmyDraft allied, ArmyDraft enemy) => forces = new[] { allied.Snapshot(), enemy.Snapshot() };

        internal static Hex DeploymentHex(BattlefieldMap map, Team side, int slot, int count)
        {
            int rank = slot / map.Width;
            int width = Math.Min(map.Width, count - rank * map.Width);
            int column = (map.Width - width) / 2 + slot % map.Width;
            int row = side == Team.Allied ? ArmyDraft.DeploymentRows - 1 - rank : map.Height - ArmyDraft.DeploymentRows + rank;
            return Hex.FromOffset(column, row);
        }
    }
}
