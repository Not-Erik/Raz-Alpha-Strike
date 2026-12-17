using System;
using System.Collections.Generic;

namespace AlphaStrike.Battlefield
{
    public enum Team { Allied, Enemy }
    public enum AirMovement { None, Vtol, WiGe, Thrust }
    public enum PhysicalAttackIntent { None, Charge, Dfa, Standard, Mel, AntiMech }
    public enum MovementMode { None, Standstill, Ground, Minimum, Immobile, Sprint, Jump }

    public sealed class UnitDefinition
    {
        public string Id { get; }
        public string DisplayName { get; }
        public int GroundMove { get; }
        public int JumpMove { get; }
        public UnitProfile Profile { get; }

        public DamagePotential PrintedWeaponDamage(WeaponRange range) => DamagePotential.Parse(range switch
        {
            WeaponRange.Short => Profile?.ShortDamage,
            WeaponRange.Medium => Profile?.MediumDamage,
            WeaponRange.Long => Profile?.LongDamage,
            _ => null
        });

        public UnitDefinition(string id, string displayName, int groundMove = 0, UnitProfile profile = null, int jumpMove = 0)
        {
            if (string.IsNullOrWhiteSpace(id) || string.IsNullOrWhiteSpace(displayName))
                throw new ArgumentException("Unit definitions require an ID and display name.");
            if (groundMove < 0) throw new ArgumentOutOfRangeException(nameof(groundMove));
            if (jumpMove < 0) throw new ArgumentOutOfRangeException(nameof(jumpMove));
            GroundMove = groundMove;
            JumpMove = profile == null || profile.IsMech || profile.IsInfantry ? jumpMove : 0;
            Profile = profile;
            Id = id;
            DisplayName = displayName;
        }
    }

    public sealed class UnitState
    {
        public UnitDefinition Definition { get; }
        public Team Team { get; }
        public Hex Position { get; private set; }
        public HexDirection Facing { get; private set; }
        public int? Altitude { get; private set; }
        public bool Airborne => Altitude.HasValue;
        public AirMovement AirMovementThisTurn { get; private set; }
        public bool UsedVtolMovement => AirMovementThisTurn == AirMovement.Vtol;
        public bool QualifiesForFlak => Airborne || AirMovementThisTurn is AirMovement.Vtol or AirMovement.WiGe or AirMovement.Thrust;
        internal int LevelOn(Tile tile) => Altitude ?? GroundMovement.Level(tile, Definition.Profile);
        internal void Crash() { Altitude = null; PermanentGroundMove = 0; JumpTmm = 0; }
        public bool HasActed { get; private set; }
        public UnitReadout Readout { get; private set; }
        public int Overheat { get; }
        public int MaxArmor { get; }
        public int MaxStructure { get; }
        public int GroundMove => Math.Max(0, PermanentGroundMove - 2 * (int)Readout.Heat);
        internal int PermanentGroundMove { get; private set; }
        public int JumpMove { get; private set; }
        public int GroundTmm => Math.Max(0, JumpTmm - ((int)Readout.Heat >= 2 ? 1 : 0));
        public int JumpTmm { get; private set; }
        public bool CrewStunned { get; private set; }
        public int MotiveHits { get; private set; }
        private bool stunNextTurn;
        private int weaponHitsBeforeEngine;
        public bool TracksHeat => Definition.Profile?.TracksHeat == true;
        public int WeaponAttackPenalty => (int)Readout.Heat + 2 * Readout.Received(CriticalKind.FireControl);
        public string PilotName { get; }
        public bool IsDestroyed { get; private set; }
        internal bool Lethal => MaxStructure > 0 && Readout.Structure == 0;
        internal void Destroy() { IsDestroyed = true; UpdateReadout(0, 0); }
        internal bool CanMove => CanAttack && (GroundMove > 0 || JumpMove > 0);
        internal bool CanAttack => !IsDestroyed && !CrewStunned && Readout.Heat != HeatStage.Shutdown;
        internal void StunCrew() => stunNextTurn = true;
        internal void ApplyMotiveHit(int roll)
        {
            MotiveHits++;
            if (roll >= 12) { PermanentGroundMove = 0; JumpTmm = 0; }
            else if (roll == 11) HalveMobility();
            else
            {
                PermanentGroundMove = Math.Max(0, PermanentGroundMove - 2);
                JumpTmm = Math.Max(0, JumpTmm - 1);
            }
        }
        public MovementMode Movement { get; private set; }
        public PhysicalAttackIntent MovementAttackIntent { get; private set; }

        internal void ResetActivation()
        {
            CrewStunned = stunNextTurn;
            stunNextTurn = false;
            HasActed = false;
            Movement = MovementMode.None;
            MovementAttackIntent = PhysicalAttackIntent.None;
            AirMovementThisTurn = AirMovement.None;
        }

