using System;
using System.Collections.Generic;

namespace AlphaStrike.Battlefield
{
    public enum TurnPhase { Initiative, Movement, Combat, End }
    public enum EndStep { CombatEffects, Heat, Finish }

    public readonly struct AttackDeclaration
    {
        public readonly UnitState Attacker, Target;
        public readonly Hex? Building;
        public readonly PhysicalAttackPreview? Physical;
        public readonly AttackPreview Weapon;
        public readonly int Overheat;
        internal AttackDeclaration(UnitState attacker, UnitState target, Hex? building = null, PhysicalAttackPreview? physical = null, AttackPreview weapon = default, int overheat = 0)
        { Attacker = attacker; Target = target; Building = building; Physical = physical; Weapon = weapon; Overheat = overheat; }
    }

    public sealed class BattleTurn
    {
        private readonly UnitRoster roster;
        private readonly Func<int> die, combatDie;
        private readonly BattleDamage damage;
        public BattleConclusion Conclusion { get; private set; }
        public event Action<UnitState> UnitDestroyed;
        public event Action<UnitState> VtolCrashed;
        public event Action<AttackResult> AttackResolved;
        public event Action<UnitState> PassengerChanged;
        public UnitState DismountCarrier { get; private set; }
        public UnitState FollowingDismount { get; private set; }
        private TransportBay dismountedFrom;
        private readonly List<AttackResult> results = new();
        private readonly Func<UnitState, bool> eligible;
        private readonly HashSet<UnitState> movers = new();
        private readonly HashSet<UnitState> declared = new();
        private readonly List<AttackDeclaration> attacks = new();
        private readonly int[] quota = new int[2];

        public AttackMethod Method { get; }
        public IReadOnlyList<AttackResult> CombatResults { get; }

        public bool SprintingEnabled { get; }
        public int Number { get; private set; } = 1;
        public TurnPhase Phase { get; private set; }
        public EndStep End { get; private set; }
        public Team? Winner { get; private set; }
        public Team? ActiveTeam { get; private set; }
        public int Remaining => Phase == TurnPhase.Movement && ActiveTeam.HasValue ? quota[(int)ActiveTeam.Value] : 0;
        public int AlliedRoll { get; private set; }
        public int EnemyRoll { get; private set; }

        public event Action<string> Logged;
        // Resolution subscribers stage effects. Only the End-phase hook applies them.
        public event Action<Team, IReadOnlyList<AttackDeclaration>> ResolveCombatSide;
        public event Action ApplyCombatEffects;
        public event Action ResolveHeat;
        public event Action EndTurn;

        public BattleTurn(UnitRoster roster, uint seed, bool sprintingEnabled = false, AttackMethod method = AttackMethod.Standard)
            : this(roster, SeededDie(seed), sprintingEnabled: sprintingEnabled, method: method, combatDie: SeededDie(seed ^ 0xCA55A017u), criticalDie: SeededDie(seed ^ 0x635194E3u)) { }

        public BattleTurn(UnitRoster roster, Func<int> die, Func<UnitState, bool> eligible = null, bool sprintingEnabled = false,
            AttackMethod method = AttackMethod.Standard, Func<int> combatDie = null, Func<int> criticalDie = null)
        {
            this.roster = roster ?? throw new ArgumentNullException(nameof(roster));
            this.die = die ?? throw new ArgumentNullException(nameof(die));
            this.eligible = eligible;
            if ((uint)method > (uint)AttackMethod.DualFactor) throw new ArgumentOutOfRangeException(nameof(method));
            Method = method;
            this.combatDie = combatDie ?? SeededDie(0xCA55A017u);
            damage = new BattleDamage(criticalDie ?? SeededDie(0x635194E3u), message => Logged?.Invoke(message));
            CombatResults = results.AsReadOnly();
            SprintingEnabled = sprintingEnabled;
            roster.Attach(this);
        }

