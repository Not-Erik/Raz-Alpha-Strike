using System;
using System.Collections.Generic;
using System.Linq;

namespace AlphaStrike.Battlefield
{
    public enum Team { Allied, Enemy }
    public enum AirMovement { None, Vtol, WiGe, Thrust }
    public enum PhysicalAttackIntent { None, Charge, Dfa, Standard, Mel, AntiMech }
    public enum MovementMode { None, Standstill, Ground, Minimum, Immobile, Sprint, Jump, Swim }

    public sealed class UnitDefinition
    {
        public string Id { get; }
        public string DisplayName { get; }
        public int GroundMove { get; }
        public int JumpMove { get; }
        public int SwimMove { get; }
        public UnitProfile Profile { get; private set; }
        [field: CheckpointOptional] public CampaignUnitCondition? CampaignCondition { get; private set; }
        public bool CampaignUnrearmed { get; private set; }
        public TransportCapacity Transport { get; }
        public SpecialMunitions Munitions { get; private set; }
        public ArtilleryAmmo ArtilleryAmmunition { get; private set; }
        public string Network { get; }
        public IReadOnlyList<ArtilleryProfile> Artillery { get; private set; }
        public string VisualAsset { get; private set; }
        public string VisualPaint { get; private set; }

        public UnitDefinition WithCampaignCondition(CampaignUnitCondition condition)
        {
            var copy = (UnitDefinition)MemberwiseClone();
            copy.CampaignCondition = condition;
            return copy;
        }

        public UnitDefinition WithVisual(string asset, string paint)
        {
            var copy = (UnitDefinition)MemberwiseClone();
            copy.VisualAsset = asset;
            copy.VisualPaint = paint;
            return copy;
        }

        public UnitDefinition WithCampaignSupply(bool standardLoaded, SpecialMunitions munitions, ArtilleryAmmo artillery)
        {
            var copy = (UnitDefinition)MemberwiseClone();
            copy.CampaignUnrearmed = !standardLoaded && Profile != null && !Profile.HasAbility("ENE");
            copy.Munitions = copy.CampaignUnrearmed ? SpecialMunitions.None : munitions;
            copy.ArtilleryAmmunition = copy.CampaignUnrearmed ? ArtilleryAmmo.Standard : artillery;
            if (!copy.CampaignUnrearmed) return copy;
            var armed = Profile;
            copy.Profile = new UnitProfile(armed.Variant, armed.Kind, armed.IsPrototype, armed.Pv, armed.Skill, armed.Size,
                armed.Tmm, armed.ShortDamage, armed.MediumDamage, armed.LongDamage, armed.Overheat, armed.Armor, armed.Structure,
                armed.Sua.Where(tag => !CampaignMaintenanceRules.RequiresAmmo(tag.Code)).ToArray(), armed.Spa.ToArray(), armed.Motive);
            copy.Artillery = ArtilleryProfile.From(copy.Profile);
            return copy;
        }

        public DamagePotential PrintedWeaponDamage(WeaponRange range) => DamagePotential.Parse(range switch
        {
            WeaponRange.Short => Profile?.ShortDamage,
            WeaponRange.Medium => Profile?.MediumDamage,
            WeaponRange.Long => Profile?.LongDamage,
            _ => null
        });

        public UnitDefinition(string id, string displayName, int groundMove = 0, UnitProfile profile = null, int jumpMove = 0, decimal cargoConvertedToInfantry = 0,
            SpecialMunitions munitions = SpecialMunitions.None, string network = null,
            ArtilleryAmmo artilleryAmmunition = ArtilleryAmmo.Standard, int? swimMove = null)
        {
            if (string.IsNullOrWhiteSpace(id) || string.IsNullOrWhiteSpace(displayName))
                throw new ArgumentException("Unit definitions require an ID and display name.");
            if (groundMove < 0) throw new ArgumentOutOfRangeException(nameof(groundMove));
            if (jumpMove < 0) throw new ArgumentOutOfRangeException(nameof(jumpMove));
            if (swimMove < 0) throw new ArgumentOutOfRangeException(nameof(swimMove));
            GroundMove = groundMove;
            SwimMove = profile?.HasAbility("UMU") == true ? swimMove ?? groundMove : 0;
            JumpMove = profile == null || profile.IsMech || profile.IsInfantry ? jumpMove : 0;
            Profile = profile;
            Transport = new TransportCapacity(profile, cargoConvertedToInfantry);
            Munitions = munitions;
            ArtilleryAmmunition = artilleryAmmunition;
            Network = network;
            Artillery = ArtilleryProfile.From(profile);
            Id = id;
            DisplayName = displayName;
        }
    }

    public sealed class UnitState
    {
        public int DeploymentSlot { get; internal set; } = -1;
        public MissionGroup? DeploymentGroup { get; internal set; }
        public UnitDefinition Definition { get; }
        public Team Team { get; }
        private Hex position;
        public Hex Position => Carrier?.Position ?? position;
        private readonly List<UnitState> passengers = new();
        public IReadOnlyList<UnitState> Passengers { get; }
        public UnitState Carrier { get; private set; }
        public ElectronicMode ElectronicMode { get; internal set; }
        public Team? NarcMarkedBy { get; internal set; }
        public TransportBay Bay { get; private set; }
        public bool DroppedThisTurn { get; private set; }
        internal bool LoadedThisTurn { get; private set; }
        internal int MechDoorUses { get; private set; }

