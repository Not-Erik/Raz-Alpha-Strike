using System;
using System.Collections.Generic;
using System.Linq;

namespace AlphaStrike.Battlefield
{
    public enum MissionDeparture { None, Destroyed, Withdrawn, ForcedWithdrawal, Extracted, Captured }

    public sealed class MissionUnitResult
    {
        public UnitState Unit { get; }
        public long StartingPv { get; }
        public bool StartingDeployment { get; }
        public bool Crippled { get; internal set; }
        public MissionDeparture Departure { get; internal set; }
        public bool SalvageCandidate => Departure is MissionDeparture.Destroyed or MissionDeparture.Captured ||
            Crippled && Departure == MissionDeparture.None;
        internal MissionUnitResult(UnitState unit, bool starting)
        {
            Unit = unit;
            StartingPv = unit.Definition.Profile is { Pv: > 0 } profile ? CombatPointValue.Adjust(profile.Pv, profile.Skill) : 0;
            StartingDeployment = starting;
        }
    }

    public readonly struct MissionObjectiveView
    {
        public readonly string Id, Label;
        public readonly Team Side;
        public readonly int Progress, Required, Score;
        public readonly ObjectiveStatus Status;

        internal MissionObjectiveView(MissionObjective objective, int progress, int required, int score, ObjectiveStatus status)
        { Id = objective.Id; Label = objective.Name; Side = objective.Side; Progress = progress; Required = required; Score = score; Status = status; }
    }

    public sealed partial class MissionBattle
    {
        private sealed class Progress
        {
            internal MissionObjective Rule;
            internal int Current, Required, Streak, Awards;
            internal ObjectiveStatus Status;
        }

        private sealed class Shipment
        {
            internal MissionSite Origin;
            internal Hex Position;
            internal UnitState Carrier;
            internal Team? Delivered;
            internal UnitState DeliveredBy;
            internal readonly HashSet<Team> Recovered = new();
            internal readonly HashSet<UnitState> RecoveredBy = new();
        }

        private sealed class PendingScan
        {
            internal UnitState Scanner, Target;
            internal MissionSite Site;
            internal int Start;
            internal bool Probe;
        }

        private readonly BattleTurn battle;
        private readonly BattlefieldMap map;
        private readonly Progress[] objectives;
        private readonly List<MissionUnitResult> results = new();
        private readonly Dictionary<UnitState, MissionUnitResult> units = new();
        private readonly List<Shipment> cargo = new();
        private readonly List<PendingScan> scans = new();
        private readonly HashSet<(Team, UnitState)> scannedUnits = new();
        private readonly HashSet<(Team, MissionSite)> revealed = new();
        private readonly HashSet<UnitState> attacked = new(), attackedTargets = new();
        private readonly UnitState[] commanders = new UnitState[2];
        private readonly Dictionary<(string, UnitState), int> engagement = new();
        private readonly Dictionary<(string, UnitState), int> lastQualified = new();
        private readonly HashSet<(string, UnitState)> reached = new();
        private readonly List<(UnitDefinition Definition, Team Team, HexDirection Facing, BattlePilot Pilot,
            MissionDeployment Deployment, bool Commander, Action<UnitState> Placed, IReadOnlyList<Hex> Cells, UnitReadout? Readout, int Slot, MissionGroup? Group)> reserves = new();
        private readonly (IReadOnlyList<UnitState> Slots, int Commander, IReadOnlyList<int> Deputies,
            IReadOnlyList<CommandAbility> Abilities, int TotalSkill)[] commandAssignments = new (IReadOnlyList<UnitState>, int,
                IReadOnlyList<int>, IReadOnlyList<CommandAbility>, int)[2];
        private readonly int[] score = new int[2], completed = new int[2];
        private readonly IReadOnlyList<MissionSite> sites;
        private readonly IReadOnlyList<MissionUnitResult> resultView;

        public MissionDefinition Definition { get; }
        public IReadOnlyList<MissionUnitResult> Results => resultView;
        public int ExtractedCargo(Team side) => cargo.Count(item => item.Delivered == side);
        public IEnumerable<(Hex Hex, int Components)> GroundCargo() => cargo
            .Where(item => item.Carrier == null && item.Delivered == null).GroupBy(item => item.Position)
            .Select(group => (group.Key, group.Count()));
        public int Score(Team side) => score[(int)side];
        public UnitState Commander(Team side) => commanders[(int)side];
        public bool HasReserves(Team side) => reserves.Any(entry => entry.Team == side);
        public event Action<UnitState> Arrived;
        public event Action<UnitState> ScanStarted;