        public bool RollInitiative()
        {
            if (Phase != TurnPhase.Initiative) return false;
            do
            {
                AlliedRoll = D6() + D6();
                EnemyRoll = D6() + D6();
                Logged?.Invoke($"Turn {Number} initiative • Allied {AlliedRoll}, Enemy {EnemyRoll}" +
                    (AlliedRoll == EnemyRoll ? " • tie, reroll" : ""));
            } while (AlliedRoll == EnemyRoll);
            Winner = AlliedRoll > EnemyRoll ? Team.Allied : Team.Enemy;
            movers.Clear();
            foreach (var unit in roster.Units)
            {
                if (unit.CanMove && (eligible?.Invoke(unit) ?? true)) movers.Add(unit);
                else Logged?.Invoke($"{unit.Team} {unit.Definition.DisplayName} skips movement.");
            }
            Phase = TurnPhase.Movement;
            StartPair();
            return true;
        }

        public bool CanMove(UnitState unit) => Conclusion == BattleConclusion.Ongoing && Phase == TurnPhase.Movement && unit != null &&
            ActiveTeam == unit.Team && Remaining > 0 &&
            (DismountCarrier != null ? unit == FollowingDismount : !unit.HasActed && movers.Contains(unit));
        public bool IsPending(UnitState unit) => Phase == TurnPhase.Movement && movers.Contains(unit);
        public bool Hold(UnitState unit)
        {
            if (!CanMove(unit)) return false;
            if (unit == FollowingDismount)
            {
                FollowingDismount = null;
                ContinueDismount();
                return true;
            }
            if (!roster.Hold(unit)) return false;
            Logged?.Invoke($"{unit.Team} {unit.Definition.DisplayName} held at {unit.Position.ToOffset()}.");
            return true;
        }

        public bool CanEmbark(MovementPlan plan, UnitState carrier, TransportBay bay)
        {
            if (plan == null || !plan.Active || plan.Dismounting || plan.ApproachStaged || plan.ChoosingFacing ||
                plan.CommittedMode is MovementMode.Minimum or MovementMode.Sprint || plan.AttackIntent != PhysicalAttackIntent.None ||
                plan.Remaining < TransportRules.BoardingCost || carrier == null || !roster.Owns(carrier) ||
                carrier.HasActed || !CanMove(plan.Unit)) return false;
            return TransportRules.Fits(carrier, plan.Unit, bay) &&
                TransportRules.Contact(roster.Map, carrier, plan.Unit, plan.Destination);
        }

        public bool Embark(MovementPlan plan, UnitState carrier, TransportBay bay)
        {
            if (!CanEmbark(plan, carrier, bay)) return false;
            var passenger = plan.Unit;
            roster.Embark(passenger, carrier, bay);
            Logged?.Invoke($"{BattleDamage.Name(passenger)} boards {carrier.Definition.DisplayName} ({bay}).");
            PassengerChanged?.Invoke(passenger);
            CompleteMovementSlot(passenger);
            return true;
        }

        private bool CanLeave(UnitState carrier, UnitState passenger) => passenger.Carrier == carrier &&
            !passenger.IsDestroyed && !carrier.LoadedThisTurn && carrier.Movement != MovementMode.Sprint &&
            (passenger.Bay != TransportBay.Mech || carrier.MechDoorUses < 2L * carrier.Definition.Transport.MechDoors) &&
            (!carrier.Airborne || TransportRules.CanDropFromAir(passenger));

        public bool CanDisembark(UnitState passenger, Hex hex) => DismountCarrier != null && FollowingDismount == null &&
            passenger != null && CanLeave(DismountCarrier, passenger) && !roster.TryGet(hex, out _) &&
            TransportRules.Contact(roster.Map, DismountCarrier, passenger, hex);

        public bool Disembark(UnitState passenger, Hex hex)
        {
            if (!CanDisembark(passenger, hex)) return false;
            var carrier = DismountCarrier;
            dismountedFrom = passenger.Bay;
            roster.Disembark(passenger, hex, carrier.Airborne);
            Logged?.Invoke($"{BattleDamage.Name(passenger)} leaves {carrier.Definition.DisplayName}.");
            PassengerChanged?.Invoke(passenger);

            if (!carrier.Airborne && passenger.CanMove)
            {
                FollowingDismount = passenger;
                if (DismountAllowance(MovementMode.Ground) >= 2 || DismountAllowance(MovementMode.Jump) >= 2) return true;
                FollowingDismount = null;
            }
            ContinueDismount();
            return true;
        }

