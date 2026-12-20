using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Threading;

namespace AlphaStrike.Battlefield
{
    public enum AutomatedBattleStatus { Running, Paused, Completed, Terminated, Stalled, MoveLimit, Faulted }

    public sealed class AutomatedBattleResult
    {
        public uint Seed { get; internal set; }
        public string Mission { get; internal set; }
        public Team? Attacker { get; internal set; }
        public AiDifficulty AlliedDifficulty { get; internal set; }
        public AiDifficulty EnemyDifficulty { get; internal set; }
        public AutomatedBattleStatus Status { get; internal set; }
        public BattleConclusion Conclusion { get; internal set; }
        public int Turns { get; internal set; }
        public int AlliedVp { get; internal set; }
        public int EnemyVp { get; internal set; }
        public int AlliedLost { get; internal set; }
        public int EnemyLost { get; internal set; }
        public int AlliedExtracted { get; internal set; }
        public int EnemyExtracted { get; internal set; }
        public long AlliedSurvivingPv { get; internal set; }
        public long EnemySurvivingPv { get; internal set; }
        public int AlliedObjectives { get; internal set; }
        public int EnemyObjectives { get; internal set; }
        public int Steps { get; internal set; }
        public int RejectedCommands { get; internal set; }
        public int IneffectiveRounds { get; internal set; }
        public int Reversals { get; internal set; }
        public ulong StateFingerprint { get; internal set; }
        public string Detail { get; internal set; }
    }

    public sealed partial class AutomatedBattle
    {
        private sealed class Policy
        {
            internal readonly MovementUtilityAi Movement;
            internal readonly CombatUtilityAi Combat;
            internal readonly CombinedArmsAi Support;
            internal readonly MissionCoordinator Objectives;
            internal readonly HashSet<UnitState> Tag = new(), Supplemental = new();
            internal int Round;

            internal Policy(BattleTurn turn, Team side, AiDifficulty difficulty, Func<UnitState, MovementPersonality> personality,
                Func<UnitState, MissionGroup?> groups, MovementAiWeights movement, CombatAiWeights combat, HeatRiskWeights heat,
                CombinedArmsWeights special, MissionAiWeights mission)
            {
                Movement = new MovementUtilityAi(movement, heat, special, difficulty);
                Combat = new CombatUtilityAi(combat, heat, special, difficulty);
                Support = new CombinedArmsAi(special, difficulty);
                if (turn.Mission != null) Objectives = new MissionCoordinator(turn, side, mission, personality, groups, difficulty: difficulty);
            }

            internal void Prepare(int round)
            {
                if (Round == round) return;
                Round = round;
                Tag.Clear(); Supplemental.Clear();
            }
        }

        private readonly struct UnitEntry
        {
            internal readonly UnitState Unit;
            internal readonly long Pv;
            internal UnitEntry(UnitState unit)
            {
                Unit = unit;
                Pv = unit.Definition.Profile is { Pv: > 0 } profile ? CombatPointValue.Adjust(profile.Pv, profile.Skill) : 0;
            }
        }

        private readonly Policy[] policies;
        private readonly List<UnitEntry> units = new();
        private readonly HashSet<UnitState> registered = new();
        private readonly Dictionary<UnitState, (Hex Origin, int Turn)> lastMoves = new();
        private Func<UnitState, MovementPersonality> personality;
        private Func<UnitState, MovementUtilityAi.Order, bool> presentMovement;
        private readonly uint seed;
        private readonly AiDifficulty alliedDifficulty, enemyDifficulty;
        private readonly int maxRounds, maxSteps;
        private int control;
        private int steps, rejected, inefficient, streak, repeats, reversals;
        private ulong previous, beforePrevious;
        private string detail;
        private volatile AutomatedBattleStatus terminal;