        internal MissionBattle(BattleTurn battle, MissionDefinition definition, IReadOnlyList<MissionSite> sites)
        {
            this.battle = battle;
            Definition = definition;
            map = battle.Roster.Map;
            this.sites = Array.AsReadOnly(sites.ToArray());
            if (sites.Any(site => site == null || !map.Contains(site.Hex)) || sites.Select(site => site.Id).Distinct().Count() != sites.Count)
                throw new ArgumentException("Mission sites must have unique IDs on the map.");
            foreach (var rule in definition.Objectives)
                if (rule.Kind is ObjectiveKind.DestroyAsset or ObjectiveKind.ProtectAsset &&
                    (rule.Site == null || !Sites(rule.Site).Any(site => site.Structure != null)))
                    throw new ArgumentException($"Objective {rule.Id} needs a structure.");
            objectives = definition.Objectives.Select(rule => new Progress { Rule = rule, Required = rule.Required }).ToArray();
            foreach (var site in sites)
                for (int i = 0; i < site.Components; i++) cargo.Add(new Shipment { Origin = site, Position = site.Hex });
            resultView = results.AsReadOnly();
            foreach (var unit in battle.Roster.AllUnits) Register(unit, true);
            Reconnect();
        }

        internal void Reconnect()
        {
            battle.AttackResolved += RecordAttack;
            battle.UnitDestroyed += unit => RecordDeparture(unit, MissionDeparture.Destroyed);
        }

        public IEnumerable<MissionObjectiveView> VisibleObjectives(Team viewer)
        {
            foreach (var entry in objectives)
            {
                var rule = entry.Rule;
                if (rule.Side != viewer || rule.Hidden && !Sites(rule.Site).Any(site => revealed.Contains((viewer, site)))) continue;
                yield return new MissionObjectiveView(rule, entry.Current, entry.Required, entry.Awards * rule.Vp, entry.Status);
            }
        }

        public IEnumerable<MissionObjectiveView> FinalObjectives() => battle.Conclusion == BattleConclusion.Ongoing
            ? Enumerable.Empty<MissionObjectiveView>() : objectives.Select(entry =>
                new MissionObjectiveView(entry.Rule, entry.Current, entry.Required, entry.Awards * entry.Rule.Vp, entry.Status));

        public IEnumerable<MissionSite> VisibleSites(Team viewer) => sites.Where(site => !site.Hidden ||
            viewer == Definition.Defender || revealed.Contains((viewer, site)));

        internal bool ProtectStructure(BattlefieldBuilding building) => Definition.Kind == MissionKind.ObjectiveRaid &&
            sites.Any(site => site.Cargo && site.Structure == building);

        public bool SelectCommander(UnitState unit)
        {
            if (battle.Number != 1 || battle.Phase != TurnPhase.Initiative || unit == null ||
                !units.ContainsKey(unit) || commanders[(int)unit.Team] != null) return false;
            commanders[(int)unit.Team] = unit;
            return true;
        }

        public bool Queue(UnitDefinition definition, Team team, HexDirection facing, BattlePilot pilot,
            MissionDeployment deployment, bool commander = false, Action<UnitState> placed = null,
            IReadOnlyList<Hex> cells = null, UnitReadout? readout = null, int slot = -1, MissionGroup? group = null)
        {
            if (battle.Number != 1 || battle.Phase != TurnPhase.Initiative || deployment.Turn < 1 ||
                deployment.Turn > Definition.TurnLimit || deployment.ZoneDepth < 1 ||
                definition?.Profile?.SupportsGroundBattle != true) return false;
            reserves.Add((definition, team, facing, pilot, deployment, commander, placed, cells, readout, slot, group));
            return true;
        }

