using System;
using System.Collections.Generic;
using System.Linq;

namespace AlphaStrike.Battlefield
{
    public sealed class StrategicTrackContribution
    {
        public string Track, Invasion;
        public int Month, Advantage;
        public long PermanentLoss;
    }

    public sealed partial class StrategicSimulationState
    {
        public List<StrategicTrackContribution> Tracks = new();
    }

    public sealed partial class StrategicSimulation
    {
        public bool SettleTrack(string track, string invasion, bool alliesAttack, int outcome, long opposingLoss)
        {
            if (string.IsNullOrWhiteSpace(track) || outcome is < -1 or > 1 || opposingLoss < 0)
                throw new ArgumentException("Invalid strategic track result.");
            if (State.Tracks.Any(receipt => receipt.Track == track)) return false;
            var operation = State.Invasions.FirstOrDefault(candidate => candidate.Id == invasion);
            if (operation == null || !Live(operation)) return false;
            var defense = worlds[operation.Target];
            long loss = Math.Min(opposingLoss, alliesAttack ? defense.Garrison : operation.Force);
            if (alliesAttack) AllocateLoss(ref defense.Militia, ref defense.Regular, loss);
            else AllocateLoss(ref operation.Militia, ref operation.Regular, loss);
            State.LostPv += loss;
            int advantage = alliesAttack ? outcome : -outcome;
            State.Tracks.Add(new StrategicTrackContribution
            {
                Track = track, Invasion = invasion, Month = State.Month, Advantage = advantage, PermanentLoss = loss
            });
            Publish("track", operation.Target, "Campaign track affected the invasion",
                $"{track}: attack modifier {advantage:+0;-0;0}, permanent enemy loss {loss} PV.");
            CheckConservation();
            return true;
        }

        partial void ReadMissionModifier(StrategicInvasion operation, ref int modifier)
        {
            // Tactical tracks take place between strategic resolutions; score them at the next monthly tick.
            int elapsed = CampaignCalendar.Add(State.Month, -1);
            modifier = Math.Clamp(State.Tracks.Where(track => track.Invasion == operation.Id && track.Month == elapsed)
                .Sum(track => track.Advantage), -1, 1);
        }
    }
}
