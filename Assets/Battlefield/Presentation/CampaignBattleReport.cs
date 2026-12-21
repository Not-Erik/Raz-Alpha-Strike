using System;
using System.Linq;

namespace AlphaStrike.Battlefield
{
    internal sealed class CampaignSalvageCandidate
    {
        public string Variant, Name;
        public Team Side;
        public MissionDeparture Departure;
        public TacticalLoss Cause;
        public int Slot, PrintedPv;
        public Guid? OwnedUnit;
        public CampaignUnitCondition Condition;
    }

    internal sealed class CampaignBattleCasualty
    {
        public Guid Unit, Pilot;
        public string Name;
        public bool Deployed, Crippled, Stunned;
        public int EdgeSpent;
        public MissionDeparture Departure;
        public TacticalLoss Cause;
        public CampaignUnitCondition Condition;
    }

    internal sealed class CampaignBattleReport
    {
        public string Track;
        public uint Seed;
        public int Turns, Objectives, TotalObjectives, EnemyObjectives, Vp, EnemyVp;
        public long OpposingPermanentPv;
        public BattleConclusion Conclusion;
        public string[] Scoring;
        public CampaignBattleCasualty[] Roster;
        public CampaignSalvageCandidate[] Salvage;

        internal static CampaignBattleReport Capture(BattleTurn turn, string id, uint seed, Guid[] deployed, ArmyBattleForce allied)
        {
            if (turn.Conclusion == BattleConclusion.Ongoing || turn.Mission == null || deployed.Length != allied.Units.Count)
                throw new InvalidOperationException("Only a concluded campaign mission can be reported.");
            var mission = turn.Mission;
            var final = mission.FinalObjectives().ToArray();
            var records = mission.Results.Where(row => row.Unit.Team == Team.Allied).ToDictionary(row => row.Unit.Pilot.Id);
            var roster = new CampaignBattleCasualty[deployed.Length];
            for (int i = 0; i < roster.Length; i++)
            {
                var definition = allied.Units[i];
                var pilot = allied.Pilots[i];
                records.TryGetValue(pilot.Id, out var outcome);
                var unit = outcome?.Unit;
                roster[i] = new CampaignBattleCasualty
                {
                    Unit = deployed[i], Pilot = pilot.Id, Name = definition.DisplayName, Deployed = unit != null,
                    Condition = unit?.TrackCondition() ?? definition.CampaignCondition ?? default,
                    EdgeSpent = unit == null ? 0 : Math.Max(0, (allied.CampaignEdge?.Remaining(pilot.Id) ?? 0) - turn.CampaignEdgeRemaining(unit)),
                    Crippled = outcome?.Crippled == true, Stunned = unit?.SufferedCrewStun == true,
                    Departure = outcome?.Departure ?? MissionDeparture.None, Cause = unit?.LossCause ?? TacticalLoss.None
                };
            }
            var salvage = mission.Results.Where(row => row.SalvageCandidate && !row.Unit.Definition.Profile.IsInfantry)
                .Select(row => new CampaignSalvageCandidate
                {
                    Variant = row.Unit.Definition.Id, Name = row.Unit.Definition.DisplayName, PrintedPv = row.Unit.Definition.Profile.Pv,
                    Side = row.Unit.Team, Slot = row.Unit.DeploymentSlot, Departure = row.Departure,
                    OwnedUnit = row.Unit.Team == Team.Allied && (uint)row.Unit.DeploymentSlot < deployed.Length
                        ? deployed[row.Unit.DeploymentSlot] : null,
                    Cause = row.Unit.LossCause, Condition = row.Unit.TrackCondition()
                }).ToArray();
            return new CampaignBattleReport
            {
                Track = id, Seed = seed, Conclusion = turn.Conclusion, Turns = turn.Number, Roster = roster, Salvage = salvage,
                OpposingPermanentPv = mission.Results.Where(row => row.Unit.Team == Team.Enemy &&
                    row.Departure == MissionDeparture.Destroyed && (row.Unit.Definition.Profile.IsInfantry ||
                        CampaignMaintenanceRules.CatastrophicLoss(row.Unit.Definition.Profile, row.Unit.LossCause == TacticalLoss.Crash,
                            row.Unit.LossCause == TacticalLoss.Ammunition))).Sum(row => (long)row.Unit.Definition.Profile.Pv),
                Vp = mission.Score(Team.Allied), EnemyVp = mission.Score(Team.Enemy),
                Objectives = final.Count(row => row.Side == Team.Allied && row.Status == ObjectiveStatus.Complete),
                TotalObjectives = final.Count(row => row.Side == Team.Allied),
                EnemyObjectives = final.Count(row => row.Side == Team.Enemy && row.Status == ObjectiveStatus.Complete),
                Scoring = final.Select(row => $"{row.Side} · {row.Label} · {row.Status} · {row.Score} VP").ToArray()
            };
        }

