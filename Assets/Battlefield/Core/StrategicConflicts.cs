using System;
using System.Collections.Generic;
using System.Linq;

namespace AlphaStrike.Battlefield
{
    public enum StrategicRelations { Neutral, Allied, BorderDispute, War }

    public sealed class StrategicRelationship
    {
        public string A, B;
        public StrategicRelations Status;
    }

    public sealed class StrategicWar
    {
        public string Id, A, B;
        public long PoolA, PoolB;
        public string[] FrontSystems = Array.Empty<string>();
        public int FrontierDeploymentMonth;

        public bool Includes(string faction) => faction == A || faction == B;
        public long Balance(string faction) => faction == A ? PoolA : faction == B ? PoolB : 0;
        internal void Transfer(string faction, long delta)
        {
            if (faction == A) PoolA += delta;
            else if (faction == B) PoolB += delta;
            else throw new ArgumentException("Faction is outside this war.");
        }
    }

    public sealed class StrategicInvasion
    {
        public string Id, Attacker, Defender, Origin, Target, War, Staging;
        public long Militia, Regular, Ceiling;
        public int Started, Months, ZeroMonths, Progress, AttackerDice, DefenderDice, AttackerModifier, DefenderModifier;
        public long AttackerLoss, DefenderLoss;
        public bool SupplyCut;
        public long Force => Militia + Regular;
    }

    public static class StrategicCombat
    {
        public static int Advantage(long first, long second)
        {
            if (first <= 0 || second <= 0) return 0;
            decimal ratio = (decimal)Math.Max(first, second) / Math.Min(first, second);
            int modifier = ratio <= 1.10m ? 0 : ratio <= 1.25m ? 1 : ratio < 1.50m ? 2 : ratio < 2m ? 3 : 4;
            return first >= second ? modifier : -modifier;
        }

        public static long Damage(long source, long target, int roll)
        {
            if (source <= 0 || target <= 0) return 0;
            var (percentage, minimum) = roll switch
            {
                <= 3 => (2, 25), <= 5 => (4, 50), <= 8 => (8, 75), <= 10 => (12, 100), <= 12 => (16, 150), _ => (20, 200)
            };
            return Math.Min(Math.Min(source, target), Math.Max(minimum, (long)(target * (percentage / 100m))));
        }

        public static int ProgressChange(long attacker, long defender, long attackerLoss, long defenderLoss)
        {
            if (attacker <= 0 || defender <= 0) return 0;
            decimal change = 20_000m * ((decimal)defenderLoss / defender - (decimal)attackerLoss / attacker);
            return (int)Math.Round(Math.Clamp(change, -2500m, 2500m), MidpointRounding.AwayFromZero);
        }
    }

    public sealed partial class StrategicSimulationState
    {
        public long NextOperation;
        public List<StrategicRelationship> Diplomacy = new();
        public List<StrategicWar> Wars = new();
        public List<StrategicInvasion> Invasions = new();
    }

    public sealed partial class StrategicSimulation
    {
        public StrategicRelations Relationship(string a, string b)
        {
            if (a == b && a != null) return StrategicRelations.Allied;
            if (State.Wars.Any(war => war.Includes(a) && war.Includes(b))) return StrategicRelations.War;
            return State.Diplomacy.FirstOrDefault(row => row.A == a && row.B == b || row.A == b && row.B == a)?.Status ??
                StrategicRelations.Neutral;
        }

        public bool SetRelationship(string a, string b, StrategicRelations value)
        {
            if (!ValidPair(a, b) || value == StrategicRelations.War || !Enum.IsDefined(typeof(StrategicRelations), value)) return false;
            State.Diplomacy.RemoveAll(row => row.A == a && row.B == b || row.A == b && row.B == a);
            if (value != StrategicRelations.Neutral) State.Diplomacy.Add(new StrategicRelationship { A = a, B = b, Status = value });
            State.TerritorialRevision++;
            return true;
        }