        internal int DismountAllowance(MovementMode mode) => mode switch
        {
            MovementMode.Ground => FollowingDismount?.GroundMove / 2 ?? 0,
            MovementMode.Jump when dismountedFrom == TransportBay.External => FollowingDismount?.JumpMove / 2 ?? 0,
            _ => 0
        };

        public bool FinishUnloading()
        {
            if (DismountCarrier == null) return false;
            var carrier = DismountCarrier;
            FollowingDismount = null;
            DismountCarrier = null;
            CompleteMovementSlot(carrier);
            return true;
        }

        private void ContinueDismount()
        {
            foreach (var passenger in DismountCarrier.Passengers)
            for (int side = 0; side < 6; side++)
                if (CanDisembark(passenger, DismountCarrier.Position.Neighbor((HexDirection)side))) return;
            FinishUnloading();
        }

        internal void Moved(UnitState unit)
        {
            if (unit == FollowingDismount)
            {
                FollowingDismount = null;
                ContinueDismount();
                return;
            }
            if (!unit.IsDestroyed && unit.Passengers.Count > 0)
            {
                DismountCarrier = unit;
                ContinueDismount();
                return;
            }
            CompleteMovementSlot(unit);
        }

        private void CompleteMovementSlot(UnitState unit)
        {
            movers.Remove(unit);
            quota[(int)unit.Team]--;
            if (Remaining > 0) return;
            Team other = Opposite(unit.Team);
            if (quota[(int)other] > 0) ActiveTeam = other;
            else StartPair();
        }

        private void StartPair()
        {
            int allied = 0, enemy = 0;
            foreach (var unit in movers)
                if (unit.Team == Team.Allied) allied++; else enemy++;
            Team loser = Opposite(Winner.Value);
            if (allied == 0 && enemy == 0)
            {
                Phase = TurnPhase.Combat;
                ActiveTeam = loser;
                Logged?.Invoke($"Combat begins • {loser} acts first.");
                return;
            }
            quota[0] = enemy == 0 || allied == 0 ? allied : Math.Max(1, allied / enemy);
            quota[1] = allied == 0 || enemy == 0 ? enemy : Math.Max(1, enemy / allied);
            ActiveTeam = quota[(int)loser] > 0 ? loser : Opposite(loser);
        }

        internal bool CanTargetWithMovement(UnitState attacker, UnitState target) =>
            CanMove(attacker) && target != null && target.Team != attacker.Team && !movers.Contains(target) &&
            roster.Owns(target) && !target.IsDestroyed && !attacks.Exists(entry =>
                entry.Target == target && entry.Physical.HasValue);

        internal bool QueueMovementAttack(UnitState attacker, UnitState target, PhysicalAttackPreview preview)
        {
            if (!CanTargetWithMovement(attacker, target) || !declared.Add(attacker)) return false;
            attacks.Add(new AttackDeclaration(attacker, target, physical: preview));
            return true;
        }

        internal void CrashDuringMovement(UnitState unit)
        {
            damage.Crash(unit);
            VtolCrashed?.Invoke(unit);
            if (!unit.IsDestroyed) return;
            damage.Remove(roster, unit, destroyed => UnitDestroyed?.Invoke(destroyed), passenger => PassengerChanged?.Invoke(passenger));
            CheckConclusion(true);
        }

        internal void RecordMovementAttack(UnitState attacker, UnitState target) =>
            Logged?.Invoke($"{attacker.Team} declares {attacker.MovementAttackIntent} against {target.Team} {target.Definition.DisplayName}.");