        internal void Deploy(bool standstill)
        {
            for (int index = 0; index < reserves.Count;)
            {
                var order = reserves[index];
                if (order.Deployment.Turn > battle.Number || order.Deployment.Standstill != standstill)
                { index++; continue; }
                UnitState unit = null;
                foreach (var hex in order.Cells ?? MissionBoard.DeploymentCells(map, Definition, order.Team, order.Deployment, sites))
                    if (map.Contains(hex) && map.BuildingAt(hex) == null && battle.Roster.TryPlace(order.Definition, order.Team, hex, order.Facing,
                        out unit, snapshot: order.Readout, pilot: order.Pilot)) break;
                if (unit == null) { index++; continue; }
                reserves.RemoveAt(index);
                Register(unit, order.Deployment.StartingForce);
                if (standstill)
                    unit.ApplyMove(unit.Position, unit.Facing, MovementMode.Standstill);
                if (order.Commander && commanders[(int)order.Team] == null) commanders[(int)order.Team] = unit;
                unit.DeploymentSlot = order.Slot;
                unit.DeploymentGroup = order.Group;
                if (order.Slot >= 0 && commandAssignments[(int)order.Team].Slots is UnitState[] slots)
                    slots[order.Slot] = unit;
                order.Placed?.Invoke(unit);
                battle.MissionLog($"{order.Team} deploys {unit.Definition.DisplayName} at {unit.Position.ToOffset()}.");
                Arrived?.Invoke(unit);
            }
            RefreshCommand(Team.Allied);
            RefreshCommand(Team.Enemy);
        }

        public void RegisterStarting(UnitState unit, bool commander)
        {
            if (battle.Phase != TurnPhase.Initiative || battle.Number != 1 || !battle.Roster.Owns(unit))
                throw new InvalidOperationException("Starting units must be placed before turn one.");
            if (!units.ContainsKey(unit)) Register(unit, true);
            if (commander) SelectCommander(unit);
        }

        public void SetCommandAssignment(Team side, IReadOnlyList<UnitState> slots, int commander, IReadOnlyList<int> deputies,
            IReadOnlyList<CommandAbility> abilities, int totalSkill)
        {
            commandAssignments[(int)side] = (slots, commander, deputies, abilities, totalSkill);
            RefreshCommand(side);
        }

        private void RefreshCommand(Team side)
        {
            var (slots, commander, deputies, abilities, totalSkill) = commandAssignments[(int)side];
            if (slots == null || slots[commander] == null) return;
            battle.ConfigureMissionCommand(side, slots[commander], deputies.Select(slot => slots[slot]).Where(unit => unit != null),
                abilities, totalSkill, slots.Count);
        }

        public static IEnumerable<Hex> DeploymentCells(BattlefieldMap map, MissionDeployment deployment)
        {
            bool columns = deployment.Edge is HomeEdge.LowColumn or HomeEdge.HighColumn;
            int across = columns ? map.Height : map.Width;
            int depthLimit = columns ? map.Width : map.Height;
            for (int depth = 0; depth < Math.Min(deployment.ZoneDepth, depthLimit); depth++)
            for (int offset = 0; offset < across; offset++)
            {
                int acrossIndex = across / 2 + (offset % 2 == 0 ? offset / 2 : -(offset + 1) / 2);
                int at = deployment.Edge is HomeEdge.HighRow or HomeEdge.HighColumn ? depthLimit - 1 - depth : depth;
                yield return columns ? Hex.FromOffset(at, acrossIndex) : Hex.FromOffset(acrossIndex, at);
            }
        }

        private void Register(UnitState unit, bool starting)
        {
            var result = new MissionUnitResult(unit, starting);
            results.Add(result);
            units.Add(unit, result);
        }

        internal void RecordDeparture(UnitState unit, MissionDeparture kind)
        {
            if (!units.TryGetValue(unit, out var result) || result.Departure != MissionDeparture.None) return;
            result.Crippled |= BattleTurn.Crippled(unit);
            result.Departure = kind;
            TacticalChanged();
            foreach (var item in cargo)
            {
                if (item.Carrier != unit) continue;
                item.Carrier = null;
                item.Position = unit.Position;
                if (kind == MissionDeparture.Extracted) { item.Delivered = unit.Team; item.DeliveredBy = unit; }
                battle.MissionLog(kind == MissionDeparture.Extracted
                    ? $"{unit.Team} extracted a cargo component." : $"Cargo dropped at {unit.Position.ToOffset()}.");
            }
        }

        private void RecordAttack(AttackResult result)
        {
            if (result.Declaration.Target == null) return;
            attacked.Add(result.Declaration.Attacker);
            attackedTargets.Add(result.Declaration.Target);
        }

        public bool CanScan(UnitState scanner, UnitState target) => target != null && CanStartScan(scanner) &&
            target.Team != scanner.Team && !scannedUnits.Contains((scanner.Team, target)) &&
            ScanContact(scanner, target, null, out _);