        internal void ApplyMove(Hex hex, HexDirection facing, MovementMode mode, PhysicalAttackIntent intent = PhysicalAttackIntent.None,
            FlightStep? flight = null)
        {
            Position = hex;
            if (Definition.Profile?.HasFacing != false) Facing = facing;
            HasActed = true;
            Movement = mode;
            MovementAttackIntent = intent;
            if (flight.HasValue)
            {
                Altitude = flight.Value.Altitude;
                if (mode is MovementMode.Ground or MovementMode.Sprint or MovementMode.Minimum)
                    AirMovementThisTurn = AirMovement.Vtol;
            }
        }

        internal UnitState(UnitDefinition definition, Team team, Hex position, HexDirection facing, UnitReadout? snapshot, string pilotName, int? overheatOverride, (int Armor, int Structure)? durabilityOverride, int? altitude)
        {
            Definition = definition;
            Overheat = TracksHeat ? overheatOverride ?? definition.Profile.Overheat : 0;
            PilotName = pilotName ?? "";
            UnitProfile profile = definition.Profile;
            MaxArmor = durabilityOverride?.Armor ?? profile?.Armor ?? 0;
            MaxStructure = durabilityOverride?.Structure ?? profile?.Structure ?? 0;
            Readout = profile == null ? default : snapshot.HasValue
                ? new UnitReadout(profile, snapshot.Value.Armor, snapshot.Value.Structure, snapshot.Value.Heat,
                    snapshot.Value.Received(CriticalKind.Engine), snapshot.Value.Received(CriticalKind.FireControl),
                    snapshot.Value.Received(CriticalKind.Movement), snapshot.Value.Received(CriticalKind.Weapon), MaxArmor, MaxStructure)
                : new UnitReadout(profile, MaxArmor, MaxStructure, maxArmor: MaxArmor, maxStructure: MaxStructure);
            PermanentGroundMove = definition.GroundMove;
            JumpMove = definition.JumpMove;
            JumpTmm = profile?.Tmm ?? 0;
            for (int i = 0; i < Readout.Received(CriticalKind.Movement); i++) HalveMobility();
            if (profile?.IsVehicle == true && Readout.Received(CriticalKind.Engine) > 0) ApplyVehicleEngine();
            IsDestroyed = Lethal || Readout.Received(CriticalKind.Engine) >= 2;
            Team = team;
            Position = position;
            Facing = facing;
            Altitude = altitude;
        }
        private void HalveMobility()
        {
            PermanentGroundMove = Math.Max(0, Math.Min(PermanentGroundMove / 2, PermanentGroundMove - 2));
            JumpMove = Math.Max(0, Math.Min(JumpMove / 2, JumpMove - 2));
            JumpTmm /= 2;
        }

        private void ApplyVehicleEngine()
        {
            PermanentGroundMove /= 2;
            JumpTmm /= 2;
            weaponHitsBeforeEngine = Readout.Received(CriticalKind.Weapon);
        }

        private static DamagePotential ReduceDamage(DamagePotential value, int hits) => hits == 0
            ? value : new DamagePotential(Math.Max(0, value.Points - hits), value.Points == hits);

        public DamagePotential WeaponDamage(WeaponRange range) => EffectiveWeaponDamage(Definition.PrintedWeaponDamage(range));

        public DamagePotential AbilityDamage(string code, WeaponRange range) =>
            EffectiveWeaponDamage(Definition.Profile?.RangeAbility(code, range) ?? default);

        private DamagePotential EffectiveWeaponDamage(DamagePotential printed)
        {
            int hits = Readout.Received(CriticalKind.Weapon);
            if (Definition.Profile?.IsVehicle != true || Readout.Received(CriticalKind.Engine) == 0)
                return ReduceDamage(printed, hits);
            var beforeEngine = ReduceDamage(printed, weaponHitsBeforeEngine);
            return ReduceDamage(new DamagePotential(beforeEngine.Points / 2), hits - weaponHitsBeforeEngine);
        }

        internal void UpdateReadout(int armor, int structure, HeatStage? heat = null, CriticalKind? critical = null)
        {
            if (Definition.Profile == null) return;
            if (critical == CriticalKind.Movement) HalveMobility();
            if (critical == CriticalKind.Engine && Definition.Profile.IsVehicle && Readout.Received(CriticalKind.Engine) == 0)
                ApplyVehicleEngine();
            int Count(CriticalKind kind) => Readout.Received(kind) + (critical == kind ? 1 : 0);
            Readout = new UnitReadout(Definition.Profile, armor, structure, heat ?? Readout.Heat,
                Count(CriticalKind.Engine), Count(CriticalKind.FireControl), Count(CriticalKind.Movement), Count(CriticalKind.Weapon), MaxArmor, MaxStructure);
        }
    }

    public sealed class UnitRoster
    {
        private readonly BattlefieldMap map;
        private readonly Dictionary<Hex, UnitState> occupancy = new();
        public UnitState Selected { get; private set; }
        internal int Revision { get; private set; }
        private BattleTurn turn;
        private MovementPlan stagedApproach;
        internal IEnumerable<UnitState> Units => occupancy.Values;
        internal bool Owns(UnitState unit) => TryGet(unit.Position, out var occupant) && occupant == unit;

        internal void Attach(BattleTurn value)
        {
            if (turn != null) throw new InvalidOperationException("Roster already has a turn manager.");
            turn = value;
            Revision++;
        }