        public bool PreviewMelee(UnitState attacker, UnitState target, out PhysicalAttackPreview preview)
        {
            preview = default;
            if (!IsCombatAttacker(attacker) || target == null || !roster.Owns(target) || attacker.Definition.Profile == null)
                return false;
            var profile = attacker.Definition.Profile;
            var kind = profile.IsInfantry ? PhysicalAttackIntent.AntiMech :
                profile.HasAbility("MEL") ? PhysicalAttackIntent.Mel : PhysicalAttackIntent.Standard;
            return PhysicalCombat.TryPreview(roster.Map, attacker, target, kind, attacker.Position, attacker.Facing, 0, out preview);
        }

        public bool DeclareMelee(UnitState attacker, UnitState target)
        {
            if (!PreviewMelee(attacker, target, out var preview)) return false;
            declared.Add(attacker);
            attacks.Add(new AttackDeclaration(attacker, target, physical: preview));
            Logged?.Invoke($"{attacker.Team} declares {preview.Kind} against {target.Team} {target.Definition.DisplayName}.");
            return true;
        }

        public AttackPreview PreviewBuilding(UnitState attacker, Hex target) => IsCombatAttacker(attacker)
            ? CombatGeometry.PreviewBuilding(roster.Map, attacker, target)
            : AttackPreview.Unavailable("Attacker is outside its combat activation.");

        public bool IsCombatAttacker(UnitState unit) => Conclusion == BattleConclusion.Ongoing && Phase == TurnPhase.Combat && unit != null &&
            unit.Team == ActiveTeam && !unit.IsDestroyed && roster.Owns(unit) && !declared.Contains(unit) &&
            unit.CanAttack && unit.Movement != MovementMode.Sprint;

        public AttackPreview PreviewAttack(UnitState attacker, UnitState target) => PreviewAttack(attacker, target, 0);

        private AttackPreview WeaponPreview(UnitState attacker, UnitState target)
        {
            if (!IsCombatAttacker(attacker) || target == null || !roster.Owns(target))
                return AttackPreview.Unavailable("Attacker is outside its combat activation.");
            return CombatGeometry.Preview(roster.Map, attacker, target);
        }

        public int MaxOverheat(UnitState attacker, AttackPreview preview) =>
            preview.Legal && attacker != null && (preview.Range is WeaponRange.Short or WeaponRange.Medium ||
                (preview.Range == WeaponRange.Long && CombatGeometry.HasAbility(attacker.Definition.Profile, "OVL"))) ? attacker.Overheat : 0;

        public AttackPreview PreviewAttack(UnitState attacker, UnitState target, int overheat, int? flakRolls = null) =>
            PreviewWithOverheat(attacker, WeaponPreview(attacker, target), overheat).WithAllocation(Method, flakRolls);

        public AttackPreview PreviewBuilding(UnitState attacker, Hex target, int overheat) =>
            PreviewWithOverheat(attacker, PreviewBuilding(attacker, target), overheat);

        private AttackPreview PreviewWithOverheat(UnitState attacker, AttackPreview preview, int overheat)
        {
            if (overheat == 0) return preview;
            return overheat > 0 && overheat <= MaxOverheat(attacker, preview)
                ? preview.WithOverheat(overheat) : AttackPreview.Unavailable("Overheat is unavailable for this attack.");
        }

        public bool DeclareAttack(UnitState attacker, UnitState target, int overheat = 0, int? flakRolls = null)
        {
            var preview = PreviewAttack(attacker, target, overheat, flakRolls);
            if (!preview.Legal) return false;
            declared.Add(attacker);
            attacks.Add(new AttackDeclaration(attacker, target, weapon: preview, overheat: overheat));
            Logged?.Invoke($"{attacker.Team} {attacker.Definition.DisplayName} declares against {target.Team} {target.Definition.DisplayName} {target.Position.ToOffset()}.");
            return true;
        }