        public bool CanScan(UnitState scanner, Hex hex) => CanStartScan(scanner) && sites.Any(site =>
            site.Hex.Equals(hex) && !revealed.Contains((scanner.Team, site)) && ScanContact(scanner, null, site, out _));

        public bool AnyScan(UnitState scanner) => CanStartScan(scanner) &&
            (battle.Roster.Units.Any(unit => CanScan(scanner, unit)) || sites.Any(site => CanScan(scanner, site.Hex)));

        private bool CanStartScan(UnitState unit) => unit != null && battle.CanUseSupplemental(unit) &&
            battle.Number < Definition.TurnLimit && unit.MovementAttackIntent == PhysicalAttackIntent.None &&
            !battle.HasDeclaredPhysical(unit) && scans.All(scan => scan.Scanner != unit) &&
            objectives.Any(entry => entry.Rule.Side == unit.Team &&
                (entry.Rule.Kind == ObjectiveKind.Scan || entry.Rule.Hidden) && entry.Status == ObjectiveStatus.Pending);

        public bool StartScan(UnitState scanner, UnitState target)
        {
            if (!CanScan(scanner, target)) return false;
            return Start(scanner, target, null);
        }

        public bool StartScan(UnitState scanner, Hex hex)
        {
            if (!CanScan(scanner, hex)) return false;
            return Start(scanner, null, sites.First(site => site.Hex.Equals(hex)));
        }

        private bool Start(UnitState scanner, UnitState target, MissionSite site)
        {
            if (!ScanContact(scanner, target, site, out bool probe)) return false;
            scans.Add(new PendingScan { Scanner = scanner, Target = target, Site = site, Start = battle.Number, Probe = probe });
            ScanStarted?.Invoke(scanner);
            TacticalChanged();
            battle.MissionLog($"{scanner.Team} begins a scan; result due at End of turn {battle.Number + 1}.");
            return true;
        }

        private bool ScanContact(UnitState scanner, UnitState target, MissionSite site, out bool probe, bool projected = false)
        {
            probe = false;
            if (!scanner.CanAttack || !projected && !battle.Roster.Owns(scanner) || scanner.Movement == MovementMode.Sprint ||
                target != null && (target.IsDestroyed || target.Carrier != null || target.Withdrawn || !battle.Roster.Owns(target)) ||
                site?.Structure is { Collapsed: true }) return false;
            var point = target?.Position ?? site.Hex;
            var profile = scanner.Definition.Profile;
            int distance = scanner.Position.Distance(point);
            int range = TrackProbeRange(scanner);
            probe = range > 0 && distance <= range && ElectronicRules.CanExtendSensorRange(map, scanner, point);
            if (profile.IsInfantry && site != null && !scanner.Position.Equals(point)) return false;
            bool light = range == 4;
            if (probe && !light) return true;
            if (!probe && (distance > 2 || scanner.Readout.Received(CriticalKind.FireControl) > 0)) return false;
            var sight = CombatGeometry.Trace(map, scanner.Position, point, targetBuilding: site?.Structure != null,
                attackerProfile: profile, targetProfile: target?.Definition.Profile, targetPoint: target == null && site?.Structure == null,
                attackerAltitude: CombatGeometry.SightAltitude(map, scanner),
                targetAltitude: CombatGeometry.SightAltitude(map, target));
            return sight.BlockedBy == null && !sight.Underwater;
        }

        internal bool AllowsPhysical(UnitState unit) => !scans.Any(scan => scan.Scanner == unit && scan.Start == battle.Number);
        internal bool AllowsWeapons(UnitState unit)
        {
            foreach (var scan in scans)
                if (scan.Scanner == unit && scan.Start + 1 == battle.Number)
                    return scan.Probe && ScanContact(unit, scan.Target, scan.Site, out bool probe) && probe;
            return true;
        }

        public int CargoOn(UnitState unit)
        {
            if (unit == null) return 0;
            int count = 0;
            foreach (var item in cargo)
                if (item.Carrier == unit) count++;
            return count;
        }
        public bool CanLoad(UnitState unit, Hex hex)
            => CargoRecipient(unit, hex, out _) != null;