        public bool DeclareWar(string id, string a, string b, string[] fronts = null, int frontierDeploymentMonth = 0)
        {
            if (string.IsNullOrWhiteSpace(id) || !ValidPair(a, b) || State.Wars.Any(war => war.Id == id)) return false;
            var war = new StrategicWar
            {
                Id = id, A = a, B = b, FrontSystems = fronts ?? Array.Empty<string>(), FrontierDeploymentMonth = frontierDeploymentMonth,
                PoolA = Percent(factions[a].Reserve, State.Parameters.WarOpeningPercent),
                PoolB = Percent(factions[b].Reserve, State.Parameters.WarOpeningPercent)
            };
            factions[a].Reserve -= war.PoolA;
            factions[b].Reserve -= war.PoolB;
            State.Wars.Add(war);
            State.TerritorialRevision++;
            Publish("war", null, $"{a} and {b} enter a scripted war", id);
            return true;
        }

        public bool EndWar(string id)
        {
            var war = War(id);
            if (war == null) return false;
            foreach (var operation in State.Invasions.Where(operation => operation.War == id).ToArray()) EndInvasion(operation, false, "Peace");
            State.Wars.Remove(war);
            factions[war.A].Reserve += war.PoolA;
            factions[war.B].Reserve += war.PoolB;
            SetRelationship(war.A, war.B, StrategicRelations.Neutral);
            RevalidateTransit();
            Publish("peace", null, $"{war.A} and {war.B} cease hostilities", id);
            return true;
        }

        private bool ValidPair(string a, string b) => a != null && b != null && a != b && factions.ContainsKey(a) && factions.ContainsKey(b);
        private StrategicWar War(string id) => id == null ? null : State.Wars.FirstOrDefault(war => war.Id == id);
        private static long Percent(long value, int percentage) => (long)(value * (percentage / 100m));

        public bool StartDispute(string origin, string target)
        {
            if (!worlds.TryGetValue(origin, out var source) || !worlds.TryGetValue(target, out var destination) ||
                source.Owner == null || destination.Owner == null || source.Owner == destination.Owner ||
                Relationship(source.Owner, destination.Owner) != StrategicRelations.BorderDispute ||
                source.Garrison < source.Capacity || source.Garrison == 0 || State.Invasions.Any(row =>
                    row.Target == origin || row.Target == target || row.Origin == origin && row.War == null) ||
                !graph.Connections(origin).Any(edge => edge.System.Id == target)) return false;
            long ceiling = Percent(source.Capacity, State.Parameters.DisputeMobilizationPercent);
            long mobilized = Math.Min(ceiling, source.Garrison);
            if (mobilized == 0) return false;
            long regular = Math.Min(mobilized, source.Regular), militia = mobilized - regular;
            long support = Math.Min(Available(source.Owner), Percent(mobilized, State.Parameters.DisputeSupplementPercent));
            Debit(source.Owner, support);
            source.Regular -= regular;
            source.Militia -= militia;
            OpenInvasion(source, destination, null, militia, regular + support, ceiling);
            return true;
        }

        private void OpenInvasion(StrategicWorldState from, StrategicWorldState target, string war, long militia, long regular, long ceiling,
            string attacker = null, string staging = null)
        {
            var operation = new StrategicInvasion
            {
                Id = FormattableString.Invariant($"invasion/{++State.NextOperation}"), Attacker = attacker ?? from.Owner, Defender = target.Owner,
                Origin = from.Id, Target = target.Id, War = war, Militia = militia, Regular = regular, Ceiling = ceiling, Started = State.Month,
                Staging = staging, SupplyCut = staging != null
            };
            State.Invasions.Add(operation);
            Publish("invasion", target.Id, staging == target.Id ?
                $"{operation.Attacker} opens a front with forces already at {target.Id}" :
                $"{operation.Attacker} invades {target.Id} from {staging ?? from.Id}", operation.Id);
        }