        public bool DeclareSplitAttack(UnitState attacker, UnitState primary, int primaryPoints,
            UnitState secondary, int secondaryPoints, int? primaryFlak = null, int? secondaryFlak = null)
        {
            if (Method != AttackMethod.MultipleAttackRolls || primary == secondary || primaryPoints < 1 || secondaryPoints < 1)
                return false;
            var first = WeaponPreview(attacker, primary);
            var second = WeaponPreview(attacker, secondary);
            if (primaryPoints > first.Damage.Points || secondaryPoints > second.Damage.Points - primaryPoints) return false;

            first = first.Allocate(primaryPoints, 0);
            second = second.Allocate(secondaryPoints, 1);
            int firstRating = first.FlakRating.Points, secondRating = second.FlakRating.Points;
            int firstOffer = first.HasCompetingDesignation || first.Number > 14 ? 0 : first.FlakRollLimit(firstRating);
            int secondOffer = second.HasCompetingDesignation || second.Number > 14 ? 0 : second.FlakRollLimit(secondRating);
            // A scarce shared budget has no automatic preference between targets.
            if (!primaryFlak.HasValue && !secondaryFlak.HasValue && firstOffer > 0 && secondOffer > 0 &&
                firstOffer > secondRating - secondOffer)
                firstOffer = secondOffer = 0;
            int firstCount = primaryFlak ?? (secondaryFlak is > 0
                ? Math.Min(firstOffer, Math.Max(0, secondRating - secondaryFlak.Value)) : firstOffer);
            int remainingFlak = Math.Max(0, secondRating - Math.Max(0, firstCount));
            first = first.WithAllocation(Method, firstCount, firstRating);
            second = second.WithAllocation(Method, secondaryFlak ?? Math.Min(secondOffer, remainingFlak), remainingFlak);
            if (!first.Legal || !second.Legal) return false;
            declared.Add(attacker);
            attacks.Add(new AttackDeclaration(attacker, primary, weapon: first));
            attacks.Add(new AttackDeclaration(attacker, secondary, weapon: second));
            Logged?.Invoke($"{attacker.Team} {attacker.Definition.DisplayName} splits fire ({primaryPoints}/{secondaryPoints}).");
            return true;
        }

        public bool DeclareBuildingAttack(UnitState attacker, Hex target, int overheat = 0)
        {
            var preview = PreviewBuilding(attacker, target, overheat);
            if (!preview.Legal) return false;
            declared.Add(attacker);
            attacks.Add(new AttackDeclaration(attacker, null, target, weapon: preview, overheat: overheat));
            Logged?.Invoke($"{attacker.Team} {attacker.Definition.DisplayName} declares against building {target.ToOffset()}.");
            return true;
        }

        public bool SkipAttack(UnitState unit)
        {
            if (!IsCombatAttacker(unit)) return false;
            declared.Add(unit);
            Logged?.Invoke($"{unit.Team} {unit.Definition.DisplayName} skips its attack at {unit.Position.ToOffset()}.");
            return true;
        }

        public bool AdvanceExhaustedCombat()
        {
            bool changed = false;
            // Combat has at most two side handoffs. Finish them normally, including queued physical attacks.
            for (int step = 0; step < 2 && Phase == TurnPhase.Combat; step++)
            {
                bool available = false;
                foreach (var unit in roster.Units)
                {
                    if (!IsCombatAttacker(unit)) continue;
                    if (HasLegalCombatAction(unit)) available = true;
                    else SkipAttack(unit);
                }
                if (available) break;
                changed |= FinishCombatSide(ActiveTeam.Value);
            }
            return changed;
        }

        private bool HasLegalCombatAction(UnitState unit)
        {
            foreach (var target in roster.Units)
                if (PreviewMelee(unit, target, out _)) return true;
            return HasLegalWeaponAction(unit);
        }

        public bool HasLegalWeaponAction(UnitState unit)
        {
            foreach (var target in roster.Units)
                if (PreviewAttack(unit, target).Legal) return true;
            for (int row = 0; row < roster.Map.Height; row++)
            for (int col = 0; col < roster.Map.Width; col++)
            {
                var hex = Hex.FromOffset(col, row);
                if (roster.Map[hex].BuildingHeight > 0 && PreviewBuilding(unit, hex).Legal) return true;
            }
            return false;
        }