        public BattleTurn Turn { get; }
        public AiPerformance Performance { get; } = new();
        public int Steps => steps;
        public AutomatedBattleStatus Status => terminal != AutomatedBattleStatus.Running ? terminal : Volatile.Read(ref control) switch
        {
            1 => AutomatedBattleStatus.Paused,
            2 => AutomatedBattleStatus.Terminated,
            _ => AutomatedBattleStatus.Running
        };
        public bool Diagnostics { get; set; }
        public event Action<string> Decision;

        public AutomatedBattle(BattleTurn turn, uint seed, AiDifficulty allied = AiDifficulty.Normal,
            AiDifficulty enemy = AiDifficulty.Normal, int maxRounds = 30, int maxSteps = 30000,
            Func<UnitState, MovementPersonality> personality = null, Func<UnitState, MissionGroup?> groups = null,
            Func<UnitState, MovementUtilityAi.Order, bool> presentMovement = null,
            MovementAiWeights movement = null, CombatAiWeights combat = null, HeatRiskWeights heat = null,
            CombinedArmsWeights special = null, MissionAiWeights mission = null)
        {
            Turn = turn ?? throw new ArgumentNullException(nameof(turn));
            this.seed = seed; alliedDifficulty = allied; enemyDifficulty = enemy;
            this.maxRounds = Math.Clamp(maxRounds, 1, 500);
            this.maxSteps = Math.Clamp(maxSteps, 1, 1000000);
            this.personality = personality ?? (_ => MovementPersonality.Balanced);
            this.presentMovement = presentMovement;
            policies = new[]
            {
                new Policy(turn, Team.Allied, allied, this.personality, groups, movement, combat, heat, special, mission),
                new Policy(turn, Team.Enemy, enemy, this.personality, groups, movement, combat, heat, special, mission)
            };
            foreach (var unit in turn.Roster.AllUnits) Register(unit);
            if (turn.Mission != null) turn.Mission.Arrived += Register;
            previous = Fingerprint();
            Performance.SampleHeap();
        }

        public void ReconnectCheckpoint(Func<UnitState, MovementPersonality> pilotPersonality,
            Func<UnitState, MissionGroup?> groups, Func<UnitState, MovementUtilityAi.Order, bool> movement)
        {
            personality = pilotPersonality ?? (_ => MovementPersonality.Balanced);
            presentMovement = movement;
            foreach (var policy in policies) policy.Objectives?.ReconnectCheckpoint(personality, groups);
            if (Turn.Mission != null) Turn.Mission.Arrived += Register;
        }

        public void Pause() => Interlocked.CompareExchange(ref control, 1, 0);
        public void Resume() => Interlocked.CompareExchange(ref control, 0, 1);
        public void Terminate() => Interlocked.Exchange(ref control, 2);

        public bool Step()
        {
            if (Status != AutomatedBattleStatus.Running) return false;
            if (Turn.Conclusion != BattleConclusion.Ongoing)
            {
                terminal = AutomatedBattleStatus.Completed;
                return false;
            }
            if (++steps > maxSteps || Turn.Mission == null && Turn.Number > maxRounds)
            {
                terminal = AutomatedBattleStatus.MoveLimit;
                detail = "The configured battle limit was reached.";
                return false;
            }

            int round = Turn.Number;
            using (AiProfile.Use(Performance))
            using (AiProfile.Measure(AiOperation.Step))
            {
                try
                {
                    repeats = Advance() ? 0 : repeats + 1;
                    if (repeats > 1)
                    {
                        terminal = AutomatedBattleStatus.Stalled;
                        detail = $"No legal progress in {Turn.Phase}, turn {Turn.Number}.";
                    }
                }
                catch (InvalidOperationException error)
                {
                    terminal = AutomatedBattleStatus.Faulted;
                    detail = error.Message;
                }
            }
            if (round != Turn.Number) CheckRound();
            if ((steps & 127) == 0) Performance.SampleHeap();
            if (Turn.Conclusion != BattleConclusion.Ongoing) terminal = AutomatedBattleStatus.Completed;
            return Status == AutomatedBattleStatus.Running;
        }