        partial void StartOffensives()
        {
            var occupiedTargets = State.Invasions.Select(operation => operation.Target).ToHashSet(StringComparer.Ordinal);
            foreach (var war in State.Wars)
            {
                OpenWarFronts(war, war.A, war.B);
                OpenWarFronts(war, war.B, war.A);
            }
            var hostile = State.Diplomacy.Where(row => row.Status == StrategicRelations.BorderDispute)
                .SelectMany(row => new[] { row.A, row.B }).ToHashSet(StringComparer.Ordinal);
            if (hostile.Count == 0) return;
            var committedOrigins = State.Invasions.Where(row => row.War == null).Select(row => row.Origin).ToHashSet(StringComparer.Ordinal);
            var commitments = hostile.ToDictionary(owner => owner, owner => factions[owner].OtherCommitments +
                State.Wars.Sum(war => war.Balance(owner)) + State.Invasions.Where(operation => operation.Attacker == owner)
                    .Sum(operation => operation.Regular) + State.Transit.Where(transfer => transfer.Owner == owner).Sum(transfer => transfer.Pv),
                StringComparer.Ordinal);
            foreach (var source in State.Worlds)
            {
                if (source.Owner == null || !hostile.Contains(source.Owner) || source.Capacity == 0 ||
                    source.Garrison < source.Capacity || occupiedTargets.Contains(source.Id) || committedOrigins.Contains(source.Id)) continue;
                long available = Available(source.Owner);
                var faction = factions[source.Owner];
                long committed = commitments[source.Owner];
                long reference = Math.Max(1, Math.Max(faction.Reference, faction.Net * 12) + committed / 2);
                int band = available < reference / 10 ? 0 : available < reference / 2 ? 1 :
                    available <= reference ? 2 : available <= reference * 2 ? 3 : 4;
                var targets = Neighbors(source).Where(target => !occupiedTargets.Contains(target.Id) &&
                    Relationship(source.Owner, target.Owner) == StrategicRelations.BorderDispute &&
                    target.Garrison <= Percent(source.Garrison, State.Parameters.DisputeMobilizationPercent) +
                        Math.Min(available, Percent(Percent(source.Garrison, State.Parameters.DisputeMobilizationPercent), State.Parameters.DisputeSupplementPercent)))
                    .OrderByDescending(target => TargetScore(source, target)).Take(3).ToArray();
                if (targets.Length > 0 && band > 0 && Roll(1000) <= State.Parameters.DisputeThresholds[band])
                {
                    var target = targets[Roll(targets.Length) - 1];
                    if (StartDispute(source.Id, target.Id))
                    {
                        occupiedTargets.Add(target.Id);
                        committedOrigins.Add(source.Id);
                        commitments[source.Owner] += State.Invasions[^1].Regular;
                    }
                }
            }

            void OpenWarFronts(StrategicWar war, string side, string enemy)
            {
                if (war.Balance(side) < 100) return;
                var fronts = new Dictionary<StrategicWorldState, StrategicWorldState>();
                foreach (var origin in State.Worlds)
                {
                    if (origin.Owner != side || occupiedTargets.Contains(origin.Id)) continue;
                    foreach (var target in Neighbors(origin))
                        if (target.Owner == enemy && !occupiedTargets.Contains(target.Id) &&
                            (war.FrontSystems.Length == 0 || war.FrontSystems.Contains(target.Id) || war.FrontSystems.Contains(origin.Id)))
                            fronts.TryAdd(target, origin);
                }
                // A legal frontier can run through connectors or allied waypoints. Check it for either side.
                if (fronts.Count == 0 || war.FrontSystems.Length > 0)
                    foreach (var objective in State.Worlds)
                        if (objective.Owner == enemy && !occupiedTargets.Contains(objective.Id) && !fronts.ContainsKey(objective) &&
                            (war.FrontSystems.Length == 0 || war.FrontSystems.Contains(objective.Id)) &&
                            SupplyRoute(side, objective.Id) is { } route)
                        {
                            var stage = route.Nodes.Reverse().Skip(1).Select(node => worlds.GetValueOrDefault(node.Id))
                                .FirstOrDefault(world => world?.Owner == side ||
                                    world?.Owner != null && Relationship(side, world.Owner) == StrategicRelations.Allied);
                            if (stage != null) fronts.Add(objective, stage);
                        }
                foreach (var front in fronts.OrderByDescending(pair => TargetScore(pair.Value, pair.Key)).ThenBy(pair => pair.Key.Id, StringComparer.Ordinal))
                {
                    var target = front.Key;
                    long size = Math.Max(100, Percent(target.Garrison, State.Parameters.WarForcePercent));
                    if (war.Balance(side) < size || SupplyRoute(side, target.Id) == null) continue;
                    war.Transfer(side, -size);
                    OpenInvasion(front.Value, target, war.Id, 0, size, size, side);
                    occupiedTargets.Add(target.Id);
                }
                if (side != war.A || State.Month != war.FrontierDeploymentMonth) return;
                // A scripted expedition starts with regular PV already committed near its recorded frontier.
                // Sustaining it still requires the ordinary controlled-hub route.
                var homeland = State.Worlds.FirstOrDefault(world => world.Owner == side) ??
                    State.Worlds.FirstOrDefault(world => world.Claimants.Contains(side));
                if (homeland == null) return;
                foreach (var id in war.FrontSystems)
                {
                    if (occupiedTargets.Contains(id) || !worlds.TryGetValue(id, out var target) || target.Owner != enemy ||
                        !EarlyFrontierObjective(side, id, war.FrontierDeploymentMonth)) continue;
                    var entry = graph.Connections(id).Where(edge => edge.System.Connector ||
                            worlds.TryGetValue(edge.System.Id, out var world) && !world.Inhabited && world.Claimants.Length == 0)
                        .OrderBy(edge => edge.Distance).ThenBy(edge => edge.System.Id, StringComparer.Ordinal).FirstOrDefault().System;
                    long size = Math.Max(100, Percent(target.Garrison, State.Parameters.WarForcePercent));
                    if (entry == null || war.Balance(side) < size) continue;
                    war.Transfer(side, -size);
                    OpenInvasion(homeland, target, war.Id, 0, size, size, side, entry.Id);
                    occupiedTargets.Add(id);
                }
            }
        }