        internal CampaignTrackResult ForSettlement(CampaignState before, CampaignState projected = null, long allocation = 0, Guid? mvp = null)
        {
            var personnel = CampaignPersonnel.Read(before);
            var survivors = projected == null ? personnel : CampaignPersonnel.Read(projected);
            var detachments = CampaignContracts.AgreementForTrack(before, Track)?.Tracks.First(track => track.Id == Track)
                .Detachments.Select(group => group.Pilot).ToHashSet();
            bool Permanent(Guid pilot) => detachments?.Contains(pilot) != true && personnel.Find(pilot)?.Temporary != true;
            int halfShares = Roster.Where(row => row.Deployed && Permanent(row.Pilot))
                .Sum(row => personnel.Find(row.Pilot)?.IsBattleArmor == true ? 1 : 2);
            return new CampaignTrackResult
            {
                Track = Track, Objectives = Objectives, TotalObjectives = TotalObjectives, EnemyObjectives = EnemyObjectives,
                Vp = Vp, EnemyVp = EnemyVp, Salvage = Salvage, OpposingPermanentPv = OpposingPermanentPv,
                Personnel = new CampaignPersonnelResult
                {
                    Mvp = mvp, Allocation = allocation,
                    Pilots = Roster.Where(row => row.Deployed).Select(row =>
                    {
                        var record = personnel.Find(row.Pilot);
                        long award = allocation > 0 && Permanent(row.Pilot) && survivors.Find(row.Pilot)?.Dead != true &&
                            row.Departure != MissionDeparture.Captured
                            ? CampaignPersonnelRules.CombatShare(allocation, halfShares, record?.IsBattleArmor == true) : 0;
                        if (row.Pilot == mvp) award += CampaignPersonnelRules.MvpBonus;
                        return new CampaignTrackPilot { UnitId = row.Unit, PilotId = row.Pilot, Allocate = new CampaignInvestment(award, 0, 0),
                            Destroyed = row.Departure == MissionDeparture.Destroyed, KilledCritical = row.Cause == TacticalLoss.CrewKilled,
                            Captured = row.Departure == MissionDeparture.Captured, Stunned = row.Stunned };
                    }).ToArray()
                },
                Equipment = Roster.Select(row => new WorkshopBattleDamage
                {
                    UnitId = row.Unit, Armor = row.Condition.Armor, Structure = row.Condition.Structure,
                    Engine = row.Condition.Engine, FireControl = row.Condition.FireControl, Movement = row.Condition.Movement,
                    Weapon = row.Condition.Weapon, Motive = row.Condition.Motive, Tactical = row.Deployed ? row.Condition : null,
                    Participated = row.Deployed, Crippled = row.Crippled, Destroyed = row.Departure == MissionDeparture.Destroyed,
                    Captured = row.Departure == MissionDeparture.Captured, Crash = row.Cause == TacticalLoss.Crash,
                    AmmoOrFuel = row.Cause == TacticalLoss.Ammunition,
                    AutomaticRecovery = row.Cause is TacticalLoss.CriticalDestroyed or TacticalLoss.CrewKilled
                }).ToArray()
            };
        }
    }
}
