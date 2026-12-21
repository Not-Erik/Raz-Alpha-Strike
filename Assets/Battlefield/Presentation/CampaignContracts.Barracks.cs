using System;
using System.Collections.Generic;
using System.Linq;

namespace AlphaStrike.Battlefield
{
    internal sealed class BarracksDetachment
    {
        public Guid Barracks, Unit, Pilot;
    }

    internal sealed partial class CampaignContracts
    {
        internal bool IsBarracks(CampaignState state, CampaignUnit unit) =>
            catalog.TryUnit(state, unit, false, out var definition) && definition.Profile.IsInfantry;

        private string MusterBarracks(CampaignMonthContext project, CampaignState state, ContractTrack track,
            IDictionary<Guid, int> extras, ref Guid[] selection)
        {
            if (extras == null || extras.Count == 0) return null;
            var units = state.Units.ToList();
            var pilots = state.Pilots.ToList();
            var crew = CampaignPersonnel.Read(state);
            var detachments = new List<BarracksDetachment>();
            foreach (var choice in extras.OrderBy(choice => choice.Key))
            {
                if (choice.Value is < 1 or > 2 || !selection.Contains(choice.Key))
                    return "An emergency deployment adds one or two detachments to a selected barracks.";
                var parent = state.Units.FirstOrDefault(row => row.Id == choice.Key);
                var pilot = state.Pilots.FirstOrDefault(row => row.Id == parent.PilotId);
                if (pilot.Id == Guid.Empty || crew.Find(pilot.Id)?.Temporary == true || !IsBarracks(state, parent))
                    return "Only an assigned company infantry or battle armor barracks may muster extra detachments.";
                for (int index = 0; index < choice.Value; index++)
                {
                    string key = $"barracks/{track.Id}/{parent.Id:N}/{index}";
                    var unit = parent;
                    var auxiliary = pilot;
                    unit.Id = CampaignEconomy.LotId(state.Id, state.Month, key);
                    auxiliary.Id = CampaignEconomy.LotId(state.Id, state.Month, key + "/crew");
                    auxiliary.Name = $"{pilot.Name} · Detachment {index + 2}";
                    auxiliary.Callsign = null;
                    unit.PilotId = auxiliary.Id;
                    units.Add(unit);
                    pilots.Add(auxiliary);
                    detachments.Add(new BarracksDetachment { Barracks = parent.Id, Unit = unit.Id, Pilot = auxiliary.Id });
                }
            }
            track.Detachments = detachments.ToArray();
            selection = selection.Concat(detachments.Select(group => group.Unit)).ToArray();
            project.SetRoster(units.ToArray(), pilots.ToArray());
            return null;
        }

        private void DemobilizeBarracks(CampaignMonthContext project, ContractTrack track, WorkshopBattleDamage[] battle)
        {
            if (track.Detachments.Length == 0) return;
            var state = project.Snapshot();
            var temporaryUnits = track.Detachments.Select(group => group.Unit).ToHashSet();
            var temporaryPilots = track.Detachments.Select(group => group.Pilot).ToHashSet();
            var lost = new HashSet<Guid>();
            var penalized = new HashSet<Guid>();
            foreach (var group in track.Detachments.GroupBy(group => group.Barracks))
            {
                var deployed = group.Select(member => member.Unit).Append(group.Key).ToHashSet();
                int casualties = battle.Count(row => deployed.Contains(row.UnitId) && row.Destroyed);
                if (casualties == 3)
                {
                    lost.Add(group.Key);
                    project.Record($"barracks-lost/{group.Key:N}", "All three detachments destroyed · barracks lost", track.Id);
                }
                else if (casualties == 2)
                {
                    penalized.Add(group.Key);
                    project.Record($"barracks-level/{group.Key:N}", "Two detachments destroyed · barracks Skill worsens by one", track.Id);
                }
            }
            var survivors = state.Units.Where(unit => !temporaryUnits.Contains(unit.Id) && !lost.Contains(unit.Id)).ToArray();
            project.SetRoster(survivors, state.Pilots.Where(pilot => !temporaryPilots.Contains(pilot.Id)).ToArray());
            project.ApplyModule(workshop.ClearDetachments(temporaryUnits, lost, penalized));
        }
    }
}