        public UnitState ExternalPassenger => passengers.Find(unit => unit.Bay == TransportBay.External && !unit.IsDestroyed);
        public decimal UsedInfantryCapacity
        {
            get
            {
                decimal used = 0;
                foreach (var passenger in passengers)
                    if (passenger.Bay == TransportBay.Infantry) used += passenger.Definition.Transport.CargoRequirement;
                return used;
            }
        }
        public int UsedMechCapacity
        {
            get
            {
                int used = 0;
                foreach (var passenger in passengers) if (passenger.Bay == TransportBay.Mech) used++;
                return used;
            }
        }
        private int TransportMovePenalty => ExternalPassenger?.Definition.Profile?.HasAbility("XMEC") == true &&
            Definition.Profile?.HasAbility("OMNI") != true ? 2 : 0;

        internal void Board(UnitState carrier, TransportBay bay)
        {
            Carrier = carrier;
            Bay = bay;
            HasActed = true;
            carrier.passengers.Add(this);
            carrier.LoadedThisTurn = true;
            if (bay == TransportBay.Mech) carrier.MechDoorUses++;
        }

        internal void Leave(Hex destination, bool dropped)
        {
            if (Bay == TransportBay.Mech) Carrier.MechDoorUses++;
            Carrier.passengers.Remove(this);
            Carrier = null;
            position = destination;
            Movement = MovementMode.Minimum;
            HasActed = true;
            DroppedThisTurn = dropped;
        }
        public HexDirection Facing { get; private set; }
        public int? Altitude { get; private set; }
        public bool Airborne => Altitude.HasValue;
        public AirMovement AirMovementThisTurn { get; private set; }
        public bool UsedVtolMovement => AirMovementThisTurn == AirMovement.Vtol;
        public bool QualifiesForFlak => Airborne || AirMovementThisTurn is AirMovement.Vtol or AirMovement.WiGe or AirMovement.Thrust;
        public BuildingPosition BuildingPosition { get; internal set; }
        public int BuildingFloor { get; internal set; }
        public int? BridgeDeckLevel { get; internal set; }
        public bool OnBridgeDeck => BridgeDeckLevel.HasValue;
        public int? SubmergedLevel { get; internal set; }
        internal bool IsInteriorInfantry => BuildingPosition == BuildingPosition.Interior && Definition.Profile?.IsInfantry == true;
        public int LevelOn(Tile tile) => Altitude ?? BridgeDeckLevel ?? SubmergedLevel ?? (GroundMovement.Level(tile, Definition.Profile) + BuildingFloor);
        internal int WaterDepthOn(Tile tile) => OnBridgeDeck || Airborne ? 0 : SubmergedLevel is { } level && tile.TerrainId == "water"
            ? tile.WaterSurface - level : GroundMovement.WaterDepth(tile, Definition.Profile);
        internal void Crash() { Altitude = null; PermanentGroundMove = 0; JumpTmm = 0; }
        public bool HasActed { get; private set; }
        public UnitReadout Readout { get; private set; }
        public int Overheat { get; }
        public int MaxArmor { get; }
        public int MaxStructure { get; }
        internal BattlefieldMap EnvironmentMap { get; set; }
        internal BattlefieldEnvironment Environment => EnvironmentMap?.Environment;
        internal bool EnvironmentSheltered => Environment?.Sheltered(this, EnvironmentMap[Position]) == true;
        public bool Searchlight { get; internal set; }
        internal bool WindMoveOnly { get; set; }
        internal int GravityOveruse { get; set; }
        internal bool FireExposure { get; set; }
        internal int NormalGroundMove => NormalGroundMoveAt(Readout.Heat);
        public int GroundMove => GroundMoveAt(Readout.Heat);
        private int EffectiveGroundMove => EffectiveGroundMoveAt(Readout.Heat);
        internal int GroundMoveAt(HeatStage heat)
        {
            int move = NormalGroundMoveAt(heat);
            return Environment?.AdjustMove(this, move, false) ?? move;
        }
        private int NormalGroundMoveAt(HeatStage heat)
        {
            int move = EffectiveGroundMoveAt(heat);
            return move + (move > 0 && (HasSpa(PilotAbility.SpeedDemon) || HasSpa(PilotAbility.FootCavalry)) ? 2 : 0);
        }
        private int EffectiveGroundMoveAt(HeatStage heat) =>
            Math.Max(0, PermanentGroundMove - 2 * (int)heat - TransportMovePenalty + TsmMoveBonus(heat) -
                (EnvironmentMap?.CommandBattle?.Mission?.CargoOn(this) > 0 ? 2 : 0));
        internal int SprintAllowance => SprintMove(GroundMove, Environment?.AdjustMove(this, EffectiveGroundMove, false) ?? EffectiveGroundMove);
        internal int MovementWithoutGravity(MovementMode mode)
        {
            int Adjust(int inches, bool jump = false) => Environment?.AdjustMove(this, inches, jump, applyGravity: false) ?? inches;
            return mode == MovementMode.Jump ? Adjust(NormalJumpMove, true) :
                mode == MovementMode.Sprint ? SprintMove(Adjust(NormalGroundMove), Adjust(EffectiveGroundMove)) : Adjust(NormalGroundMove);
        }