        private UnitState CargoRecipient(UnitState unit, Hex hex, out Shipment shipment)
        {
            shipment = null;
            if (unit == null || unit.Definition.Profile == null || unit.Airborne) return null;
            if (!Definition.AllowsCargo(unit.Team)) return null;
            foreach (var item in cargo)
            {
                if (item.Delivered != null || item.Carrier != null || item.Position.Distance(hex) > 1) continue;
                UnitState recipient = null;
                if (unit.Definition.Profile.IsMech && HasSpace(unit)) recipient = unit;
                else if (unit.Definition.Profile.IsInfantry)
                    recipient = battle.Roster.Units.FirstOrDefault(other => other.Team == unit.Team &&
                        other.Position.Distance(hex) <= 1 && HasSpace(other));
                else if (HasSpace(unit) && battle.Roster.Units.Any(helper => helper != unit && helper.Team == unit.Team &&
                    helper.Definition.Profile.IsInfantry && helper.CanAttack && !helper.Airborne &&
                    helper.Position.Distance(item.Position) <= 1 && helper.Position.Distance(hex) <= 1))
                    recipient = unit;
                if (recipient == null) continue;
                shipment = item;
                return recipient;
            }
            return null;

            bool HasSpace(UnitState carrier) => carrier.Definition.Profile is { IsInfantry: false } profile &&
                carrier.Carrier == null && !carrier.IsDestroyed && !carrier.Airborne &&
                CargoOn(carrier) < CargoCapacity(carrier.Definition);
        }

        internal static int CargoCapacity(UnitDefinition carrier) =>
            carrier.Profile is { IsInfantry: false } profile && (profile.IsVehicle || profile.IsMech)
                ? (int)Math.Max(profile.Size, Math.Floor(carrier.Transport.CargoTons / 3)) : 0;

        internal bool Load(UnitState unit)
        {
            var recipient = CargoRecipient(unit, unit.Position, out var item);
            if (recipient == null) return false;
            item.Carrier = recipient;
            item.Recovered.Add(unit.Team);
            item.RecoveredBy.Add(unit);
            TacticalChanged();
            battle.MissionLog($"{unit.Definition.DisplayName} loaded a cargo component onto {recipient.Definition.DisplayName}.");
            return true;
        }

        internal bool Unload(UnitState unit)
        {
            var item = cargo.FirstOrDefault(entry => entry.Carrier == unit);
            if (item == null || unit.Airborne) return false;
            item.Carrier = null;
            item.Position = unit.Position;
            bool delivered = sites.Any(site => site.Id == "delivery" && site.Hex.Equals(unit.Position));
            if (delivered) { item.Delivered = unit.Team; item.DeliveredBy = unit; }
            TacticalChanged();
            battle.MissionLog($"{unit.Definition.DisplayName} {(delivered ? "delivered" : "unloaded")} cargo at {unit.Position.ToOffset()}.");
            return true;
        }

        internal void RecordMovement(MovementPlan plan)
        {
            foreach (var entry in objectives)
            {
                var rule = entry.Rule;
                if (rule.Kind != ObjectiveKind.Reach || rule.AtDeadline || rule.ConsecutiveTurns > 1 || rule.Side != plan.Unit.Team ||
                    battle.Number < rule.FirstTurn || rule.Deadline > 0 && battle.Number > rule.Deadline) continue;
                foreach (var hex in plan.LockedPath)
                    if (Within(rule, hex)) { reached.Add((rule.Id, plan.Unit)); break; }
            }
        }

        internal void FinishScans()
        {
            for (int i = scans.Count - 1; i >= 0; i--)
            {
                var scan = scans[i];
                if (scan.Start >= battle.Number) continue;
                scans.RemoveAt(i);
                TacticalChanged();
                if (!ScanContact(scan.Scanner, scan.Target, scan.Site, out _))
                {
                    battle.MissionLog($"{scan.Scanner.Team} scan failed.");
                    continue;
                }
                if (scan.Target != null) scannedUnits.Add((scan.Scanner.Team, scan.Target));
                else revealed.Add((scan.Scanner.Team, scan.Site));
                battle.MissionLog($"{scan.Scanner.Team} completed a scan.");
            }
        }