        private IEnumerable<StrategicWorldState> Neighbors(StrategicWorldState source)
        {
            foreach (var (node, _) in graph.Connections(source.Id))
                if (!node.Connector && worlds.TryGetValue(node.Id, out var other) && other.Owner != null && other.Owner != source.Owner)
                    yield return other;
        }

        private long TargetScore(StrategicWorldState origin, StrategicWorldState target)
        {
            double distance = graph.Connections(origin.Id).FirstOrDefault(edge => edge.System.Id == target.Id).Distance;
            if (distance == 0) distance = SupplyRoute(origin.Owner, target.Id)?.Distance ?? StrategicJumpGraph.StandardRange;
            bool historicalClaim = historicalWorlds != null && historicalWorlds.TryGetValue(target.Id, out var history) &&
                history.Facts.Any(fact => fact.Key == "faction" && fact.Date / 100 <= State.Month && fact.Values.Contains(origin.Owner));
            return target.Economy * 100L + target.GarrisonTier * 80L +
                (historicalClaim ? 150 : 0) - target.Garrison / 10 - (int)(distance * 3);
        }

        partial void ResolveInvasions()
        {
            foreach (var operation in State.Invasions.ToArray())
            {
                if (!Live(operation)) { EndInvasion(operation, false, "Commitment no longer valid"); continue; }
                var target = worlds[operation.Target];
                operation.Months++;
                if (target.Garrison == 0 || operation.Force == 0)
                {
                    EndInvasion(operation, operation.Force > 0, "One force was already absent");
                    continue;
                }
                var attack = operation.Force;
                var defense = target.Garrison;
                int adjustment = StrategicCombat.Advantage(attack, defense), mission = 0;
                ReadMissionModifier(operation, ref mission);
                operation.AttackerModifier = adjustment + mission;
                operation.DefenderModifier = -adjustment;
                operation.AttackerDice = Roll(6) + Roll(6);
                operation.DefenderDice = Roll(6) + Roll(6);
                operation.DefenderLoss = StrategicCombat.Damage(attack, defense, operation.AttackerDice + operation.AttackerModifier);
                operation.AttackerLoss = StrategicCombat.Damage(defense, attack, operation.DefenderDice + operation.DefenderModifier);
                AllocateLoss(ref operation.Militia, ref operation.Regular, operation.AttackerLoss);
                AllocateLoss(ref target.Militia, ref target.Regular, operation.DefenderLoss);
                State.LostPv += operation.DefenderLoss + operation.AttackerLoss;
                int change = StrategicCombat.ProgressChange(attack, defense, operation.AttackerLoss, operation.DefenderLoss);
                operation.Progress = Math.Clamp(operation.Progress + change, 0, 10_000);
                operation.ZeroMonths = operation.Progress == 0 ? operation.ZeroMonths + 1 : 0;
                Publish("battle", target.Id, $"{operation.Attacker} and {operation.Defender} lose {operation.AttackerLoss}/{operation.DefenderLoss} PV",
                    $"{operation.Id}: {operation.AttackerDice} ({operation.AttackerModifier:+0;-0;0}) / " +
                    $"{operation.DefenderDice} ({operation.DefenderModifier:+0;-0;0}); progress {operation.Progress / 100m:0.00}%");
                if (operation.Force == 0) EndInvasion(operation, false, target.Garrison == 0 ? "Mutual elimination" : "Attackers eliminated");
                else if (target.Garrison == 0 || operation.Progress == 10_000) EndInvasion(operation, true, "Conquest");
                else if (operation.ZeroMonths >= State.Parameters.AbandonAfterMonths) EndInvasion(operation, false, "Retreat at zero progress");
            }
        }