        private int SprintMove(int standard, int speedDemonMove)
        {
            bool speedDemon = HasSpa(PilotAbility.SpeedDemon);
            int basis = speedDemon ? speedDemonMove : standard;
            return basis + (basis / 2 + basis % 2) + (basis > 0 && speedDemon ? 4 : 0);
        }
        public bool HullDown { get; internal set; }
        internal int HullDownMovementCost => Definition.Profile?.IsInfantry == true ? 2 : 4;
        internal DamagePotential ModifyHullDownDamage(DamagePotential damage)
        {
            if (!HullDown || !damage.Present) return damage;
            return Definition.Profile.IsMech ? new DamagePotential(Math.Max(0, damage.Points - 1), damage.Points <= 1) :
                Definition.Profile.IsVehicle ? damage : new DamagePotential(damage.Points / 2);
        }
        public bool HitTheDeck { get; internal set; }
        public bool DiggingIn { get; internal set; }
        public bool HasStationaryDefense => HullDown || HitTheDeck || InFieldworks;
        public bool InFieldworks => Definition.Profile?.IsInfantry == true && Carrier == null && !Airborne &&
            !OnBridgeDeck && EnvironmentMap?.FieldworkAt(Position) == true;
        public bool PilotAbilitiesEnabled { get; private set; }
        public bool HumanTroSpent { get; private set; }
        public bool StationaryThisTurn => (Movement is MovementMode.None or MovementMode.Standstill) && AirMovementThisTurn == AirMovement.None;
        public bool HasSpa(PilotAbility ability) => PilotAbilitiesEnabled &&
            ((Definition.Profile?.PilotTraining.ActiveAbilities ?? PilotAbility.None) & ability) != 0;
        internal void SpendHumanTro() => HumanTroSpent = true;
        private int TsmMoveBonus(HeatStage heat) => heat != HeatStage.Cool && Definition.Profile?.HasAbility("TSM") == true
            ? heat == HeatStage.One ? 4 : 2 : 0;
        internal int PermanentGroundMove { get; private set; }
        private int permanentJumpMove, permanentSwimMove;
        public int SwimMove => Math.Max(0, permanentSwimMove - TransportMovePenalty);
        internal int SubmersibleTmmModifier => Definition.Profile == null ? 0 :
            Definition.Profile.RangeAbility("SUBS", WeaponRange.Short).Points - Definition.Profile.RangeAbility("SUBW", WeaponRange.Short).Points;
        public int SwimTmm => Math.Max(0, GroundTmm + SubmersibleTmmModifier);
        internal int NormalJumpMove => Math.Max(0, permanentJumpMove - TransportMovePenalty);
        public int JumpMove => Environment?.AdjustMove(this, NormalJumpMove, true) ?? NormalJumpMove;
        public int GroundTmm => GroundTmmAt(Readout.Heat);
        internal int GroundTmmAt(HeatStage heat) => Math.Max(0, JumpTmm - ((int)heat >= 2 ? 1 : 0));
        public int JumpTmm { get; private set; }
        public bool CrewStunned { get; private set; }
        public int MotiveHits { get; private set; }
        private bool stunNextTurn;
        private bool pulseNextTurn;
        public bool MagneticPulseActive { get; private set; }
        private int weaponHitsBeforeEngine;
        internal bool StealthEnabled { get; set; } = true;
        public bool StealthActive => Definition.Profile is { } profile && profile.HasAbility("STL") &&
            (profile.IsInfantry || StealthEnabled && ElectronicRules.Online(this));
        internal bool SelfJammed => StealthActive && Definition.Profile.IsInfantry == false;