        public bool FinishCombatSide(Team side)
        {
            if (Conclusion != BattleConclusion.Ongoing || Phase != TurnPhase.Combat || ActiveTeam != side) return false;
            var batch = attacks.FindAll(entry => entry.Attacker.Team == side).ToArray();
            attacks.RemoveAll(entry => entry.Attacker.Team == side);
            if (side == Winner)
            {
                Phase = TurnPhase.End;
                End = EndStep.CombatEffects;
                ActiveTeam = null;
            }
            else ActiveTeam = Winner;
            foreach (var declaration in batch)
            {
                var result = AttackResolution.Resolve(declaration, Method, CombatD6);
                results.Add(result);
                LogResult(result);
                damage.Record(result, CombatD6);
                AttackResolved?.Invoke(result);
            }
            ResolveCombatSide?.Invoke(side, Array.AsReadOnly(batch));
            Logged?.Invoke($"{side} completed combat ({batch.Length} declarations). Effects deferred to End.");
            return true;
        }

        public bool AdvanceEnd()
        {
            if (Phase != TurnPhase.End || Conclusion != BattleConclusion.Ongoing) return false;
            switch (End)
            {
                case EndStep.CombatEffects:
                    End = EndStep.Heat;
                    damage.Apply(roster, unit => UnitDestroyed?.Invoke(unit), unit => VtolCrashed?.Invoke(unit), unit => PassengerChanged?.Invoke(unit));
                    ApplyCombatEffects?.Invoke();
                    Logged?.Invoke("End • combat effects step complete.");
                    break;
                case EndStep.Heat:
                    End = EndStep.Finish;
                    ApplyHeat();
                    ResolveHeat?.Invoke();
                    CheckConclusion();
                    Logged?.Invoke("End • heat step complete.");
                    break;
                default:
                    EndTurn?.Invoke();
                    Number++;
                    Phase = TurnPhase.Initiative;
                    Winner = null;
                    AlliedRoll = EnemyRoll = 0;
                    declared.Clear();
                    results.Clear();
                    roster.ResetActivations();
                    Logged?.Invoke($"Turn {Number} begins.");
                    break;
            }
            return true;
        }

        private void ApplyHeat()
        {
            var fire = new Dictionary<UnitState, int>();
            var incomingHeat = new Dictionary<UnitState, int>();
            foreach (var result in results)
            {
                var attack = result.Declaration;
                if (result.TargetHeat > 0)
                {
                    incomingHeat.TryGetValue(attack.Target, out int prior);
                    incomingHeat[attack.Target] = Math.Min(2, prior + result.TargetHeat);
                }
                if (attack.Physical.HasValue) continue;
                fire.TryGetValue(attack.Attacker, out int used);
                fire[attack.Attacker] = used + attack.Overheat;
            }
            foreach (var unit in roster.AllUnits)
            {
                if (!unit.TracksHeat) continue;
                int old = (int)unit.Readout.Heat;
                int heat = 0;
                bool fired = fire.TryGetValue(unit, out int overheat);
                int engine = fired && unit.Readout.Received(CriticalKind.Engine) > 0 ? 1 : 0;
                if (fired && old < (int)HeatStage.Shutdown)
                {
                    var tile = roster.Map[unit.Position];
                    int cooling = GroundMovement.WaterDepth(tile, unit.Definition.Profile) > 0 ? 1 : 0;
                    heat = Math.Clamp(old + overheat + engine - cooling, 0, (int)HeatStage.Shutdown);
                }
                incomingHeat.TryGetValue(unit, out int appliedHeat);
                heat = Math.Min((int)HeatStage.Shutdown, heat + appliedHeat);
                unit.UpdateReadout(unit.Readout.Armor, unit.Readout.Structure, (HeatStage)heat);
                if (heat != old || overheat > 0 || engine > 0 || appliedHeat > 0)
                    Logged?.Invoke($"{BattleDamage.Name(unit)} heat {old} → {heat} (OV {overheat}, engine {engine}, external {appliedHeat})." +
                        (heat == 4 ? " Shutdown." : old == 4 ? " Restarted." : ""));
            }
        }