        private static void AllocateLoss(ref long militia, ref long regular, long lost)
        {
            long local = Math.Min(militia, lost);
            militia -= local;
            regular -= lost - local;
        }

        private bool Live(StrategicInvasion operation) => worlds[operation.Target].Owner == operation.Defender &&
            (operation.War != null ? War(operation.War) != null :
                worlds[operation.Origin].Owner == operation.Attacker &&
                Relationship(operation.Attacker, operation.Defender) is StrategicRelations.BorderDispute or StrategicRelations.War);

        private void EndInvasion(StrategicInvasion operation, bool captured, string reason)
        {
            State.Invasions.Remove(operation);
            if (captured)
            {
                var target = worlds[operation.Target];
                // Surviving defenders still on the battlefield at conquest are lost to this ledger.
                State.LostPv += target.Garrison;
                target.Owner = operation.Attacker;
                target.Claimants = new[] { operation.Attacker };
                target.Militia = Math.Min(operation.Militia, target.Capacity);
                target.Regular = Math.Min(operation.Regular, target.Capacity - target.Militia);
                operation.Militia -= target.Militia;
                operation.Regular -= target.Regular;
                target.RecoveryMonth = State.Month;
                target.SupplyCut = false;
                RefreshHubs(CampaignCalendar.FirstDay(State.Month), operation.Defender, operation.Attacker);
                State.TerritorialRevision++;
                State.PoliticalRevision++;
                Publish("capture", target.Id, $"{operation.Attacker} captures {target.Id}", operation.Id);
            }
            var origin = worlds[operation.Origin];
            long accepted = origin.Owner == operation.Attacker ? Math.Min(operation.Militia, origin.Capacity - origin.Garrison) : 0;
            origin.Militia += accepted;
            factions[operation.Attacker].DisplacedMilitia += operation.Militia - accepted;
            if (War(operation.War) is { } war) war.Transfer(operation.Attacker, operation.Regular);
            else
            {
                long restored = operation.War == null && origin.Owner == operation.Attacker ?
                    Math.Min(operation.Regular, origin.Capacity - origin.Garrison) : 0;
                origin.Regular += restored;
                factions[operation.Attacker].Reserve += operation.Regular - restored;
            }
            Publish("settlement", operation.Target, reason, operation.Id);
        }

