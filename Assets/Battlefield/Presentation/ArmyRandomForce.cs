using System;
using System.Collections.Generic;
using System.Linq;

namespace AlphaStrike.Battlefield
{
    internal sealed partial class ArmyDraft
    {
        internal readonly struct RandomSettings
        {
            internal readonly int Target, Count, Skill;
            internal readonly IReadOnlyCollection<string> Classes;
            internal readonly int[] SizeWeights;
            internal readonly bool Pilots, Training;

            internal RandomSettings(int target, int count, int skill, IReadOnlyCollection<string> classes, int[] sizeWeights,
                bool pilots, bool training) =>
                (Target, Count, Skill, Classes, SizeWeights, Pilots, Training) = (target, count, skill, classes, sizeWeights, pilots, training);
        }

        internal string Generate(RandomSettings settings, ArmySetupRules rules, Random random, out ArmySlot[] roster)
        {
            roster = null;
            if (catalog == null) return "Load the local unit catalog first.";
            if (settings.Count is < 1 or > MaxUnits || settings.Skill is < 0 or > 7 || settings.Target <= 0)
                return "Enter a positive PV target, a valid unit count and skill from 0 to 7.";
            if (Historical && catalog.FactionSetupBlock(Year, FactionId) is string setup) return setup;
            if (Historical && !Budget.HasValue) return "Set the historical battle PV cap first.";
            int limit = Budget.HasValue && !PvLimitWaived ? Math.Min(Budget.Value, settings.Target) : settings.Target;
            if (settings.Classes.Count == 0 || !settings.SizeWeights.Any(weight => weight > 0))
                return "Select a unit type and at least one nonzero size weight.";
            if (Commands.Count > 0 && (!rules.Commands ||
                Commands.Count > BattleTurn.CommandSlots(settings.Skill * settings.Count, settings.Count,
                    Commands.Count == 1 ? Commands.First() : null)))
                return "The selected count and skill cannot support the force’s existing command abilities.";

            var pool = catalog.Query(new UnitCatalogQuery
                {
                    Year = Historical ? Year : null, FactionId = Historical ? FactionId : null,
                    PlayableOnly = true, ApplyCutoff = Historical
                })
                .Where(unit => settings.Classes.Contains(unit.UnitClass) && unit.Size > 0 && unit.Pv > 0)
                .Select(unit => (Unit: unit, Pv: CombatPointValue.Adjust(unit.Pv.Value, settings.Skill),
                    Size: Math.Min(settings.SizeWeights.Length, unit.Size.Value) - 1))
                .Where(item => settings.SizeWeights[item.Size] > 0)
                .OrderBy(item => item.Pv).ThenBy(item => item.Unit.Id, StringComparer.Ordinal).ToArray();
            if (pool.Length == 0 || pool[0].Pv * settings.Count > limit)
                return "No eligible force of that size fits the PV target and current restrictions.";

            // Draw by size, then prefer units around the remaining PV per slot. Always reserve enough for the cheapest fill.
            var sizes = pool.GroupBy(item => item.Size).Select(group => (Items: group.ToArray(), Weight: settings.SizeWeights[group.Key])).ToArray();
            var ids = new string[settings.Count];
            long remaining = limit;
            for (int i = 0; i < ids.Length; i++)
            {
                int left = ids.Length - i;
                long ceiling = remaining - pool[0].Pv * (left - 1);
                var usable = sizes.Where(group => group.Items[0].Pv <= ceiling).ToArray();
                int draw = random.Next(usable.Sum(group => group.Weight));
                int choice = 0;
                while (draw >= usable[choice].Weight) draw -= usable[choice++].Weight;
                var candidates = usable[choice].Items;
                int end = Array.FindLastIndex(candidates, item => item.Pv <= ceiling);
                if (left == 1)
                {
                    long price = candidates[end].Pv;
                    int first = Array.FindIndex(candidates, item => item.Pv == price);
                    end = random.Next(first, end + 1);
                }
                else
                {
                    double average = (double)remaining / left;
                    int a = random.Next(0, end + 1), b = random.Next(0, end + 1);
                    end = Math.Abs(candidates[a].Pv - average) <= Math.Abs(candidates[b].Pv - average) ? a : b;
                }
                ids[i] = candidates[end].Unit.Id;
                remaining -= candidates[end].Pv;
            }

            var result = new ArmySlot[ids.Length];
            for (int i = 0; i < ids.Length; i++)
            {
                string id = ids[i];
                if (Prepare(id, settings.Skill, Array.Empty<AbilityTag>(), out var definition) is string blocked) return blocked;
                var abilities = settings.Training && rules.Pilots
                    ? PilotRandomizer.Training(random, settings.Skill, tags =>
                        !tags.Any(tag => tag.Code == "Tactical Genius") && Project(id, settings.Skill, tags,
                            SpecialMunitions.None, ArtilleryAmmo.Standard, out _) == null)
                    : Array.Empty<AbilityTag>();
                if (abilities.Length > 0) Project(id, settings.Skill, abilities, SpecialMunitions.None, ArtilleryAmmo.Standard, out definition);
                var portrait = settings.Pilots ? PilotRandomizer.Portrait(random) : PortraitCatalog.Shared.Normalize(null);
                var pilot = new BattlePilot(Guid.NewGuid(), settings.Pilots ? PilotRandomizer.Name(random) : "",
                    settings.Pilots ? PilotRandomizer.Callsign(random) : "", settings.Skill, abilities, portrait);
                result[i] = new ArmySlot(definition, pilot)
                    { Officer = i == 0 && Commands.Count > 0 ? ArmyOfficer.Commander : ArmyOfficer.None };
            }
            roster = result;
            return null;
        }

        internal bool ApplyGeneratedRoster(IReadOnlyList<ArmySlot> roster)
        {
            if (roster == null || roster.Count is < 1 or > MaxUnits ||
                roster.Any(slot => EntryBlock(slot) != null) ||
                Budget.HasValue && !PvLimitWaived && roster.Sum(slot => slot.Pv.GetValueOrDefault()) > Budget)
                return false;
            slots.Clear();
            slots.AddRange(roster);
            return true;
        }
    }
}