        public bool TracksHeat => Definition.Profile?.TracksHeat == true;
        public int WeaponAttackPenalty => WeaponAttackPenaltyAt(Readout.Heat);
        internal int WeaponAttackPenaltyAt(HeatStage heat) =>
            (int)heat + 2 * Readout.Received(CriticalKind.FireControl) + (MagneticPulseActive ? 1 : 0);
        public BattlePilot Pilot { get; }
        public string PilotName { get; }
        public bool IsDestroyed { get; private set; }
        public bool Routed { get; internal set; }
        public bool Withdrawn { get; internal set; }
        public bool Bogged { get; internal set; }
        internal int QuicksandDepth { get; set; }
        internal bool MaySink { get; set; }
        internal bool MagmaExposure { get; set; }
        public bool Withdrawing => EnvironmentMap?.CommandBattle?.RequiresWithdrawal(this) == true;
        internal bool HasCommand(CommandAbility ability) => EnvironmentMap?.CommandBattle?.HasCommand(Team, ability) == true;
        internal bool Berserk => EnvironmentMap?.CommandBattle?.IsBerserk(Team) == true;
        public bool ArmorAbilitiesActive { get; internal set; }
        public bool ArmoredComponentsSpent { get; internal set; }
        internal bool Lethal => MaxStructure > 0 && Readout.Structure == 0;
        [field: CheckpointOptional] public TacticalLoss LossCause { get; private set; }
        [field: CheckpointOptional] public bool SufferedCrewStun { get; private set; }
        internal void Destroy(TacticalLoss cause = TacticalLoss.None)
        {
            if (LossCause == TacticalLoss.None) LossCause = cause;
            IsDestroyed = true;
            UpdateReadout(0, 0);
        }
        internal void MarkCrashLoss() { if (IsDestroyed) LossCause = TacticalLoss.Crash; }
        public CampaignUnitCondition TrackCondition() => new()
        {
            Armor = MaxArmor - Readout.Armor, Structure = MaxStructure - Readout.Structure,
            Engine = Readout.Received(CriticalKind.Engine), FireControl = Readout.Received(CriticalKind.FireControl),
            Movement = Readout.Received(CriticalKind.Movement), Weapon = Readout.Received(CriticalKind.Weapon), Motive = MotiveHits,
            HasMobility = true, Ground = PermanentGroundMove, Jump = permanentJumpMove, Swim = permanentSwimMove,
            JumpTmm = JumpTmm, WeaponHitsBeforeEngine = weaponHitsBeforeEngine
        };
        internal bool CanMove => CanAttack && (SubmergedLevel.HasValue ? SwimMove > 0 :
            GroundMove > 0 || JumpMove > 0 || SwimMove > 0 && EnvironmentMap?[Position].TerrainId == "water");
        internal bool CanAttack => Carrier == null && !IsDestroyed && !Withdrawn && !CrewStunned && Readout.Heat != HeatStage.Shutdown;
        internal void StunCrew() { stunNextTurn = true; SufferedCrewStun = true; }
        internal void ScheduleMagneticPulse() => pulseNextTurn = true;
        internal void ApplyMotiveHit(int roll)
        {
            MotiveHits++;
            if (roll >= 12) { PermanentGroundMove = 0; permanentSwimMove = 0; JumpTmm = 0; }
            else if (roll == 11) HalveMobility();
            else
            {
                PermanentGroundMove = Math.Max(0, PermanentGroundMove - 2);
                permanentSwimMove = Math.Max(0, permanentSwimMove - 2);
                JumpTmm = Math.Max(0, JumpTmm - 1);
            }
        }
        public MovementMode Movement { get; private set; }
        [field: CheckpointOptional] internal bool NimbleMove { get; private set; }
        public PhysicalAttackIntent MovementAttackIntent { get; private set; }

        internal void Face(HexDirection facing) => Facing = facing;

        internal void ResetActivation()
        {
            CrewStunned = stunNextTurn;
            stunNextTurn = false;
            MagneticPulseActive = pulseNextTurn;
            pulseNextTurn = false;
            HasActed = false;
            LoadedThisTurn = false;
            DroppedThisTurn = false;
            MechDoorUses = 0;
            Movement = MovementMode.None;
            NimbleMove = false;
            MovementAttackIntent = PhysicalAttackIntent.None;
            AirMovementThisTurn = AirMovement.None;
        }

        internal void ApplyMove(Hex hex, HexDirection facing, MovementMode mode, PhysicalAttackIntent intent = PhysicalAttackIntent.None,
            FlightStep? flight = null)
        {
            if (!position.Equals(hex) || flight.HasValue && flight.Value.Altitude != Altitude)
            {
                HitTheDeck = false;
                HullDown = false;
            }
            position = hex;
            if (Definition.Profile?.HasFacing != false) Facing = facing;
            HasActed = true;
            Movement = mode;
            NimbleMove = false;
            MovementAttackIntent = intent;
            if (flight.HasValue)
            {
                Altitude = flight.Value.Altitude;
                if (mode is MovementMode.Ground or MovementMode.Sprint or MovementMode.Minimum)
                    AirMovementThisTurn = AirMovement.Vtol;
            }
        }

        // This projection shares read-only profile and passenger data. Never register it with a roster.
        internal UnitState ProjectMovement(MovementPlan plan, HexDirection facing)
        {
            var projected = (UnitState)MemberwiseClone();
            if (plan == null) projected.ApplyMove(Position, facing, MovementMode.Standstill);
            else projected.ApplyPlannedMove(plan, plan.Destination, facing);
            return projected;
        }

        internal void ApplyPlannedMove(MovementPlan plan, Hex destination, HexDirection facing)
        {
            ApplyMove(destination, facing, plan.CommittedMode, plan.CommittedIntent, plan.FlightDestination);
            NimbleMove = !plan.VerticalOnly && EnvironmentMap.CommandBattle?.UsesNimble(plan.Unit, plan.CommittedMode) == true;
            BridgeDeckLevel = plan.DestinationBridgeLevel;
            if (plan.IsSwimming)
            {
                int? level = plan.LockedBridge[^1].Altitude;
                if (SubmergedLevel != level) HitTheDeck = false;
                SubmergedLevel = level;
            }
            else if (plan.CommittedMode != MovementMode.Standstill) SubmergedLevel = null;
            var building = EnvironmentMap.BuildingAt(plan.Destination);
            BuildingFloor = building is { Collapsed: false } && !Airborne && !OnBridgeDeck
                ? plan.DestinationBuildingLevel : 0;
            BuildingPosition = building is not { Collapsed: false } || Airborne || OnBridgeDeck
                ? BuildingPosition.Ground
                : BuildingFloor == building.Height ? BuildingPosition.Roof : BuildingPosition.Interior;
        }