        partial void ReadThreats(HashSet<string> active, HashSet<string> committed)
        {
            foreach (var operation in State.Invasions)
            {
                active.Add(operation.Target);
                if (operation.War == null) committed.Add(operation.Origin);
            }
        }

        partial void AllocateOperations(bool war)
        {
            foreach (var operation in State.Invasions)
            {
                if ((operation.War != null) != war) continue;
                var route = SupplyRoute(operation.Attacker, operation.Target);
                if (operation.SupplyCut != (route == null))
                {
                    operation.SupplyCut = route == null;
                    Publish("supply", operation.Target, operation.SupplyCut ? "Offensive Supply Cut" : "Offensive supply restored", operation.Id);
                }
                if (route == null) continue;
                long queued = State.Transit.Where(transfer => transfer.Operation == operation.Id).Sum(transfer => transfer.Pv);
                long needed = operation.Ceiling - operation.Force - queued;
                if (needed <= 0) continue;
                long funded;
                if (war && War(operation.War) is { } command)
                {
                    long current = Math.Min(needed, production.GetValueOrDefault(operation.Attacker));
                    if (current > 0) production[operation.Attacker] -= current;
                    command.Transfer(operation.Attacker, current);
                    funded = Math.Min(needed, command.Balance(operation.Attacker));
                    command.Transfer(operation.Attacker, -funded);
                }
                else
                {
                    funded = Math.Min(needed, Available(operation.Attacker));
                    Debit(operation.Attacker, funded);
                }
                if (funded > 0) Dispatch(operation.Attacker, operation.Target, funded, route, operation.Id, operation.War);
            }
        }

        partial void ReceiveOperation(StrategicReinforcement transfer, ref long delivered)
        {
            var operation = State.Invasions.FirstOrDefault(row => row.Id == transfer.Operation && row.Attacker == transfer.Owner);
            if (operation == null) return;
            delivered = Math.Min(transfer.Pv, Math.Max(0, operation.Ceiling - operation.Force));
            operation.Regular += delivered;
        }

        partial void OperationStillActive(StrategicReinforcement transfer, ref bool eligible)
        {
            if (transfer.Operation != null)
                eligible = State.Invasions.Any(row => row.Id == transfer.Operation && row.Attacker == transfer.Owner && Live(row));
        }

        partial void RefundPool(string pool, string owner, long amount, ref bool returned)
        {
            var war = War(pool);
            if (war?.Includes(owner) != true) return;
            war.Transfer(owner, amount);
            returned = true;
        }

        partial void FriendlyTerritory(string owner, string other, ref bool permitted) =>
            permitted = Relationship(owner, other) == StrategicRelations.Allied;

        partial void CountActiveForces(ref long total)
        {
            total += State.Wars.Sum(war => war.PoolA + war.PoolB) + State.Invasions.Sum(operation => operation.Force) +
                State.Factions.Sum(faction => faction.DisplacedMilitia);
        }

        partial void ValidateFronts()
        {
            if (State.Wars == null || State.Invasions == null || State.Diplomacy == null ||
                State.Wars.Any(war => war == null || !ValidPair(war.A, war.B) || war.PoolA < 0 || war.PoolB < 0 || war.FrontSystems == null) ||
                State.Invasions.Any(operation => operation == null || !ValidPair(operation.Attacker, operation.Defender) ||
                    !worlds.ContainsKey(operation.Origin) || !worlds.ContainsKey(operation.Target) || operation.Militia < 0 ||
                    operation.Regular < 0 || operation.Ceiling < 0 || operation.Progress is < 0 or > 10_000) ||
                State.Wars.Select(war => war.Id).Distinct().Count() != State.Wars.Count ||
                State.Invasions.Select(operation => operation.Target).Distinct().Count() != State.Invasions.Count)
                throw new ArgumentException("Invalid strategic hostilities.");
        }

        partial void ReadMissionModifier(StrategicInvasion operation, ref int modifier);
    }
}