        internal BattleConclusion FinishRound()
        {
            FinishScans();
            bool terminal = !HasForce(Team.Allied) && !HasForce(Team.Enemy);
            foreach (var entry in results)
                entry.Crippled |= BattleTurn.Crippled(entry.Unit);
            var ready = new List<Progress>();
            foreach (var entry in objectives)
            {
                var rule = entry.Rule;
                int deadline = rule.Deadline == 0 ? Definition.TurnLimit : rule.Deadline;
                if (entry.Status == ObjectiveStatus.Failed || entry.Status == ObjectiveStatus.Complete && !rule.Repeatable ||
                    battle.Number < rule.FirstTurn || battle.Number > deadline ||
                    rule.AtDeadline && battle.Number != deadline && !terminal || rule.Kind == ObjectiveKind.Deny) continue;
                (entry.Current, entry.Required) = Measure(entry.Rule);
                entry.Streak = entry.Current >= entry.Required ? entry.Streak + 1 : 0;
                if (entry.Streak >= (rule.Kind == ObjectiveKind.Engage ? 1 : rule.ConsecutiveTurns)) ready.Add(entry);
            }

            foreach (var race in ready.Where(entry => entry.Rule.Race != MissionRace.None).GroupBy(entry => entry.Rule.RaceGroup))
            {
                bool tie = race.Count() > 1;
                foreach (var entry in objectives.Where(entry => entry.Rule.RaceGroup == race.Key))
                {
                    if (race.Contains(entry) && (!tie || entry.Rule.Race == MissionRace.BothOnTie)) Award(entry);
                    else entry.Status = ObjectiveStatus.Failed;
                }
            }

            foreach (var entry in ready.Where(entry => entry.Rule.Race == MissionRace.None))
            {
                var rule = entry.Rule;
                if (rule.Dependency == null || objectives.Any(other => other.Rule.Id == rule.Dependency && other.Awards > 0))
                    Award(entry);
            }

            foreach (var entry in objectives.Where(entry => entry.Rule.Kind == ObjectiveKind.Deny &&
                (terminal || battle.Number == (entry.Rule.Deadline == 0 ? Definition.TurnLimit : entry.Rule.Deadline))))
            {
                if (Definition.Kind == MissionKind.Pursuit && entry.Rule.Id == "Aprevent")
                {
                    var starting = results.Where(item => item.StartingDeployment && item.Unit.Team == Definition.Defender).ToArray();
                    long total = starting.Sum(item => item.StartingPv);
                    long extracted = starting.Where(item => item.Departure == MissionDeparture.Extracted).Sum(item => item.StartingPv);
                    entry.Current = Display(extracted);
                    entry.Required = Display(Math.Max(1, (total * 75 + 99) / 100));
                    if (total > 0 && extracted < entry.Required) Award(entry);
                }
                else if (objectives.All(target => target.Rule.Id != entry.Rule.Alternative || target.Awards == 0)) Award(entry);
            }

            foreach (var entry in objectives)
                if (entry.Status == ObjectiveStatus.Pending && (terminal || battle.Number >=
                    (entry.Rule.Deadline == 0 ? Definition.TurnLimit : entry.Rule.Deadline)))
                    entry.Status = ObjectiveStatus.Failed;
            attacked.Clear();
            if (Definition.Duel)
            {
                bool allied = HasForce(Team.Allied), enemy = HasForce(Team.Enemy);
                if (!allied || !enemy) return allied ? BattleConclusion.AlliedVictory : enemy ? BattleConclusion.EnemyVictory : BattleConclusion.Draw;
            }
            if (battle.Number < Definition.TurnLimit && (HasForce(Team.Allied) || HasForce(Team.Enemy))) return BattleConclusion.Ongoing;
            if (Definition.Layout?.Victory == ScenarioVictory.Elimination) return BattleConclusion.Draw;
            if (score[0] == score[1]) return BattleConclusion.Draw;
            if (Definition.Layout?.Victory == ScenarioVictory.Points)
                return score[0] > score[1] ? BattleConclusion.AlliedVictory : BattleConclusion.EnemyVictory;
            return score[0] > score[1] && completed[0] > 0 ? BattleConclusion.AlliedVictory :
                score[1] > score[0] && completed[1] > 0 ? BattleConclusion.EnemyVictory : BattleConclusion.Draw;
        }

        private bool HasForce(Team side) => HasReserves(side) ||
            results.Any(item => item.Unit.Team == side && item.Departure == MissionDeparture.None && !item.Unit.IsDestroyed);

        private void Award(Progress entry)
        {
            int earned = (entry.Rule.Repeatable ? entry.Current / entry.Required : 1) - entry.Awards;
            if (earned <= 0) return;
            entry.Awards += earned;
            TacticalChanged();
            entry.Status = ObjectiveStatus.Complete;
            score[(int)entry.Rule.Side] += earned * entry.Rule.Vp;
            completed[(int)entry.Rule.Side] += earned;
            battle.MissionLog($"{entry.Rule.Side} completed an objective (+{earned * entry.Rule.Vp} VP).");
        }