        private void Register(UnitState unit)
        {
            if (registered.Add(unit)) units.Add(new UnitEntry(unit));
        }

        private void CheckRound()
        {
            ulong state = Fingerprint();
            bool ineffective = state == previous || state == beforePrevious;
            streak = ineffective ? streak + 1 : 0;
            if (ineffective) inefficient++;
            if (Turn.Mission == null && streak >= 6)
            {
                terminal = AutomatedBattleStatus.Stalled;
                detail = "Six consecutive ineffective skirmish rounds.";
            }
            beforePrevious = previous;
            previous = state;
        }

        public AutomatedBattleResult Result()
        {
            Performance.SampleHeap();
            var retained = new long[2];
            var lost = new int[2];
            var extracted = new int[2];
            var objectiveCounts = new int[2];
            foreach (var entry in units)
            {
                int side = (int)entry.Unit.Team;
                if (entry.Unit.IsDestroyed) lost[side]++;
                else retained[side] += entry.Pv;
            }
            if (Turn.Mission is { } mission)
            {
                foreach (var result in mission.Results)
                {
                    if (result.Departure == MissionDeparture.Extracted) extracted[(int)result.Unit.Team]++;
                    if (result.Departure == MissionDeparture.Captured) retained[(int)result.Unit.Team] -= result.StartingPv;
                }
                foreach (var side in new[] { Team.Allied, Team.Enemy })
                    objectiveCounts[(int)side] = mission.CompletedObjectives(side);
            }
            return new AutomatedBattleResult
            {
                Seed = seed, Mission = Turn.Mission?.Definition.Title ?? "Skirmish", Attacker = Turn.Mission?.Definition.Attacker,
                AlliedDifficulty = alliedDifficulty, EnemyDifficulty = enemyDifficulty, Status = Status,
                Conclusion = Turn.Conclusion, Turns = Turn.Phase == TurnPhase.Initiative && Turn.Number > 1 ? Turn.Number - 1 : Turn.Number,
                AlliedVp = Turn.Mission?.Score(Team.Allied) ?? 0, EnemyVp = Turn.Mission?.Score(Team.Enemy) ?? 0,
                AlliedLost = lost[0], EnemyLost = lost[1], AlliedSurvivingPv = retained[0], EnemySurvivingPv = retained[1],
                AlliedExtracted = extracted[0], EnemyExtracted = extracted[1], AlliedObjectives = objectiveCounts[0],
                EnemyObjectives = objectiveCounts[1], Steps = steps, RejectedCommands = rejected, IneffectiveRounds = inefficient,
                Reversals = reversals, StateFingerprint = Fingerprint(), Detail = detail
            };
        }

        private ulong Fingerprint()
        {
            ulong hash = 14695981039346656037ul;
            foreach (var entry in units)
            {
                var unit = entry.Unit;
                Add((int)unit.Team); Add(unit.Position.Q); Add(unit.Position.R); Add((int)unit.Facing);
                Add(unit.Readout.Armor); Add(unit.Readout.Structure); Add((int)unit.Readout.Heat); Add(unit.IsDestroyed ? 1 : 0);
                Add(unit.Withdrawn ? 1 : 0); Add(unit.Carrier != null ? 1 : 0); Add(unit.Altitude ?? int.MinValue);
                Add(unit.BridgeDeckLevel ?? int.MinValue); Add(Turn.Mission?.CargoOn(unit) ?? 0);
            }
            if (Turn.Mission != null)
            {
                Add(Turn.Mission.Score(Team.Allied)); Add(Turn.Mission.Score(Team.Enemy));
                Add(Turn.Mission.ExtractedCargo(Team.Allied)); Add(Turn.Mission.ExtractedCargo(Team.Enemy));
            }
            return hash;
            void Add(int value) => hash = unchecked((hash ^ (uint)value) * 1099511628211ul);
        }
    }
}
