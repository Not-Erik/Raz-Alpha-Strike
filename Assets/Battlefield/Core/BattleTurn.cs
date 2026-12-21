using System;
using System.Collections.Generic;
using System.Linq;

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

    public sealed partial class BattleTurn
    {
        private readonly UnitRoster roster;
        private Func<int> die, combatDie;
        private readonly SeededBattleDie initiativeStream, combatStream, criticalStream;
        private readonly BattleDamage damage;
        public BattleConclusion Conclusion { get; private set; }
        public event Action<UnitState> UnitDestroyed;
        public event Action<UnitState> VtolCrashed;
        public event Action<AttackResult> AttackResolved;
        public event Action<UnitState, int, int> DamageAllocated
        {
            add { damage.Allocated += value; immediateStructuralDamage.Allocated += value; }
            remove { damage.Allocated -= value; immediateStructuralDamage.Allocated -= value; }
        }
        public event Action<UnitState, Hex, bool> ArtilleryLaunched;
        public event Action<UnitState> PassengerChanged;
        public event Action<Hex, int> ArtilleryImpact;
        public UnitState DismountCarrier { get; private set; }
        public UnitState FollowingDismount { get; private set; }
        private TransportBay dismountedFrom;
        private readonly List<AttackResult> results = new();
        private readonly Dictionary<UnitState, UnitState> spotted = new();
        private readonly Func<UnitState, bool> eligible;
        private readonly HashSet<UnitState> movers = new();
        private readonly HashSet<UnitState> declared = new();
        private readonly HashSet<UnitState> deliberateHeat = new();
        private readonly HashSet<UnitState> switchedStealth = new();
        private readonly List<AttackDeclaration> attacks = new();
        private readonly int[] quota = new int[2];
        private readonly bool[] passedMovement = new bool[2];
        private bool resolvingMovementPasses;

        public AttackMethod Method { get; }
        public IReadOnlyList<AttackResult> CombatResults { get; }
        internal UnitRoster Roster => roster;
        public UnitRoster CheckpointRoster => roster;
        public BattlefieldMap CheckpointMap => roster.Map;
        public IReadOnlyList<UnitState> CheckpointUnits => roster.AllUnits;
        public bool CanCheckpoint => initiativeStream != null && combatStream != null && criticalStream != null &&
            eligible == null && Conclusion == BattleConclusion.Ongoing && !resolvingMovementPasses &&
            !roster.CheckpointHasApproach && DismountCarrier == null && FollowingDismount == null &&
            PendingCombatReaction == null && !SupportDefender.HasValue && !PendingCommandChoice.HasValue;

        public void ReconnectCheckpoint()
        {
            if (die != null || !CanCheckpoint || !initiativeStream.Valid || !combatStream.Valid || !criticalStream.Valid ||
                Number < 1 || !Enum.IsDefined(typeof(TurnPhase), Phase) || !Enum.IsDefined(typeof(EndStep), End) ||
                ActiveTeam is { } side && (uint)side > 1 || quota?.Length != 2 || passedMovement?.Length != 2 ||
                roster.Map == null || roster.AllUnits.Count > 384 || !roster.ValidCheckpoint(this))
                throw new ArgumentException("Invalid battle checkpoint.");
            die = initiativeStream.Roll;
            combatDie = combatStream.Roll;
            damage.Reconnect(criticalStream.Roll, LogDamage);
            immediateStructuralDamage.Reconnect(criticalStream.Roll, LogDamage);
            Mission?.Reconnect();
        }

        private void LogDamage(string message, string detail) => Log(message, detail: detail);
        internal IReadOnlyList<AttackDeclaration> PendingAttacks => attacks;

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
        public event Action<string, AttackResult> HistoryLogged;
        public event Action<string, AttackResult, string> DetailedHistoryLogged;

        private void Log(string message, AttackResult result = null, string detail = null)
        {
            if (message != null)
            {
                Logged?.Invoke(message);
                HistoryLogged?.Invoke(message, result);
            }
            DetailedHistoryLogged?.Invoke(message, result, detail);
        }
        // Resolution subscribers stage effects. Only the End-phase hook applies them.
        public event Action<Team, IReadOnlyList<AttackDeclaration>> ResolveCombatSide;
        public event Action ApplyCombatEffects;
        public event Action ResolveHeat;
        public event Action EndTurn;

        public bool AlternateAmmunitionEnabled { get; }
        public bool PilotAbilitiesEnabled { get; }

        public BattleTurn(UnitRoster roster, uint seed, bool sprintingEnabled = false, AttackMethod method = AttackMethod.Standard,
            bool alternateAmmunition = true, bool pilotAbilities = true, bool battlefieldSupport = true,
            int alliedBsp = 0, int enemyBsp = 0, OptionalBattleRules optionalRules = OptionalBattleRules.All)
            : this(roster, SeededDie(seed), sprintingEnabled: sprintingEnabled, method: method, combatDie: SeededDie(seed ^ 0xCA55A017u),
                criticalDie: SeededDie(seed ^ 0x635194E3u), alternateAmmunition: alternateAmmunition, pilotAbilities: pilotAbilities,
                battlefieldSupport: battlefieldSupport, alliedBsp: alliedBsp, enemyBsp: enemyBsp, optionalRules: optionalRules) { }

        public BattleTurn(UnitRoster roster, Func<int> die, Func<UnitState, bool> eligible = null, bool sprintingEnabled = false,
            AttackMethod method = AttackMethod.Standard, Func<int> combatDie = null, Func<int> criticalDie = null,
            bool alternateAmmunition = true, bool pilotAbilities = true, bool battlefieldSupport = true,
            int alliedBsp = 0, int enemyBsp = 0, OptionalBattleRules optionalRules = OptionalBattleRules.All)
        {
            this.roster = roster ?? throw new ArgumentNullException(nameof(roster));
            this.die = die ?? throw new ArgumentNullException(nameof(die));
            this.eligible = eligible;
            if ((uint)method > (uint)AttackMethod.DualFactor) throw new ArgumentOutOfRangeException(nameof(method));
            Method = method;
            roster.Map.OptionalRules = optionalRules;
            roster.Map.CommandBattle = this;
            AlternateAmmunitionEnabled = alternateAmmunition;
            PilotAbilitiesEnabled = pilotAbilities;
            this.combatDie = combatDie ?? SeededDie(0xCA55A017u);
            criticalDie ??= SeededDie(0x635194E3u);
            initiativeStream = this.die.Target as SeededBattleDie;
            combatStream = this.combatDie.Target as SeededBattleDie;
            criticalStream = criticalDie.Target as SeededBattleDie;
            damage = new BattleDamage(criticalDie, (message, detail) => Log(message, detail: detail));
            immediateStructuralDamage = new BattleDamage(criticalDie, (message, detail) => Log(message, detail: detail));
            ConfigureBattlefieldSupport(battlefieldSupport, alliedBsp, enemyBsp);
            CombatResults = results.AsReadOnly();
            SprintingEnabled = sprintingEnabled;
            roster.Attach(this);
        }

        public bool RollInitiative()
        {
            if (Phase != TurnPhase.Initiative || SupportSetupTeam.HasValue || PendingCommandChoice.HasValue) return false;
            RollInitiativeDice();
            return OfferTacticalGenius(AlliedRoll < EnemyRoll ? Team.Allied : Team.Enemy) || FinishInitiative();
        }

        private void RollInitiativeDice()
        {
            var alliedCommand = CommandInitiative(Team.Allied);
            var enemyCommand = CommandInitiative(Team.Enemy);
            do
            {
                int alliedFirst = D6(), alliedSecond = D6(), enemyFirst = D6(), enemySecond = D6();
                AlliedRoll = alliedFirst + alliedSecond + alliedCommand.Total;
                EnemyRoll = enemyFirst + enemySecond + enemyCommand.Total;
                Log($"Turn {Number} initiative • Allied {AlliedRoll}, Enemy {EnemyRoll}" +
                    (AlliedRoll == EnemyRoll ? " • tie, reroll" : "") +
                    $"\nAllied {alliedFirst}+{alliedSecond} ({alliedCommand.Detail}); Enemy {enemyFirst}+{enemySecond} ({enemyCommand.Detail}).");
                CampaignInitiativeReaction(enemyCommand.Total);
            } while (AlliedRoll == EnemyRoll);
        }

        private bool FinishInitiative()
        {
            Winner = AlliedRoll > EnemyRoll ? Team.Allied : Team.Enemy;
            if (Number == 1 && roster.Map.Buildings.Count > 0)
            {
                foreach (var building in roster.Map.Buildings) CheckBuildingWeight(building);
                FlushStructuralEffects();
                if (Conclusion != BattleConclusion.Ongoing) return true;
            }
            StartMoraleTurn();
            StartTerrainTurn();
            StartEnvironmentTurn();
            if (Conclusion != BattleConclusion.Ongoing) return true;
            Mission?.Deploy(false);
            movers.Clear();
            Array.Clear(passedMovement, 0, passedMovement.Length);
            foreach (var unit in roster.Units)
            {
                if (unit.CanMove && (eligible?.Invoke(unit) ?? true)) movers.Add(unit);
                else Log($"{unit.Team} {unit.Definition.DisplayName} skips movement.");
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
            if (!CanMove(unit) || PendingCombatReaction?.IsMovementEdge == true) return false;
            if (unit == FollowingDismount)
            {
                FollowingDismount = null;
                ContinueDismount();
                return true;
            }
            if (CompleteRetreatIfAtExit(unit)) return true;
            if (RequiresWithdrawal(unit))
            {
                foreach (var mode in new[] { MovementMode.Ground, MovementMode.Sprint, MovementMode.Jump, MovementMode.Swim })
                    if (roster.BeginMovement(unit, mode) != null) return false;
                Log($"{BattleDamage.Name(unit)} has no legal retreat route and holds.");
            }
            ResolveTerrainHold(unit);
            if (!roster.Hold(unit)) return false;
            FinishTerrainMovement();
            Log($"{unit.Team} {unit.Definition.DisplayName} held at {unit.Position.ToOffset()}.");
            return true;
        }

        public bool CanPassMovementSide => Phase == TurnPhase.Movement && Conclusion == BattleConclusion.Ongoing &&
            PendingCombatReaction == null && ActiveTeam is { } side && Remaining > 0 && !passedMovement[(int)side];

        public bool PassMovementSide(Team side)
        {
            if (ActiveTeam != side || !CanPassMovementSide) return false;
            passedMovement[(int)side] = true;
            Log($"{side} passes remaining optional movement this phase.");
            AdvancePassedMovement();
            return true;
        }

        private bool AdvancePassedMovement()
        {
            if (resolvingMovementPasses) return false;
            resolvingMovementPasses = true;
            bool changed = false;
            try
            {
                // A pass carries across initiative pairs. Each hold still consumes only the current side's quota.
                while (Phase == TurnPhase.Movement && Conclusion == BattleConclusion.Ongoing &&
                    ActiveTeam is { } side && passedMovement[(int)side] && HoldNextPassedMovement())
                    changed = true;
                return changed;
            }
            finally { resolvingMovementPasses = false; }
        }

        private bool HoldNextPassedMovement()
        {
            if (FollowingDismount is { } passenger) return Hold(passenger);
            if (DismountCarrier != null) return FinishUnloading();
            foreach (var unit in roster.Units)
                if (Hold(unit)) return true;
            // Required withdrawal with a legal route still needs a real movement order.
            return false;
        }

        public bool CanEmbark(MovementPlan plan, UnitState carrier, TransportBay bay)
        {
            if (plan == null || !plan.Active || plan.Unit.Withdrawing || plan.Dismounting || plan.ApproachStaged || plan.ChoosingFacing ||
                plan.Unit.HullDown || plan.HullDownAttempts > 0 || plan.Mode is (MovementMode.Sprint or MovementMode.Swim) || plan.CommittedMode == MovementMode.Minimum || plan.AttackIntent != PhysicalAttackIntent.None ||
                plan.Remaining < TransportRules.BoardingCost || carrier == null || !roster.Owns(carrier) ||
                carrier.HasActed || !CanMove(plan.Unit)) return false;
            return TransportRules.Fits(carrier, plan.Unit, bay) &&
                TransportRules.Contact(roster.Map, carrier, plan.Unit, plan.Destination, plan.DestinationBuildingLevel, plan.DestinationBridgeLevel);
        }

        public bool Embark(MovementPlan plan, UnitState carrier, TransportBay bay)
        {
            if (!CanEmbark(plan, carrier, bay)) return false;
            var passenger = plan.Unit;
            ResolveSupportMines(plan);
            ResolveEnvironmentMovement(plan);
            roster.Embark(passenger, carrier, bay);
            Log($"{BattleDamage.Name(passenger)} boards {carrier.Definition.DisplayName} ({bay}) " +
                $"for {TransportRules.BoardingCost} inches after {plan.LockedCost} inches of movement.");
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
            roster.Map.BuildingAt(hex) is not { Collapsed: false } &&
            TransportRules.Contact(roster.Map, DismountCarrier, passenger, hex);

        public bool Disembark(UnitState passenger, Hex hex)
        {
            if (!CanDisembark(passenger, hex)) return false;
            var carrier = DismountCarrier;
            dismountedFrom = passenger.Bay;
            roster.Disembark(passenger, hex, carrier.Airborne);
            Log($"{BattleDamage.Name(passenger)} leaves {carrier.Definition.DisplayName}.");
            PassengerChanged?.Invoke(passenger);

            CheckSupportMine(passenger, hex, carrier.Airborne ? null : carrier.Position);
            ResolveDismountHazard(passenger, hex);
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
            MovementMode.Ground => FollowingDismount is { } passenger ? passenger.GroundMove / (passenger.HasCommand(CommandAbility.InfantryDragoons) ? 1 : 2) : 0,
            MovementMode.Jump when dismountedFrom == TransportBay.External => FollowingDismount is { } passenger ? passenger.JumpMove / (passenger.HasCommand(CommandAbility.InfantryDragoons) ? 1 : 2) : 0,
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
            if (CompleteRetreatIfAtExit(unit)) return;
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
                Mission?.Deploy(true);
                ResolveRapids();
                ResolveExtremeDepth();
                Phase = TurnPhase.Combat;
                ActiveTeam = loser;
                Log($"Combat begins • {loser} acts first.");
                edgeFacingIndex = 0;
                RequestCautious();
                return;
            }
            quota[0] = enemy == 0 || allied == 0 ? allied : Math.Max(1, allied / enemy);
            quota[1] = allied == 0 || enemy == 0 ? enemy : Math.Max(1, enemy / allied);
            ActiveTeam = quota[(int)loser] > 0 ? loser : Opposite(loser);
        }

        internal bool CanTargetWithMovement(UnitState attacker, UnitState target) =>
            CanMove(attacker) && Mission?.AllowsPhysical(attacker) != false && target != null && target.Team != attacker.Team && !movers.Contains(target) &&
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
            Log($"{attacker.Team} declares {attacker.MovementAttackIntent} against {target.Team} {target.Definition.DisplayName}.");

        public bool PreviewMelee(UnitState attacker, UnitState target, out PhysicalAttackPreview preview, bool swordsmanCritical = false)
        {
            preview = default;
            if (!IsCombatAttacker(attacker) || Mission?.AllowsPhysical(attacker) == false || target == null || !roster.Owns(target) || attacker.Definition.Profile == null)
                return false;
            var profile = attacker.Definition.Profile;
            var kind = profile.IsInfantry ? PhysicalAttackIntent.AntiMech :
                profile.HasAbility("MEL") ? PhysicalAttackIntent.Mel : PhysicalAttackIntent.Standard;
            return PhysicalCombat.TryPreview(roster.Map, attacker, target, kind, attacker.Position, attacker.Facing, 0, out preview, swordsmanCritical);
        }

        public bool DeclareMelee(UnitState attacker, UnitState target, bool swordsmanCritical = false)
        {
            if (!PreviewMelee(attacker, target, out var preview, swordsmanCritical)) return false;
            declared.Add(attacker);
            attacks.Add(new AttackDeclaration(attacker, target, physical: preview));
            Log($"{attacker.Team} declares {preview.Kind}{(swordsmanCritical ? " (Swordsman critical)" : "")} against {target.Team} {target.Definition.DisplayName}.");
            return true;
        }

        public AttackPreview PreviewBuilding(UnitState attacker, Hex target) => IsCombatAttacker(attacker) && Mission?.AllowsWeapons(attacker) != false
            ? CombatGeometry.PreviewBuilding(roster.Map, attacker, target)
            : AttackPreview.Unavailable("Attacker is outside its combat activation.");

        public bool IsCombatAttacker(UnitState unit) => combatWork == null && PendingCombatReaction == null &&
            Conclusion == BattleConclusion.Ongoing && Phase == TurnPhase.Combat && unit != null &&
            unit.Team == ActiveTeam && !unit.IsDestroyed && roster.Owns(unit) && !declared.Contains(unit) &&
            unit.CanAttack && !unit.DiggingIn && unit.Movement != MovementMode.Sprint && Environment?.CanAttack(unit) != false;

        public bool AwaitsHomingTarget => Phase == TurnPhase.Combat && ActiveTeam is { } side && HasUnguidedChoice(side);

        public AttackPreview PreviewAttack(UnitState attacker, UnitState target) => PreviewAttack(attacker, target, 0);

        private AttackPreview WeaponPreview(UnitState attacker, UnitState target,
            WeaponMode mode = WeaponMode.Direct, UnitState spotter = null)
        {
            if (!IsCombatAttacker(attacker) || Mission?.AllowsWeapons(attacker) == false || target == null || !roster.Owns(target))
                return AttackPreview.Unavailable("Attacker is outside its combat activation.");
            if (AlternateAmmunition.Type(mode) != SpecialMunitions.None && !AlternateAmmunitionEnabled)
                return AttackPreview.Unavailable("Alternate ammunition is off for this battle.");
            if (mode is not (WeaponMode.Indirect or WeaponMode.SemiGuidedIndirect))
            {
                var direct = CombatGeometry.Preview(roster.Map, attacker, target, mode);
                if (direct.Range != WeaponRange.Outside && direct.Water == 0)
                    direct = direct.WithNetworkRange(attacker, ElectronicRules.TargetingRange(roster, attacker, target, direct.Range));
                return ApplyDesignation(attacker, target, direct).WithSpottingPenalty(SpottingPenalty(attacker));
            }
            if (attacker.Definition.Profile?.HasRatedAbility("IF") != true)
                return AttackPreview.Unavailable("No indirect fire ability.");
            AttackPreview best = AttackPreview.Unavailable("No eligible friendly spotter has line of sight.");
            foreach (var candidate in roster.Units)
            {
                if (candidate.Team != attacker.Team || candidate == attacker || candidate.Routed || spotter != null && candidate != spotter) continue;
                bool attacking = attacks.Exists(attack => attack.Attacker == candidate) ||
                    results.Exists(result => result.Declaration.Attacker == candidate);
                bool alreadySpotting = spotted.TryGetValue(candidate, out var spottedTarget);
                if ((alreadySpotting ? spottedTarget != target : attacking) ||
                    artillerySpots.TryGetValue(candidate, out var point) && !point.Equals(target.Position)) continue;
                var preview = CombatGeometry.Preview(roster.Map, attacker, target, mode, candidate, HasWeaponDeclaration(candidate));
                if (preview.Spotter != null) preview = ApplyDesignation(attacker, target,
                    preview.WithSpotter(candidate, HasWeaponDeclaration(candidate), TagResult(candidate, target)));
                if (preview.Spotter != null && (best.Spotter == null || preview.Legal && (!best.Legal || preview.Number < best.Number)))
                    best = preview;
            }
            if (spotter == null && !best.Legal && attacker.HasSpa(PilotAbility.ObliqueAttacker))
            {
                var unspotted = CombatGeometry.Preview(roster.Map, attacker, target, mode);
                if (unspotted.Legal || best.Spotter == null) best = ApplyDesignation(attacker, target, unspotted);
            }
            return best.WithSpottingPenalty(SpottingPenalty(attacker));
        }

        private bool HasWeaponDeclaration(UnitState unit) => attacks.Exists(attack => attack.Attacker == unit && !attack.Physical.HasValue) ||
            results.Exists(result => result.Declaration.Attacker == unit && !result.Declaration.Physical.HasValue);

        public int MaxOverheat(UnitState attacker, AttackPreview preview) =>
            preview.Legal && !preview.HeatOnly && AlternateAmmunition.UsesFullProfile(preview.Mode) && attacker != null && (preview.Range is WeaponRange.Short or WeaponRange.Medium ||
                (preview.Range is (WeaponRange.Long or WeaponRange.Extreme or WeaponRange.Horizon) && CombatGeometry.HasAbility(attacker.Definition.Profile, "OVL"))) ? attacker.Overheat : 0;

        public bool CanUseHumanTro(UnitState attacker, UnitState target) => IsCombatAttacker(attacker) &&
            attacker.HasSpa(PilotAbility.HumanTro) && !attacker.HumanTroSpent && target != null &&
            target.Team != attacker.Team && target.Definition.Profile is { IsInfantry: false } && roster.Owns(target);

        public AttackPreview PreviewAttack(UnitState attacker, UnitState target, int overheat, int? flakRolls = null,
            WeaponMode mode = WeaponMode.Direct, int? heatRolls = null, UnitState spotter = null, bool humanTro = false)
        {
            if (humanTro && !CanUseHumanTro(attacker, target)) return AttackPreview.Unavailable("Human TRO is unavailable.");
            var preview = PreviewWithOverheat(attacker, ApplyNarc(attacker, target, WeaponPreview(attacker, target, mode, spotter)), overheat)
                .WithAllocation(Method, flakRolls, heatRolls: heatRolls);
            if (humanTro && preview.Legal) preview = preview.WithHumanTro();
            return ReadSwarm(attacker, target, preview);
        }

        public AttackPreview PreviewBuilding(UnitState attacker, Hex target, int overheat) =>
            PreviewWithOverheat(attacker, PreviewBuilding(attacker, target), overheat);

        private AttackPreview PreviewWithOverheat(UnitState attacker, AttackPreview preview, int overheat)
        {
            if (overheat == 0) return preview;
            return overheat > 0 && overheat <= MaxOverheat(attacker, preview)
                ? preview.WithOverheat(overheat) : AttackPreview.Unavailable("Overheat is unavailable for this attack.");
        }

        public bool DeclareAttack(UnitState attacker, UnitState target, int overheat = 0, int? flakRolls = null,
            WeaponMode mode = WeaponMode.Direct, int? heatRolls = null, UnitState spotter = null, bool humanTro = false)
        {
            var preview = PreviewAttack(attacker, target, overheat, flakRolls, mode, heatRolls, spotter, humanTro);
            if (!preview.Legal) return false;
            declared.Add(attacker);
            if (humanTro) attacker.SpendHumanTro();
            attacks.Add(new AttackDeclaration(attacker, target, weapon: preview, overheat: overheat));
            if (preview.Spotter != null) spotted[preview.Spotter] = target;
            string spotting = preview.Spotter != null ? $" via {preview.Spotter.Definition.DisplayName}" : "";
            Log($"{attacker.Team} {attacker.Definition.DisplayName} declares {mode}{(humanTro ? " (Human TRO)" : "")} against {target.Team} {target.Definition.DisplayName}{spotting}.");
            return true;
        }

        public bool DeclareSplitAttack(UnitState attacker, UnitState primary, int primaryPoints,
            UnitState secondary, int secondaryPoints, int? primaryFlak = null, int? secondaryFlak = null, int? primaryHeat = null, int? secondaryHeat = null,
            WeaponMode primaryMode = WeaponMode.Direct, WeaponMode secondaryMode = WeaponMode.Direct)
        {
            return DeclareSplitAttack(attacker, new SplitShot(primary, primaryPoints, primaryMode, primaryFlak, primaryHeat),
                new SplitShot(secondary, secondaryPoints, secondaryMode, secondaryFlak, secondaryHeat));
        }

        public bool DeclareSplitAttack(UnitState attacker, SplitShot primary, SplitShot secondary)
        {
            if (!TryPreviewSplitAttack(attacker, primary, secondary, out var first, out var second)) return false;
            declared.Add(attacker);
            attacks.Add(new AttackDeclaration(attacker, primary.Target, weapon: first, overheat: primary.Overheat));
            attacks.Add(new AttackDeclaration(attacker, secondary.Target, weapon: second, overheat: secondary.Overheat));
            if (first.Spotter != null) spotted[first.Spotter] = primary.Target;
            if (second.Spotter != null) spotted[second.Spotter] = secondary.Target;
            Log($"{BattleDamage.Name(attacker)} splits fire: {BattleDamage.Name(primary.Target)} ({primary.Points}), " +
                $"{BattleDamage.Name(secondary.Target)} ({secondary.Points}).");
            return true;
        }

        public readonly struct SplitShot
        {
            public UnitState Target { get; }
            public int Points { get; }
            public WeaponMode Mode { get; }
            public int? Flak { get; }
            public int? Heat { get; }
            public int Overheat { get; }

            public SplitShot(UnitState target, int points, WeaponMode mode = WeaponMode.Direct, int? flak = null, int? heat = null, int overheat = 0)
            {
                Target = target;
                Points = points;
                Mode = mode;
                Flak = flak;
                Heat = heat;
                Overheat = overheat;
            }
        }

        private static bool IsSplitMode(WeaponMode mode) => mode is WeaponMode.Direct or WeaponMode.Indirect or
            WeaponMode.Turret or WeaponMode.Autocannon or WeaponMode.LongRangeMissiles or WeaponMode.ShortRangeMissiles
            || AlternateAmmunition.Type(mode) is not (SpecialMunitions.None or SpecialMunitions.Inferno or SpecialMunitions.AcFlak);

        private static int RangeBudget(UnitState attacker, WeaponRange range) => range switch
        {
            WeaponRange.Extreme => Math.Max(0, attacker.WeaponDamage(WeaponRange.Long).Points - 1),
            WeaponRange.Horizon => attacker.WeaponDamage(WeaponRange.Long).Points / 2,
            _ => attacker.WeaponDamage(range).Points
        };

        public bool CanSplitWeapons(UnitState attacker) => IsCombatAttacker(attacker) &&
            (Method == AttackMethod.MultipleAttackRolls || Method == AttackMethod.Standard && attacker.HasSpa(PilotAbility.MultiTasker));

        public int SplitPointLimit(UnitState attacker, UnitState target, WeaponMode mode)
        {
            if (!CanSplitWeapons(attacker) || !IsSplitMode(mode)) return 0;
            var preview = WeaponPreview(attacker, target, mode);
            return Method == AttackMethod.Standard ? mode == WeaponMode.Direct && preview.Legal ? 1 : 0 :
                preview.Range == WeaponRange.Outside ? 0 : Math.Min(preview.Damage.Points, RangeBudget(attacker, preview.Range));
        }

        public bool TryPreviewSplitAttack(UnitState attacker, SplitShot primaryShot, SplitShot secondaryShot,
            out AttackPreview first, out AttackPreview second)
        {
            first = second = AttackPreview.Unavailable("Invalid split-fire allocation.");
            var (primary, primaryPoints, primaryMode, primaryFlak, primaryHeat) =
                (primaryShot.Target, primaryShot.Points, primaryShot.Mode, primaryShot.Flak, primaryShot.Heat);
            var (secondary, secondaryPoints, secondaryMode, secondaryFlak, secondaryHeat) =
                (secondaryShot.Target, secondaryShot.Points, secondaryShot.Mode, secondaryShot.Flak, secondaryShot.Heat);
            if (!CanSplitWeapons(attacker) || primary == null || secondary == null || primaryPoints < 1 || secondaryPoints < 1 ||
                primaryShot.Overheat < 0 || secondaryShot.Overheat < 0 || (long)primaryShot.Overheat + secondaryShot.Overheat > attacker.Overheat)
                return false;
            first = WeaponPreview(attacker, primary, primaryMode);
            second = WeaponPreview(attacker, secondary, secondaryMode);
            if (Method == AttackMethod.Standard)
            {
                if (primaryPoints != 1 || secondaryPoints != 1 || primaryMode != WeaponMode.Direct || secondaryMode != WeaponMode.Direct ||
                    primaryFlak.HasValue || secondaryFlak.HasValue || primaryHeat.HasValue || secondaryHeat.HasValue) return false;
                first = PreviewWithOverheat(attacker, ApplyNarc(attacker, primary, first), primaryShot.Overheat)
                    .WithMultiTaskerHalf().WithAllocation(Method);
                second = PreviewWithOverheat(attacker, ApplyNarc(attacker, secondary, second), secondaryShot.Overheat)
                    .WithMultiTaskerHalf().WithAllocation(Method);
                return first.Legal && second.Legal;
            }
            if (primary == secondary || !IsSplitMode(primaryMode) || !IsSplitMode(secondaryMode) ||
                primaryMode == WeaponMode.Turret && secondaryMode == WeaponMode.Turret ||
                first.Range == WeaponRange.Outside || second.Range == WeaponRange.Outside) return false;
            if (first.Spotter != null && first.Spotter == second.Spotter)
            {
                second = AttackPreview.Unavailable("Split indirect attacks require different spotters.");
                foreach (var spotter in roster.Units)
                {
                    if (spotter == first.Spotter) continue;
                    var candidate = WeaponPreview(attacker, secondary, secondaryMode, spotter);
                    if (candidate.Legal && (second.Spotter == null || candidate.Number < second.Number)) second = candidate;
                }
                if (!second.Legal) return false;
            }
            if (primaryPoints > Math.Min(first.Damage.Points, RangeBudget(attacker, first.Range)) ||
                secondaryPoints > Math.Min(second.Damage.Points, RangeBudget(attacker, second.Range) - primaryPoints)) return false;

            bool waive = attacker.HasSpa(PilotAbility.MultiTasker) || attacker.HasSpa(PilotAbility.GroundHugger);
            first = PreviewWithOverheat(attacker, ApplyNarc(attacker, primary, first.Allocate(primaryPoints, 0)), primaryShot.Overheat);
            second = PreviewWithOverheat(attacker, ApplyNarc(attacker, secondary, second.Allocate(secondaryPoints, waive ? 0 : 1)), secondaryShot.Overheat);
            if (first.Range == WeaponRange.Outside || second.Range == WeaponRange.Outside) return false;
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
            int secondCount = secondaryFlak ?? Math.Min(secondOffer, remainingFlak);
            int firstHeatLimit = first.heatRollLimit, secondHeatLimit = second.heatRollLimit;
            int firstHeatOffer = first.HasCompetingDesignation || first.Number > 12 ? 0 :
                Math.Min(firstHeatLimit, Math.Max(0, first.RollCount(Method) - firstCount));
            int secondHeatOffer = second.HasCompetingDesignation || second.Number > 12 ? 0 :
                Math.Min(secondHeatLimit, Math.Max(0, second.RollCount(Method) - secondCount));
            if (!primaryHeat.HasValue && !secondaryHeat.HasValue && firstHeatOffer > 0 && secondHeatOffer > 0 &&
                firstHeatOffer > secondHeatLimit - secondHeatOffer)
                firstHeatOffer = secondHeatOffer = 0;
            int firstHeat = primaryHeat ?? Math.Min(firstHeatOffer, Math.Max(0, secondHeatLimit - (secondaryHeat ?? 0)));
            int remainingHeat = Math.Max(0, secondHeatLimit - Math.Max(0, firstHeat));
            first = first.WithAllocation(Method, firstCount, firstRating, firstHeat, firstHeatLimit, allowSinglePaired: false);
            int? remainingAmmo = first.UsesMunitions && second.UsesMunitions &&
                (first.Audit.Code == second.Audit.Code || first.UsesSwarm && second.UsesSwarm || (first.Mode is WeaponMode.SemiGuidedIndirect or WeaponMode.SemiGuidedLrm &&
                    second.Mode is WeaponMode.SemiGuidedIndirect or WeaponMode.SemiGuidedLrm))
                ? Math.Max(0, second.AmmunitionRating - first.AmmunitionReserved) : null;
            second = second.WithAllocation(Method, secondCount, remainingFlak,
                secondaryHeat ?? Math.Min(secondHeatOffer, remainingHeat), remainingHeat, remainingAmmo, allowSinglePaired: false);
            first = ReadSwarm(attacker, primary, first);
            second = ReadSwarm(attacker, secondary, second);
            return first.Legal && second.Legal;
        }

        public bool TryPreviewRearAndForward(UnitState attacker, UnitState rearTarget, UnitState forwardTarget,
            out AttackPreview rear, out AttackPreview forward, int overheat = 0, int? flakRolls = null, int? heatRolls = null)
        {
            rear = forward = AttackPreview.Unavailable("Choose distinct rear and forward targets.");
            if (rearTarget == forwardTarget) return false;
            rear = PreviewAttack(attacker, rearTarget, 0, mode: WeaponMode.Rear);
            forward = WeaponPreview(attacker, forwardTarget, WeaponMode.Direct);
            int remaining = Math.Max(0, forward.Damage.Points - (rear.Damage.Minimal ? 1 : rear.Damage.Points));
            if (!rear.Legal || !forward.Legal || remaining == 0 && overheat == 0) return false;
            forward = PreviewWithOverheat(attacker, ApplyNarc(attacker, forwardTarget, forward.Allocate(remaining, 0)), overheat)
                .WithAllocation(Method, flakRolls, heatRolls: heatRolls);
            return forward.Legal;
        }

        public bool DeclareRearAndForward(UnitState attacker, UnitState rearTarget, UnitState forwardTarget,
            int overheat = 0, int? flakRolls = null, int? heatRolls = null)
        {
            if (!TryPreviewRearAndForward(attacker, rearTarget, forwardTarget, out var rear, out var forward,
                overheat, flakRolls, heatRolls)) return false;
            declared.Add(attacker);
            attacks.Add(new AttackDeclaration(attacker, rearTarget, weapon: rear));
            attacks.Add(new AttackDeclaration(attacker, forwardTarget, weapon: forward, overheat: overheat));
            Log($"{BattleDamage.Name(attacker)} declares linked rear and forward shots.");
            return true;
        }

        public bool DeclareBuildingAttack(UnitState attacker, Hex target, int overheat = 0)
        {
            var preview = PreviewBuilding(attacker, target, overheat);
            if (!preview.Legal) return false;
            declared.Add(attacker);
            attacks.Add(new AttackDeclaration(attacker, null, target, weapon: preview, overheat: overheat));
            Log($"{attacker.Team} {attacker.Definition.DisplayName} declares against building {target.ToOffset()}.");
            return true;
        }

        public bool SkipAttack(UnitState unit)
        {
            if (!IsCombatAttacker(unit)) return false;
            declared.Add(unit);
            SkipSupport(unit);
            Log($"{unit.Team} {unit.Definition.DisplayName} skips its attack at {unit.Position.ToOffset()}.");
            return true;
        }

        public bool AdvanceExhaustedCombat()
        {
            if (combatWork != null) return false;
            bool changed = false;
            // Combat has at most two side handoffs. Finish them normally, including queued physical attacks.
            for (int step = 0; step < 2 && Phase == TurnPhase.Combat; step++)
            {
                bool available = false;
                foreach (var unit in roster.Units)
                {
                    if (!IsCombatAttacker(unit))
                    {
                        available |= HasSupportAction(unit) || Mission?.AnyScan(unit) == true;
                        continue;
                    }
                    if (HasSupportAction(unit) || CanClearWoods(unit) || HasLegalCombatAction(unit) || Mission?.AnyScan(unit) == true) available = true;
                    else SkipAttack(unit);
                }
                if (available || combatWork != null || SupportDefender.HasValue || HasBspAttack(ActiveTeam.Value)) break;
                if (!FinishCombatSide(ActiveTeam.Value)) break;
                changed = true;
            }
            return changed;
        }

        public bool AdvanceWithoutInput(Team? automatedEndSide = null)
        {
            bool changed = AdvancePassedMovement();
            changed |= AdvanceExhaustedCombat();
            while (Phase == TurnPhase.End && Conclusion == BattleConclusion.Ongoing)
            {
                if (End == EndStep.Finish && !CanFinishEndAutomatically(automatedEndSide)) break;
                if (!AdvanceEnd()) break;
                changed = true;
            }
            return Phase == TurnPhase.Initiative ? RollInitiative() : changed;
        }

        private bool CanFinishEndAutomatically(Team? automatedSide)
        {
            foreach (var unit in roster.Units)
                if (unit.Team != automatedSide &&
                    (CanSwitchEcm(unit) || CanSwitchSearchlight(unit) || CanToggleStealth(unit) || CanDeliberatelyOverheat(unit))) return false;
            return true;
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
                if (TryWeaponMode(unit, target, out _)) return true;
            for (int row = 0; row < roster.Map.Height; row++)
            for (int col = 0; col < roster.Map.Width; col++)
            {
                var hex = Hex.FromOffset(col, row);
                if (roster.Map.HasStructureAt(hex) &&
                    (PreviewBuilding(unit, hex).Legal || PreviewBuildingMelee(unit, hex, out _))) return true;
            }
            return false;
        }

        public bool TryWeaponMode(UnitState attacker, UnitState target, out WeaponMode mode)
        {
            var last = AlternateAmmunitionEnabled ? WeaponMode.SwarmILrm : WeaponMode.Torpedo;
            for (mode = WeaponMode.Direct; mode <= last; mode++)
                if (PreviewAttack(attacker, target, 0, mode: mode).Legal) return true;
            mode = WeaponMode.Direct;
            return false;
        }

        public bool FinishCombatSide(Team side)
        {
            if (combatWork != null || PendingCombatReaction != null || Conclusion != BattleConclusion.Ongoing || Phase != TurnPhase.Combat || ActiveTeam != side ||
                SupportDefender.HasValue) return false;
            if (HasUnguidedChoice(side))
            {
                Log("Choose a TAG-designated target for each arriving homing round.");
                return false;
            }
            var batch = attacks.FindAll(entry => entry.Attacker.Team == side).ToArray();
            attacks.RemoveAll(entry => entry.Attacker.Team == side);
            combatWork = new CombatWork(side, batch);
            damage.ReviewCombatCriticals = true;
            ContinueCombatReactions();
            return true;
        }

        private AttackDeclaration RefreshDeclaration(AttackDeclaration declaration, AttackDeclaration[] batch)
        {
            if (declaration.Weapon.Spotter is { } spotter)
            {
                bool firing = edgeObservers?.Contains(spotter) != true &&
                    Array.Exists(batch, attack => attack.Attacker == spotter && !attack.Physical.HasValue);
                declaration = new AttackDeclaration(declaration.Attacker, declaration.Target,
                    weapon: declaration.Weapon.WithSpotter(spotter, firing, TagResult(spotter, declaration.Target)), overheat: declaration.Overheat);
            }
            if (!declaration.Physical.HasValue && declaration.Target != null)
                declaration = new AttackDeclaration(declaration.Attacker, declaration.Target, weapon:
                    ApplyDesignation(declaration.Attacker, declaration.Target,
                        ApplyNarc(declaration.Attacker, declaration.Target, declaration.Weapon))
                        .WithSpottingPenalty(SpottingPenalty(declaration.Attacker)), overheat: declaration.Overheat);
            return declaration;
        }

        private void ApplyWeaponResult(AttackDeclaration declaration, AttackDice[] dice, bool intercepted)
        {
            var result = intercepted
                ? new AttackResult(declaration, Method, declaration.Weapon.Number, Array.Empty<AttackDice>(), 0, null,
                    0, 0, 0, CriticalTrigger.None, null, CriticalTrigger.None, null,
                    calculations: new[] { "Point defense intercept: attack cancelled before any dice." })
                : AttackResolution.Resolve(declaration, Method, CombatD6, dice);
            RecordResolvedAttack(result);
        }

        private void RecordResolvedAttack(AttackResult result)
        {
            var declaration = result.Declaration;
            results.Add(result);
            LogResult(result);
            if (result.Rolls.Any(roll => roll.Hit && (Method == AttackMethod.Standard || roll.Designation == WeaponRollKind.SpecialAmmunition)) &&
                declaration.Weapon.MagneticPulse)
            {
                declaration.Target.ScheduleMagneticPulse();
                Log($"{BattleDamage.Name(declaration.Target)} suffers +1 weapon TN on turn {Number + 1}.");
            }
            RecordBuildingAttack(result);
            ResolveEnvironmentalAttack(result);
            AttackResolved?.Invoke(result);
        }

        private void HandOffCombat(Team side, AttackDeclaration[] batch)
        {
            if (side == Winner)
            {
                Phase = TurnPhase.End;
                End = EndStep.CombatEffects;
                ActiveTeam = null;
            }
            else ActiveTeam = Winner;
            damage.ReviewCombatCriticals = false;
            ResolveCombatSide?.Invoke(side, Array.AsReadOnly(batch));
            Log($"{side} completed combat ({batch.Length} declarations). Effects deferred to End.");
        }

        private bool resolvedUnitLoss;

        public bool AdvanceEnd()
        {
            if (Phase != TurnPhase.End || Conclusion != BattleConclusion.Ongoing || PendingCombatReaction != null) return false;
            switch (End)
            {
                case EndStep.CombatEffects:
                    End = EndStep.Heat;
                    EndEnvironmentDamage();
                    ResolveTerrainEnd();
                    damage.Apply(roster, unit =>
                    {
                        resolvedUnitLoss = true;
                        UnitDestroyed?.Invoke(unit);
                    }, unit => VtolCrashed?.Invoke(unit), unit => PassengerChanged?.Invoke(unit));
                    ApplyCombatEffects?.Invoke();
                    Log("End • combat effects step complete.");
                    break;
                case EndStep.Heat:
                    End = EndStep.Finish;
                    ApplyHeat();
                    ResolveHeat?.Invoke();
                    ResolveMorale();
                    CheckConclusion(resolvedUnitLoss);
                    resolvedUnitLoss = false;
                    Log("End • heat step complete.");
                    break;
                default:
                    if (RequestCoolantFlush()) return true;
                    burningStructures.Clear();
                    Environment?.AdvanceFire(roster.Map, Number, CombatD6, (message, detail) => Log(message, detail: detail), TickTerrainFire);
                    FlushStructuralEffects();
                    if (Conclusion != BattleConclusion.Ongoing) return true;
                    FinishFieldworks();
                    roster.Map.ExpireIllumination(Number);
                    if (Mission != null)
                    {
                        Conclusion = Mission.FinishRound();
                        if (Conclusion != BattleConclusion.Ongoing)
                        {
                            Log($"Mission ended: {Conclusion}. Allied {Mission.Score(Team.Allied)} VP / Enemy {Mission.Score(Team.Enemy)} VP.");
                            return true;
                        }
                    }
                    EndTurn?.Invoke();
                    Number++;
                    campaignEndEdgeSlot = 0;
                    Phase = TurnPhase.Initiative;
                    Winner = null;
                    AlliedRoll = EnemyRoll = 0;
                    declared.Clear();
                    spotted.Clear();
                    ResetSpecialActions();
                    pntSpent.Clear();
                    ramsAlliedMode.Clear();
                    specialistSpent.Clear();
                    deliberateHeat.Clear();
                    switchedStealth.Clear();
                    results.Clear();
                    roster.ResetActivations();
                    Log($"Turn {Number} begins.");
                    break;
            }
            return true;
        }

        private bool CanChooseEndOption(UnitState unit) => Phase == TurnPhase.End && End == EndStep.Finish &&
            Conclusion == BattleConclusion.Ongoing && unit != null && roster.Owns(unit) && !unit.IsDestroyed && unit.Carrier == null;

        public bool CanDeliberatelyOverheat(UnitState unit) => roster.Map.HasRule(OptionalBattleRules.DeliberateHeat) &&
            PendingCombatReaction == null && CanChooseEndOption(unit) && unit.TracksHeat && unit.Readout.Heat < HeatStage.Shutdown && !deliberateHeat.Contains(unit);

        public bool DeliberatelyOverheat(UnitState unit)
        {
            if (!CanDeliberatelyOverheat(unit)) return false;
            deliberateHeat.Add(unit);
            var heat = unit.Readout.Heat;
            var next = (HeatStage)((int)heat + 1);
            unit.UpdateReadout(unit.Readout.Armor, unit.Readout.Structure, next);
            Log($"{BattleDamage.Name(unit)} deliberately overheats: {(int)heat} → {(int)next}." +
                (next == HeatStage.Shutdown ? " Shutdown." : ""),
                detail: "End heat: deliberate +1 after cooling and external heat. Weapon damage is unchanged.");
            return true;
        }

        public bool CanToggleStealth(UnitState unit) => roster.Map.HasRule(OptionalBattleRules.ActiveStealth) &&
            CanChooseEndOption(unit) && ElectronicRules.Online(unit) && unit.Definition.Profile is { IsInfantry: false } profile &&
            profile.HasAbility("STL") && !switchedStealth.Contains(unit);

        public bool ToggleStealth(UnitState unit)
        {
            if (!CanToggleStealth(unit)) return false;
            switchedStealth.Add(unit);
            unit.StealthEnabled = !unit.StealthEnabled;
            Log($"{BattleDamage.Name(unit)} sets STL {(unit.StealthEnabled ? "on" : "off")}.",
                detail: unit.StealthEnabled ? "STL weapon defense restored. Own emissions jam conventional electronics; only Angel ECCM can project." :
                    "STL weapon defense removed. Existing ECM/ECCM settings resume.");
            return true;
        }

        internal void LogRouteDetails(MovementPlan plan)
        {
            if (plan.Unit.Withdrawing || plan.Unit.Withdrawn)
                Log(null, detail: $"Retreat route: {string.Join(" → ", plan.LockedPath.Select(hex => hex.ToOffset()))}, {plan.LockedCost}″ in {plan.Mode}.");
            if (plan.PavedAllowanceUsed)
                Log($"{BattleDamage.Name(plan.Unit)} uses the paved-route bonus.",
                    detail: $"The entire route stays on pavement or bridge decks. +2 inches of allowance; {plan.LockedCost} inches spent.");
            if (plan.IsSwimming)
                Log($"{BattleDamage.Name(plan.Unit)} swims to depth {plan.DestinationSwimDepth} inches.",
                    detail: $"UMU: {plan.LockedCost} inches spent. Horizontal hexes and vertical depth levels cost 2 each. " +
                        $"Swimming TMM {plan.Unit.GroundTmm} + SUBS/SUBW ({plan.Unit.SubmersibleTmmModifier:+0;-0;0}) → {plan.Unit.SwimTmm}.");
        }

        private void ApplyHeat()
        {
            var fire = new Dictionary<UnitState, int>();
            // A launch is a weapon attack in its own turn, even if the round arrives later.
            foreach (var (unit, _) in artilleryUsed.Keys) fire.TryAdd(unit, 0);
            var incomingHeat = new Dictionary<UnitState, int>();
            foreach (var result in results)
            {
                var attack = result.Declaration;
                if (result.TargetHeat > 0)
                {
                    incomingHeat.TryGetValue(attack.Target, out int prior);
                    int total = Math.Min(2, prior + result.TargetHeat);
                    incomingHeat[attack.Target] = total;
                    Log(null, detail: $"{BattleDamage.Name(attack.Target)} external heat: {prior} accumulated + {result.TargetHeat} from " +
                        $"{BattleDamage.Name(attack.Attacker)} = {prior + result.TargetHeat} → {total} (turn cap 2).");
                }
                if (attack.Physical.HasValue) continue;
                fire.TryGetValue(attack.Attacker, out int used);
                fire[attack.Attacker] = used + attack.Overheat;
            }
            foreach (var unit in roster.AllUnits)
            {
                if (!unit.TracksHeat) continue;
                int old = (int)unit.Readout.Heat;
                bool fired = fire.TryGetValue(unit, out int overheat);
                incomingHeat.TryGetValue(unit, out int appliedHeat);
                var forecast = ForecastHeat(unit, fired, overheat, appliedHeat);
                int heat = (int)forecast.Stage;
                var (engine, cooling, hot, fireHeat, magmaHeat, cold) = forecast.Terms;
                unit.UpdateReadout(unit.Readout.Armor, unit.Readout.Structure, forecast.Stage);
                if (heat != old || overheat > 0 || engine > 0 || appliedHeat > 0 || fireHeat > 0 || magmaHeat > 0)
                    Log($"{BattleDamage.Name(unit)} heat {old} → {heat} (OV {overheat}, engine {engine}, external {appliedHeat})." +
                        (heat == 4 ? " Shutdown." : old == 4 ? " Restarted." : "") +
                        $"\nCooling {cooling}. External heat is capped at 2 per turn." +
                        (hot + cold + fireHeat + magmaHeat > 0 ? $" Environment heat: hot +{hot}, fire +{fireHeat}, magma +{magmaHeat}, cold −{cold}." : ""),
                        detail: $"End heat: start {old}, OV +{overheat}, engine +{engine}, cooling −{cooling}, " +
                            $"external +{appliedHeat}, hot +{hot}, fire +{fireHeat}, magma +{magmaHeat}, cold −{cold} → {forecast.BeforeCap} before shutdown cap → {heat}.");
            }
        }

        // Used for both authoritative End heat and read-only AI forecasts. External heat here is a scenario
        // input, so a preview never depends on already-resolved dice or on the order of side handoff.
        internal (HeatStage Stage, int BeforeCap, (int Engine, int Cooling, int Hot, int Fire, int Magma, int Cold) Terms)
            ForecastHeat(UnitState unit, bool fired, int overheat, int externalHeat)
        {
            int old = (int)unit.Readout.Heat;
            int engine = fired && unit.Readout.Received(CriticalKind.Engine) > 0 ? 1 : 0;
            int cooling = old, heat = 0;
            int hot = overheat > 0 && !unit.Airborne && Environment is { Enabled: true, Temperature: BattlefieldTemperature.Hot } ? 1 : 0;
            int fire = unit.FireExposure ? 1 : 0;
            var tile = roster.Map[unit.Position];
            int magma = unit.MagmaExposure || !unit.Airborne && !unit.OnBridgeDeck &&
                tile.TerrainId is ("magma-liquid" or "magma-crust") ? 1 : 0;
            if (fired && unit.Readout.Heat != HeatStage.Shutdown)
            {
                cooling = unit.WaterDepthOn(tile) > 0 ? 1 : 0;
                heat = Math.Max(0, old + overheat + engine - cooling);
            }
            heat += Math.Clamp(externalHeat, 0, 2) + hot + fire + magma;
            int cold = heat > 0 && !unit.Airborne && Environment is { Enabled: true, Temperature: BattlefieldTemperature.Cold } ? 1 : 0;
            int beforeCap = heat - cold;
            return ((HeatStage)Math.Min((int)HeatStage.Shutdown, beforeCap), beforeCap, (engine, cooling, hot, fire, magma, cold));
        }

        private void CheckConclusion(bool loss = false)
        {
            if (Mission != null) return;
            foreach (var result in results)
                if (result.Declaration.Attacker.IsDestroyed || result.Declaration.Target?.IsDestroyed == true) loss = true;
            if (!loss) return;
            bool allied = false, enemy = false;
            foreach (var unit in roster.AllUnits)
                if (unit.Team == Team.Allied) allied = true;
                else enemy = true;
            Conclusion = allied && enemy ? BattleConclusion.Ongoing : allied ? BattleConclusion.AlliedVictory :
                enemy ? BattleConclusion.EnemyVictory : BattleConclusion.Draw;
            if (Conclusion != BattleConclusion.Ongoing) Log($"Battle ended: {Conclusion}.");
        }

        private void LogResult(AttackResult result)
        {
            var attack = result.Declaration;
            string target = attack.Target == null ? $"building {attack.Building?.ToOffset()}" :
                $"{attack.Target.Team} {attack.Target.Definition.DisplayName} {attack.Target.Position.ToOffset()}";
            string kind = attack.Physical?.Kind.ToString() ?? (attack.Weapon.Mode == WeaponMode.Direct
                ? result.Method.ToString() : $"{result.Method}/{attack.Weapon.Mode}");
            var dice = new List<string>();
            foreach (var roll in result.Rolls)
            {
                string outcome = roll.FlakNearMiss ? "near miss" : roll.Hit ? "hit" : "miss";
                if (roll.Designation == WeaponRollKind.Flak || roll.FlakNearMiss) outcome = "FLK " + outcome;
                if (roll.Designation == WeaponRollKind.Heat) outcome = "HT " + outcome;
                if (roll.AmmunitionNearHit) outcome = "ammunition near hit";
                else if (roll.Designation == WeaponRollKind.SpecialAmmunition) outcome = "ammunition " + outcome;
                dice.Add($"{roll.First}+{roll.Second} ({roll.First + roll.Second} vs {roll.TargetNumber}, {outcome})");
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
            string ammo = result.AmmunitionChecks.Count == 0 ? "" : " | ammunition critical gates " +
                string.Join(", ", result.AmmunitionChecks.Select(gate => $"{gate.First}+{gate.Second} vs 10"));
            string shared = result.SharedPilotDie.HasValue ? $" | pilot die {result.SharedPilotDie}" : "";
            var weapon = attack.Weapon;
            string modifiers = attack.Physical is { } physical
                ? $"SK {physical.Skill}, attacker {physical.Attacker:+0;-0;0}, target {physical.Target:+0;-0;0}, woods {physical.Woods:+0;-0;0}, cover {physical.Cover:+0;-0;0}, water {physical.Water:+0;-0;0}"
                : $"SK {weapon.Skill}, attacker {weapon.Attacker:+0;-0;0}, target {weapon.Target:+0;-0;0}, range {weapon.DistanceModifier:+0;-0;0}, woods {weapon.Woods:+0;-0;0}, cover {weapon.Cover:+0;-0;0}, water {weapon.Water:+0;-0;0}, secondary {weapon.Secondary:+0;-0;0}, indirect {weapon.IndirectModifier:+0;-0;0}, spotting {weapon.SpottingPenalty:+0;-0;0}";
            var effects = new List<string>();
            int environmental = attack.Physical?.EnvironmentModifier ?? weapon.EnvironmentModifier;
            if (environmental != 0) effects.Add($"environment {environmental:+0;-0}");
            if (weapon.PilotDamageBonus != 0) effects.Add($"SPA damage {weapon.PilotDamageBonus:+0;-0}");
            if (weapon.Marksman) effects.Add("Marksman");
            if (weapon.Sharpshooter) effects.Add("Sharpshooter");
            if (weapon.HumanTro) effects.Add("Human TRO");
            if (attack.Physical?.SwordsmanCritical == true) effects.Add("Swordsman");
            if (!attack.Physical.HasValue && weapon.DefensiveEffects.Length != 0) effects.Add(weapon.DefensiveEffects);
            if (weapon.NarcBonus) effects.Add("Narc");
            if (weapon.RearBonus > 0) effects.Add($"rear +{weapon.RearBonus} damage");
            if (attack.Overheat > 0) effects.Add($"OV +{attack.Overheat}");
            if (result.MinimalHeatDie is { } ht) effects.Add($"HT 0* die {ht}");
            string ruleEffects = effects.Count == 0 ? "" : $"\n{string.Join(" · ", effects)}";
            string defense = result.DamageBeforeDefense != result.TargetDamage
                ? $" | pre-defense damage {result.DamageBeforeDefense} → {result.TargetDamage}" : "";
            if (result.HeatBeforeDefense != result.TargetHeat) defense += $" | pre-defense heat {result.HeatBeforeDefense} → {result.TargetHeat}";
            Log($"{attack.Attacker.Team} {attack.Attacker.Definition.DisplayName} → {target} ({kind}, TN {result.TargetNumber}){shared}\n" +
                $"{modifiers}\n{string.Join(", ", dice)}{minimal}{flak}{hull}{heat}{ammo} | damage {result.TargetDamage}, self {result.SelfDamage} | checks {result.Checks}{selfChecks}{cover}{defense}{ruleEffects}",
                result, string.Join("\n", result.Calculations));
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

        private static Func<int> SeededDie(uint seed) => new SeededBattleDie(seed).Roll;

        private sealed class SeededBattleDie
        {
            private uint state;
            internal SeededBattleDie(uint seed) => state = seed == 0 ? 0x9E3779B9u : seed;
            internal bool Valid => state != 0;
            internal int Roll()
            {
                do
                {
                    state ^= state << 13;
                    state ^= state >> 17;
                    state ^= state << 5;
                } while (state > uint.MaxValue - 3);
                return (int)((state - 1) % 6) + 1;
            }
        }
    }
}