        private (int, int) Measure(MissionObjective rule)
        {
            Team other = BattleTurn.Other(rule.Side);
            bool opposing = rule.CountsOpponents;
            var eligible = results.Where(entry => entry.Unit.Team == (opposing ? other : rule.Side) &&
                Includes(entry.Unit)).ToArray();
            bool byPv = rule.Measure is ObjectiveMeasure.StartingPvPercent or ObjectiveMeasure.SurvivingPvPercent;
            bool surviving = rule.Measure is ObjectiveMeasure.SurvivingCountPercent or ObjectiveMeasure.SurvivingPvPercent;
            long Weight(MissionUnitResult entry) => byPv ? entry.StartingPv : 1;
            long denominator = eligible.Where(entry => surviving ? InPlay(entry) : entry.StartingDeployment).Sum(Weight);
            // Percentage progress uses points actually credited to the force. Round up the requirement.
            int required = rule.Measure == ObjectiveMeasure.Count ? rule.Required : Display(Math.Max(1, rule.Required switch
            {
                33 => (denominator + 2) / 3,
                67 => (denominator * 2 + 2) / 3,
                _ => (denominator * rule.Required + 99) / 100
            }));
            if (rule.Kind == ObjectiveKind.Scan && rule.Site == "units-or-line")
            {
                bool across = battle.Number == Math.Min(4, Definition.TurnLimit) &&
                    results.Count(entry => entry.Unit.Team == rule.Side && entry.StartingDeployment && InPlay(entry) &&
                        battle.MissionEdgeDistance(entry.Unit.Position, Definition.Home(other)) <
                        battle.MissionEdgeDistance(entry.Unit.Position, Definition.Home(rule.Side))) * 2 >=
                    Math.Max(1, results.Count(entry => entry.Unit.Team == rule.Side && entry.StartingDeployment));
                return (across || scannedUnits.Any(pair => pair.Item1 == rule.Side) ? 1 : 0, required);
            }
            if (rule.Kind == ObjectiveKind.Scan && rule.Site != null)
            {
                var read = Sites(rule.Site).Where(site => revealed.Contains((rule.Side, site))).ToArray();
                return (read.Any(site => site.Hidden) ? required : read.Length, required);
            }
            if (rule.Kind == ObjectiveKind.DestroyAsset)
                return (Sites(rule.Site).Count(site => site.Structure is { Collapsed: true } &&
                    (!rule.Hidden || revealed.Contains((rule.Side, site)))), required);
            if (rule.Kind == ObjectiveKind.ProtectAsset)
                return (Sites(rule.Site).Count(site => site.Structure is { Collapsed: false }), required);
            if (rule.Kind == ObjectiveKind.DeliverCargo)
                return (cargo.Count(item => item.Delivered == rule.Side && Includes(item.DeliveredBy)), required);
            if (rule.Kind == ObjectiveKind.RecoverCargo)
                return (cargo.Count(item => item.Recovered.Contains(rule.Side) &&
                    (rule.EligiblePilots.Count == 0 && rule.UnitType == null ||
                        item.RecoveredBy.Any(unit => unit.Team == rule.Side && Includes(unit)))), required);
            if (rule.Kind == ObjectiveKind.Commander)
            {
                var commander = Commander(other);
                return (commander != null && (Definition.Layout?.CustomObjectives != true || Includes(commander)) &&
                    (commander.IsDestroyed || rule.Site != "destroyed" && BattleTurn.Crippled(commander)) ? 1 : 0, required);
            }
            if (rule.Kind == ObjectiveKind.Hold)
            {
                var foes = results.Where(entry => entry.Unit.Team == other && InPlay(entry) &&
                    !entry.Crippled && Within(rule, entry.Unit.Position));
                long friendly = eligible.Where(entry => InPlay(entry) && !entry.Crippled && Within(rule, entry.Unit.Position))
                    .Sum(entry => rule.Site == "centerLine" ? entry.StartingPv : 1);
                long enemy = foes.Sum(entry => rule.Site == "centerLine" ? entry.StartingPv : 1);
                return (friendly > enemy ? Display(friendly) : 0, required);
            }
            long count = 0;
            foreach (var entry in eligible)
            {
                if (rule.Measure != ObjectiveMeasure.Count && !surviving && !entry.StartingDeployment) continue;
                var unit = entry.Unit;
                bool qualifies = rule.Kind switch
                {
                    ObjectiveKind.Eliminate => (!Definition.Duel && entry.Crippled) || entry.Departure == MissionDeparture.Destroyed ||
                        Definition.Kind == MissionKind.MeetingEngagement && entry.Departure == MissionDeparture.Withdrawn,
                    ObjectiveKind.Damage => rule.Site == "structure" ? unit.Readout.Structure < unit.MaxStructure :
                        unit.Readout.Armor < unit.MaxArmor || unit.Readout.Structure < unit.MaxStructure,
                    ObjectiveKind.Reach => InPlay(entry) && Within(rule, unit.Position) || reached.Contains((rule.Id, unit)),
                    ObjectiveKind.Extract => entry.Departure == MissionDeparture.Extracted &&
                        (rule.Site != "slow" || Math.Max(unit.Definition.GroundMove, unit.Definition.JumpMove) <= 16),
                    ObjectiveKind.Survive => rule.Site == "commander" ? unit == Commander(rule.Side) && !unit.IsDestroyed :
                        InPlay(entry) || entry.Crippled && Definition.Kind == MissionKind.Assault,
                    ObjectiveKind.Scan => scannedUnits.Contains((rule.Side, unit)) || Definition.Kind == MissionKind.Recon &&
                        entry.Departure is MissionDeparture.Withdrawn or MissionDeparture.ForcedWithdrawal,
                    ObjectiveKind.CaptureUnit => entry.Departure == MissionDeparture.Captured,
                    ObjectiveKind.Engage when rule.Site == "targets" => attackedTargets.Contains(unit),
                    ObjectiveKind.Engage => InPlay(entry) && Engages(rule, unit),
                    _ => false
                };
                if (qualifies) count += Weight(entry);
            }
            return (Display(count), required);

            bool Includes(UnitState unit) => rule.Includes(unit?.Definition.Profile?.Kind, unit?.Pilot?.Id);
        }