        internal UnitState(UnitDefinition definition, Team team, Hex position, HexDirection facing, UnitReadout? snapshot,
            string pilotName, int? overheatOverride, (int Armor, int Structure)? durabilityOverride, int? altitude, bool pilotAbilities, BattlePilot pilot)
        {
            Definition = definition;
            PilotAbilitiesEnabled = pilotAbilities;
            Passengers = passengers.AsReadOnly();
            Overheat = TracksHeat ? overheatOverride ?? definition.Profile.Overheat : 0;
            Pilot = pilot;
            PilotName = pilot?.DisplayName ?? pilotName ?? "";
            UnitProfile profile = definition.Profile;
            MaxArmor = durabilityOverride?.Armor ?? profile?.Armor ?? 0;
            MaxStructure = durabilityOverride?.Structure ?? profile?.Structure ?? 0;
            snapshot ??= definition.CampaignCondition?.Readout(profile);
            Readout = profile == null ? default : snapshot.HasValue
                ? new UnitReadout(profile, snapshot.Value.Armor, snapshot.Value.Structure, snapshot.Value.Heat,
                    snapshot.Value.Received(CriticalKind.Engine), snapshot.Value.Received(CriticalKind.FireControl),
                    snapshot.Value.Received(CriticalKind.Movement), snapshot.Value.Received(CriticalKind.Weapon), MaxArmor, MaxStructure)
                : new UnitReadout(profile, MaxArmor, MaxStructure, maxArmor: MaxArmor, maxStructure: MaxStructure);
            ArmorAbilitiesActive = Readout.Armor > 0;
            InitializeMobility();
            if (definition.CampaignCondition is { } carry)
            {
                MotiveHits = carry.Motive;
                if (carry.HasMobility)
                {
                    (PermanentGroundMove, permanentJumpMove, permanentSwimMove, JumpTmm, weaponHitsBeforeEngine) =
                        (carry.Ground, carry.Jump, carry.Swim, carry.JumpTmm, carry.WeaponHitsBeforeEngine);
                }
            }
            IsDestroyed = Lethal || Readout.Received(CriticalKind.Engine) >= 2;
            Team = team;
            this.position = position;
            Facing = facing;
            Altitude = altitude;
        }

        internal void SetPilotRules(bool enabled)
        {
            if (PilotAbilitiesEnabled == enabled) return;
            PilotAbilitiesEnabled = enabled;
            if ((Definition.Profile?.PilotTraining.ActiveAbilities & PilotAbility.Hopper) == PilotAbility.Hopper)
                InitializeMobility();
        }

        private void InitializeMobility()
        {
            PermanentGroundMove = Definition.GroundMove;
            permanentJumpMove = Definition.JumpMove;
            permanentSwimMove = Definition.SwimMove;
            JumpTmm = Definition.Profile?.Tmm ?? 0;
            for (int i = HasSpa(PilotAbility.Hopper) ? 1 : 0; i < Readout.Received(CriticalKind.Movement); i++) HalveMobility();
            if (Definition.Profile?.IsVehicle == true && Readout.Received(CriticalKind.Engine) > 0) ApplyVehicleEngine();
        }
        private void HalveMobility()
        {
            PermanentGroundMove = Math.Max(0, Math.Min(PermanentGroundMove / 2, PermanentGroundMove - 2));
            permanentJumpMove = Math.Max(0, Math.Min(permanentJumpMove / 2, permanentJumpMove - 2));
            permanentSwimMove = Math.Max(0, Math.Min(permanentSwimMove / 2, permanentSwimMove - 2));
            JumpTmm /= 2;
        }

        private void ApplyVehicleEngine()
        {
            PermanentGroundMove /= 2;
            permanentSwimMove /= 2;
            JumpTmm /= 2;
            weaponHitsBeforeEngine = Readout.Received(CriticalKind.Weapon);
        }

        private static DamagePotential ReduceDamage(DamagePotential value, int hits) => hits == 0
            ? value : new DamagePotential(Math.Max(0, value.Points - hits), value.Points == hits);

        public DamagePotential WeaponDamage(WeaponRange range) => EffectiveWeaponDamage(Definition.PrintedWeaponDamage(range));

        public DamagePotential AbilityDamage(string code, WeaponRange range) =>
            EffectiveWeaponDamage(Definition.Profile?.RangeAbility(code, range) ?? default);

        internal DamagePotential EffectiveWeaponDamage(DamagePotential printed) => EffectiveWeaponDamage(printed, out _);

        internal DamagePotential EffectiveWeaponDamage(DamagePotential printed,
            out (int Before, DamagePotential BeforeHalving, DamagePotential Halved, int After)? engineSteps)
        {
            var damage = DamageBeforeSupply(printed, out engineSteps);
            return Definition.CampaignUnrearmed ? CampaignMaintenanceRules.UnrearmedDamage(damage) : damage;
        }