        internal void ResetActivations()
        {
            foreach (var unit in Units) unit.ResetActivation();
            Revision++;
        }

        internal bool Hold(UnitState unit)
        {
            if (stagedApproach != null || !CanPlan(unit) || turn == null) return false;
            unit.ApplyMove(unit.Position, unit.Facing, MovementMode.Standstill);
            Revision++;
            turn.Moved(unit);
            return true;
        }

        public UnitRoster(BattlefieldMap map) => this.map = map ?? throw new ArgumentNullException(nameof(map));

        public bool TryPlace(UnitDefinition definition, Team team, Hex position, HexDirection facing, out UnitState unit, UnitReadout? snapshot = null, string pilotName = null, int? overheatOverride = null, (int Armor, int Structure)? durabilityOverride = null, int? altitude = null)
        {
            unit = null;
            if (definition == null || !map.Contains(position) || occupancy.ContainsKey(position) ||
                (definition.Profile != null && !definition.Profile.SupportsGroundBattle) ||
                (altitude.HasValue ? definition.Profile?.IsVtol != true || altitude.Value <= VtolRoutes.Clearance(map[position]) :
                    !GroundMovement.CanOccupy(map[position], definition.Profile)) ||
                (uint)facing >= 6 || (uint)team >= 2) return false;
            unit = new UnitState(definition, team, position, facing, snapshot, pilotName, overheatOverride, durabilityOverride, altitude);
            occupancy.Add(position, unit);
            Revision++;
            return true;
        }

        internal void RemoveDestroyed(UnitState unit)
        {
            if (!unit.IsDestroyed || !Owns(unit)) return;
            occupancy.Remove(unit.Position);
            if (Selected == unit) Selected = null;
            Revision++;
        }

        internal BattlefieldMap Map => map;
        internal BattleTurn Turn => turn;

        public bool TryGet(Hex position, out UnitState unit) => occupancy.TryGetValue(position, out unit);

        public string MovementReason(UnitState unit, MovementMode mode)
        {
            if (!CanPlan(unit)) return "Select an eligible unit on the acting side.";
            switch (mode)
            {
                case MovementMode.Standstill: return null;
                case MovementMode.Ground: return unit.GroundMove > 0 ? null : "No ground movement remaining.";
                case MovementMode.Sprint:
                    if (unit.GroundMove == 0) return "No ground movement remaining.";
                    return turn?.SprintingEnabled == true ? null : "Sprinting is disabled for this battle.";
                case MovementMode.Jump:
                    if (unit.JumpMove < 2) return "No jump allowance for a full hex.";
                    Tile start = map[unit.Position];
                    return GroundMovement.WaterDepth(start, unit.Definition.Profile) > 0 ? "Cannot jump out of depth-1 or deeper water." : null;
                default: return "This movement mode is unavailable.";
            }
        }

        public MovementPlan BeginMovement(UnitState unit, MovementMode mode = MovementMode.Ground, bool verticalOnly = false)
        {
            if (stagedApproach != null || mode == MovementMode.Standstill || MovementReason(unit, mode) != null) return null;
            if (verticalOnly && (mode != MovementMode.Ground || unit.Definition.Profile?.IsVtol != true)) return null;
            int allowance = mode == MovementMode.Jump ? unit.JumpMove : unit.GroundMove;
            if (mode == MovementMode.Sprint) allowance += allowance / 2 + allowance % 2;
            return new MovementPlan(this, map, unit, allowance, mode, verticalOnly);
        }

        internal bool CanPlan(UnitState unit) => unit != null && Owns(unit) && !unit.HasActed && unit.CanMove &&
            (turn != null ? turn.CanMove(unit) : unit.Team == Team.Allied);

        internal bool ReserveApproach(MovementPlan plan)
        {
            if (stagedApproach != null || !CanPlan(plan.Unit)) return false;
            stagedApproach = plan;
            return true;
        }

        internal bool Commit(MovementPlan plan, Hex destination, HexDirection facing)
        {
            var unit = plan.Unit;
            if ((stagedApproach != null && stagedApproach != plan) ||
                !CanPlan(unit) || !plan.CanCommit(destination)) return false;
            if (plan.AttackIntent != PhysicalAttackIntent.None &&
                (turn == null || !plan.TryLockedAttack(facing, out var attack) ||
                    !turn.QueueMovementAttack(unit, plan.AttackTarget, attack))) return false;
            stagedApproach = null;
            occupancy.Remove(unit.Position);
            unit.ApplyMove(destination, facing, plan.CommittedMode, plan.CommittedIntent, plan.FlightDestination);
            occupancy.Add(destination, unit);
            Revision++;
            if (plan.CrashLanding) turn?.CrashDuringMovement(unit);
            turn?.Moved(unit);
            if (plan.AttackTarget != null) turn.RecordMovementAttack(unit, plan.AttackTarget);
            return true;
        }

        public bool Select(UnitState unit)
        {
            if (unit != null && (!TryGet(unit.Position, out var occupant) || occupant != unit)) return false;
            Selected = unit;
            return true;
        }
    }
}