        private static int Display(long value) => (int)Math.Min(int.MaxValue, value);

        private bool Engages(MissionObjective rule, UnitState unit)
        {
            bool active = attacked.Contains(unit) || rule.Radius > 0 && battle.Roster.Units.Any(enemy =>
                enemy.Team != unit.Team && !enemy.IsDestroyed && enemy.Position.Distance(unit.Position) <= rule.Radius &&
                (Definition.Kind == MissionKind.MeetingEngagement || CombatGeometry.Trace(map, unit.Position, enemy.Position,
                    attackerProfile: unit.Definition.Profile, targetProfile: enemy.Definition.Profile,
                    attackerAltitude: CombatGeometry.SightAltitude(map, unit), targetAltitude: CombatGeometry.SightAltitude(map, enemy)).BlockedBy == null));
            var key = (rule.Id, unit);
            int streak = !active ? 0 : lastQualified.GetValueOrDefault(key) == battle.Number - 1 ? engagement.GetValueOrDefault(key) + 1 : 1;
            lastQualified[key] = battle.Number;
            engagement[key] = streak;
            return streak >= rule.ConsecutiveTurns;
        }

        private static bool InPlay(MissionUnitResult entry) => entry.Departure == MissionDeparture.None &&
            !entry.Unit.IsDestroyed && entry.Unit.Carrier == null;

        private bool Within(MissionObjective rule, Hex hex)
        {
            var edge = Definition.Home(rule.Side);
            int home = battle.MissionEdgeDistance(hex, edge), far = battle.MissionEdgeDistance(hex, Definition.Home(BattleTurn.Other(rule.Side)));
            return rule.Site switch
            {
                "enemyHalf" => far < home,
                "ownHalf" => home < far,
                "farEdge" => far <= rule.Radius,
                "centerLine" => Math.Abs(home - far) <= 2 * rule.Radius + 1,
                _ => Sites(rule.Site).Any(site => site.Hex.Distance(hex) <= rule.Radius)
            };
        }

        private IEnumerable<MissionSite> Sites(string key) => key switch
        {
            "sites" => sites.Where(site => site.Structure != null),
            "cargo" => sites.Where(site => site.Cargo),
            "outposts" => sites.Where(site => site.Id.StartsWith("outpost", StringComparison.Ordinal)),
            _ => sites.Where(site => site.Id == key)
        };
    }
}