        internal DamagePotential PhysicalWeaponReference(WeaponRange range) =>
            DamageBeforeSupply(Definition.PrintedWeaponDamage(range), out _);

        private DamagePotential DamageBeforeSupply(DamagePotential printed,
            out (int Before, DamagePotential BeforeHalving, DamagePotential Halved, int After)? engineSteps)
        {
            engineSteps = null;
            int hits = Readout.Received(CriticalKind.Weapon);
            if (Definition.Profile?.IsVehicle != true || Readout.Received(CriticalKind.Engine) == 0)
                return ReduceDamage(printed, hits);
            var beforeEngine = ReduceDamage(printed, weaponHitsBeforeEngine);
            var halved = new DamagePotential(beforeEngine.Points / 2);
            int after = hits - weaponHitsBeforeEngine;
            engineSteps = (weaponHitsBeforeEngine, beforeEngine, halved, after);
            return ReduceDamage(halved, after);
        }

        internal void UpdateReadout(int armor, int structure, HeatStage? heat = null, CriticalKind? critical = null)
        {
            if (Definition.Profile == null) return;
            if (critical == CriticalKind.Movement && (!HasSpa(PilotAbility.Hopper) || Readout.Received(CriticalKind.Movement) > 0))
                HalveMobility();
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
        private readonly List<UnitState> allUnits = new();
        public UnitState Selected { get; private set; }
        internal int Revision { get; private set; }
        internal void BuildingCollapsed() => Revision++;
        private BattleTurn turn;
        private MovementPlan stagedApproach;
        internal bool CheckpointHasApproach => stagedApproach != null;
        internal bool ValidCheckpoint(BattleTurn owner) => ReferenceEquals(turn, owner) && ReferenceEquals(map.CommandBattle, owner) &&
            allUnits.All(unit => unit != null && unit.Definition != null && (uint)unit.Team < 2 &&
                (uint)unit.Facing < 6 && ReferenceEquals(unit.EnvironmentMap, map)) &&
            occupancy.All(item => map.Contains(item.Key) && item.Value != null && item.Value.Position.Equals(item.Key) && allUnits.Contains(item.Value));
        internal IEnumerable<UnitState> Units => occupancy.Values;
        internal IReadOnlyList<UnitState> AllUnits => allUnits;
        internal bool Owns(UnitState unit) => TryGet(unit.Position, out var occupant) && occupant == unit;

        internal void Attach(BattleTurn value)
        {
            if (turn != null) throw new InvalidOperationException("Roster already has a turn manager.");
            turn = value;
            foreach (var unit in allUnits) unit.SetPilotRules(turn.PilotAbilitiesEnabled);
            Revision++;
        }

        internal void ResetActivations()
        {
            foreach (var unit in allUnits) unit.ResetActivation();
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

        public UnitRoster(BattlefieldMap map)
        {
            this.map = map ?? throw new ArgumentNullException(nameof(map));
            map.EnvironmentUnits = allUnits;
        }

        private static bool MatchesPilot(UnitProfile profile, BattlePilot pilot)
        {
            if (profile == null || profile.Skill != pilot.Skill || profile.Spa.Count != pilot.Abilities.Count)
                return false;
            for (int i = 0; i < profile.Spa.Count; i++)
                if (profile.Spa[i]?.Code != pilot.Abilities[i]?.Code) return false;
            return true;
        }

        public bool TryPlace(UnitDefinition definition, Team team, Hex position, HexDirection facing, out UnitState unit, UnitReadout? snapshot = null, string pilotName = null, int? overheatOverride = null, (int Armor, int Structure)? durabilityOverride = null, int? altitude = null, bool onBridgeDeck = false, int? deckLevel = null, BattlePilot pilot = null)
        {
            unit = null;
            if (pilot != null && !MatchesPilot(definition?.Profile, pilot)) return false;
            var bridge = map.LiveBridgeAt(position, deckLevel);
            if (deckLevel.HasValue) onBridgeDeck = true;
            if (onBridgeDeck && (bridge == null || altitude.HasValue || definition?.Profile?.IsVtol == true ||
                (definition?.Profile?.Size ?? 1) > bridge.MaximumSize)) return false;
            if (definition?.Profile?.IsVtol == true && map.Contains(position) && altitude == VtolRoutes.Surface(map[position]))
                altitude = null;
            if (definition == null || !map.Contains(position) || occupancy.ContainsKey(position) ||
                (definition.Profile != null && !definition.Profile.SupportsGroundBattle) ||
                (altitude.HasValue ? definition.Profile?.IsVtol != true || altitude.Value <= VtolRoutes.Clearance(map[position]) :
                    !onBridgeDeck && !GroundMovement.CanOccupy(map[position], definition.Profile)) ||
                (uint)facing >= 6 || (uint)team >= 2) return false;
            bool inside = !onBridgeDeck && !altitude.HasValue && map.BuildingAt(position) is { Collapsed: false };
            if (inside && !CanEnterBuilding(position, definition.Profile)) return false;
            int level = onBridgeDeck ? bridge.DeckLevel : altitude ??
                (inside ? map.InteriorLevel(position).Value : GroundMovement.Level(map[position], definition.Profile));
            if (!map.HasBridgeClearance(position, level, definition.Profile?.Height ?? 2, onBridgeDeck)) return false;
            unit = new UnitState(definition, team, position, facing, snapshot, pilotName, overheatOverride, durabilityOverride,
                altitude, turn?.PilotAbilitiesEnabled ?? true, pilot);
            unit.EnvironmentMap = map;
            unit.BridgeDeckLevel = onBridgeDeck ? bridge.DeckLevel : null;
            unit.BuildingPosition = inside ? BuildingPosition.Interior : BuildingPosition.Ground;
            unit.BuildingFloor = inside ? level - map[position].Elevation : 0;
            occupancy.Add(position, unit);
            allUnits.Add(unit);
            Revision++;
            return true;
        }

        internal bool RemoveDestroyed(UnitState unit)
        {
            if (!unit.IsDestroyed || !allUnits.Remove(unit)) return false;
            if (unit.Searchlight) map.Environment?.RefreshLighting();
            if (unit.Carrier != null) unit.Leave(unit.Position, false);
            else if (Owns(unit)) occupancy.Remove(unit.Position);
            if (Selected == unit) Selected = null;
            Revision++;
            return true;
        }

        internal bool RemoveWithdrawn(UnitState unit)
        {
            if (!allUnits.Remove(unit)) return false;
            unit.Withdrawn = true;
            if (unit.Carrier != null) unit.Leave(unit.Position, false);
            else occupancy.Remove(unit.Position);
            if (unit.Searchlight) map.Environment?.RefreshLighting();
            if (Selected == unit) Selected = null;
            Revision++;
            return true;
        }

        internal BattlefieldMap Map => map;
        internal BattleTurn Turn => turn;

        public bool TryGet(Hex position, out UnitState unit) => occupancy.TryGetValue(position, out unit);

        internal bool CanEnterBuilding(Hex hex, UnitProfile profile)
        {
            if (profile?.IsInfantry != true || !map.InteriorLevel(hex).HasValue || occupancy.ContainsKey(hex)) return false;
            foreach (var cell in map.BuildingAt(hex).Footprint)
                if (occupancy.TryGetValue(cell, out var unit) && unit.BuildingPosition == BuildingPosition.Interior) return false;
            return true;
        }

        internal void Embark(UnitState unit, UnitState carrier, TransportBay bay)
        {
            if (unit.Searchlight) map.Environment?.RefreshLighting();
            occupancy.Remove(unit.Position);
            unit.BuildingPosition = BuildingPosition.Ground;
            unit.BuildingFloor = 0;
            unit.BridgeDeckLevel = null;
            unit.SubmergedLevel = null;
            unit.Board(carrier, bay);
            if (Selected == unit) Selected = null;
            Revision++;
        }

        internal void Disembark(UnitState unit, Hex hex, bool dropped)
        {
            unit.Leave(hex, dropped);
            unit.BuildingPosition = BuildingPosition.Ground;
            unit.BuildingFloor = 0;
            unit.BridgeDeckLevel = null;
            occupancy.Add(hex, unit);
            Revision++;
        }

        public string MovementReason(UnitState unit, MovementMode mode)
        {
            if (!CanPlan(unit)) return "Select an eligible unit on the acting side.";
            if (mode == MovementMode.Swim)
                return turn?.FollowingDismount != unit && !unit.OnBridgeDeck && unit.SwimMove >= 2 &&
                    map[unit.Position] is { TerrainId: "water", WaterDepth: > 0 } && unit.ExternalPassenger == null
                    ? null : "Swim requires an eligible UMU unit in water.";
            if (unit.SubmergedLevel.HasValue && mode != MovementMode.Standstill)
                return "Surface with Swim before using dry movement.";
            if (unit.Definition.SwimMove > 0 && map[unit.Position].TerrainId == "water" &&
                mode is (MovementMode.Jump or MovementMode.Sprint))
                return "Use Ground to leave the shore or Swim to move in water.";
            if (turn?.FollowingDismount == unit && unit != null)
                return turn.DismountAllowance(mode) >= 2 ? null : "This movement mode is unavailable after unloading.";
            if (unit.Definition.Profile?.IsVtol == true && unit.ExternalPassenger != null && mode != MovementMode.Standstill)
                return "Externally carried battle armor prevents VTOL movement.";
            if (unit.BuildingPosition == BuildingPosition.Interior && mode is (MovementMode.Jump or MovementMode.Sprint))
                return "Use Unload to leave the building interior.";
            switch (mode)
            {
                case MovementMode.Standstill: return null;
                case MovementMode.Ground: return unit.GroundMove > 0 ? null : "No ground movement remaining.";
                case MovementMode.Sprint:
                    if (unit.Environment?.WindUnderMinimum(unit) == true ||
                        unit.Environment is { Enabled: true, Wind: 4 } && !unit.EnvironmentSheltered &&
                        unit.Definition.Profile?.Kind == UnitKind.ConventionalInfantry) return "Wind limits this unit to its emergency move.";
                    if (unit.LoadedThisTurn) return "A transport that boarded passengers this turn cannot sprint.";
                    if (unit.GroundMove == 0) return "No ground movement remaining.";
                    return turn?.SprintingEnabled == true ? null : "Sprinting is disabled for this battle.";
                case MovementMode.Jump:
                    if (unit.JumpMove < 2) return "No jump allowance for a full hex.";
                    Tile start = map[unit.Position];
                    if (map.LiveBridgeAt(unit.Position) is { } overhead && unit.LevelOn(map[unit.Position]) < overhead.DeckLevel) return "An intact bridge obstructs jump takeoff.";
                    return unit.WaterDepthOn(start) > 0 ? "Cannot jump out of depth-1 or deeper water." : null;
                default: return "This movement mode is unavailable.";
            }
        }

        public MovementPlan BeginMovement(UnitState unit, MovementMode mode = MovementMode.Ground, bool verticalOnly = false)
        {
            if (stagedApproach != null || mode == MovementMode.Standstill || MovementReason(unit, mode) != null) return null;
            if (verticalOnly && (mode != MovementMode.Ground || unit.Definition.Profile?.IsVtol != true)) return null;
            int allowance = turn?.FollowingDismount == unit ? turn.DismountAllowance(mode) :
                mode == MovementMode.Swim ? unit.SwimMove : mode == MovementMode.Jump ? unit.JumpMove : unit.GroundMove;
            if (mode == MovementMode.Sprint) allowance = unit.SprintAllowance;
            if (!verticalOnly) allowance += turn?.EdgeMoveBonus(unit, mode) ?? 0;
            var plan = new MovementPlan(this, map, unit, allowance, mode, verticalOnly, dismounting: turn?.FollowingDismount == unit);
            return turn?.PrepareRetreat(plan) == false ? null : plan;
        }

        internal bool CanPlan(UnitState unit) => unit != null && Owns(unit) && (!unit.HasActed || turn?.FollowingDismount == unit) && (unit.CanMove || unit.LoadedThisTurn && unit.CanAttack) &&
            (turn != null ? turn.CanMove(unit) : unit.Team == Team.Allied);

        internal void InvalidateMovementPlans() => Revision++;

        internal bool ReserveApproach(MovementPlan plan)
        {
            if (stagedApproach != null || !CanPlan(plan.Unit)) return false;
            stagedApproach = plan;
            return true;
        }

        internal void ReleaseApproach(MovementPlan plan)
        {
            if (stagedApproach == plan) stagedApproach = null;
        }

        internal bool Commit(MovementPlan plan, Hex destination, HexDirection facing)
        {
            var unit = plan.Unit;
            if ((stagedApproach != null && stagedApproach != plan) ||
                turn?.PendingCombatReaction?.IsMovementEdge == true || !CanPlan(unit) || !plan.CanCommit(destination)) return false;
            PhysicalAttackPreview attack = default;
            if (plan.AttackIntent != PhysicalAttackIntent.None && (turn == null || !plan.TryLockedAttack(facing, out attack))) return false;
            turn?.ResolveTerrainMovement(plan, ref facing);
            destination = plan.Destination;
            if (plan.AttackIntent != PhysicalAttackIntent.None && !turn.QueueMovementAttack(unit, plan.AttackTarget, attack)) return false;
            stagedApproach = null;
            int normal = (plan.IsSwimming ? unit.SwimMove : unit.MovementWithoutGravity(plan.Mode)) + plan.PavedBonus;
            if (plan.Dismounting) normal /= 2;
            if (!plan.VerticalOnly) normal += turn?.EdgeMoveBonus(unit, plan.Mode) ?? 0;
            turn?.RecordExtremeDepth(plan);
            turn?.ResolveSupportMines(plan);
            turn?.ResolveEnvironmentMovement(plan);
            occupancy.Remove(unit.Position);
            unit.ApplyPlannedMove(plan, destination, facing);
            occupancy.Add(destination, unit);
            if (unit.Searchlight) map.Environment?.RefreshLighting();
            Revision++;
            turn?.ApplyGravityMovement(plan, normal);
            turn?.ResolveBuildingMovement(plan);
            turn?.ResolveBridgeMovement(plan);
            turn?.ResolveHullDown(plan);
            if (plan.CrashLanding) turn?.CrashDuringMovement(unit);
            turn?.FinishTerrainMovement();
            turn?.Mission?.RecordMovement(plan);
            if (turn?.ResolveMissionMove(plan) != true) turn?.Moved(unit);
            turn?.LogRouteDetails(plan);
            if (plan.AttackTarget != null) turn.RecordMovementAttack(unit, plan.AttackTarget);
            return true;
        }

        internal void Drift(UnitState unit, Hex destination)
        {
            if (!Owns(unit) || occupancy.ContainsKey(destination)) return;
            occupancy.Remove(unit.Position);
            int? depth = unit.SubmergedLevel;
            unit.ApplyMove(destination, unit.Facing, unit.Movement);
            unit.SubmergedLevel = depth.HasValue ? Math.Max(depth.Value, map[destination].Elevation) : null;
            occupancy.Add(destination, unit);
            Revision++;
        }

        public bool Select(UnitState unit)
        {
            if (unit != null && (!TryGet(unit.Position, out var occupant) || occupant != unit)) return false;
            Selected = unit;
            return true;
        }
    }
}