        private void CheckConclusion(bool loss = false)
        {
            foreach (var result in results)
                if (result.Declaration.Attacker.IsDestroyed || result.Declaration.Target?.IsDestroyed == true) loss = true;
            if (!loss) return;
            bool allied = false, enemy = false;
            foreach (var unit in roster.AllUnits)
                if (unit.Team == Team.Allied) allied = true;
                else enemy = true;
            Conclusion = allied && enemy ? BattleConclusion.Ongoing : allied ? BattleConclusion.AlliedVictory :
                enemy ? BattleConclusion.EnemyVictory : BattleConclusion.Draw;
            if (Conclusion != BattleConclusion.Ongoing) Logged?.Invoke($"Battle ended: {Conclusion}.");
        }

        private void LogResult(AttackResult result)
        {
            var attack = result.Declaration;
            string target = attack.Target == null ? $"building {attack.Building?.ToOffset()}" :
                $"{attack.Target.Team} {attack.Target.Definition.DisplayName} {attack.Target.Position.ToOffset()}";
            string kind = attack.Physical?.Kind.ToString() ?? result.Method.ToString();
            var dice = new List<string>();
            foreach (var roll in result.Rolls)
            {
                string outcome = roll.FlakNearMiss ? "near miss" : roll.Hit ? "hit" : "miss";
                if (roll.Designation == WeaponRollKind.Flak || roll.FlakNearMiss) outcome = "FLK " + outcome;
                dice.Add($"{roll.First}+{roll.Second} {outcome}");
            }
            string minimal = result.MinimalDie.HasValue ? $" | 0* die {result.MinimalDie}" : "";
            string flak = result.FlakMinimalDie.HasValue ? $" | FLK 0* die {result.FlakMinimalDie}" : "";
            if (result.FlakDamage > 0) flak += $" | FLK near-miss damage {result.FlakDamage}";
            string cover = result.CoverBuildingDamage > 0
                ? $" | cover building {attack.Weapon.CoverBuilding?.ToOffset()} damage {result.CoverBuildingDamage}" : "";
            string hull = result.HullSave is { } save ? $" | hull save {save.First}+{save.Second}" : "";
            string selfChecks = result.SelfChecks != CriticalTrigger.None ? $" | self checks {result.SelfChecks}" : "";
            if (result.SelfHullSave is { } selfSave) selfChecks += $" | self hull save {selfSave.First}+{selfSave.Second}";
            string heat = result.TargetHeat > 0 ? $" | heat {result.TargetHeat}" : "";
            string shared = result.SharedPilotDie.HasValue ? $" | pilot die {result.SharedPilotDie}" : "";
            Logged?.Invoke($"{attack.Attacker.Team} {attack.Attacker.Definition.DisplayName} → {target} ({kind}, TN {result.TargetNumber}){shared}\n" +
                $"{string.Join(", ", dice)}{minimal}{flak}{hull}{heat} | damage {result.TargetDamage}, self {result.SelfDamage} | checks {result.Checks}{selfChecks}{cover}");
        }

        private int CombatD6()
        {
            int roll = combatDie();
            if (roll < 1 || roll > 6) throw new InvalidOperationException("Combat requires a d6.");
            return roll;
        }

        private int D6()
        {
            int roll = die();
            if (roll < 1 || roll > 6) throw new InvalidOperationException("Initiative requires a d6.");
            return roll;
        }
        private static Team Opposite(Team team) => team == Team.Allied ? Team.Enemy : Team.Allied;

        private static Func<int> SeededDie(uint seed)
        {
            uint state = seed == 0 ? 0x9E3779B9u : seed;
            return () =>
            {
                do
                {
                    state ^= state << 13;
                    state ^= state >> 17;
                    state ^= state << 5;
                } while (state > uint.MaxValue - 3);
                return (int)((state - 1) % 6) + 1;
            };
        }
    }
}
