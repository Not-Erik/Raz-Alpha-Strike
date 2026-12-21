using System;
using System.Collections.Generic;

namespace AlphaStrike.Battlefield
{
    public sealed class MovementPlan
    {
        private readonly UnitRoster roster;
        private readonly BattlefieldMap map;
        private readonly int revision;
        private readonly int allowance;
        private readonly int[] distance, parent;
        private readonly bool[] visited, minimum;
        private readonly List<Hex> locked = new();
        private readonly List<Hex> segment = new();
        private readonly Stack<(int Count, int Spent, bool Minimum)> history = new();
        private int spent;
        private bool usedMinimum, cancelled;
        public bool? BuildingEntry { get; private set; }
        public bool BuildingLevelLocked => WaypointCount > 0 && (EnteringInterior || DestinationBuildingLevel > 0);
        public int StartingBuildingLevel { get; }
        private bool EnteringInterior => locked.Count > 1 && lockedBridge[^1].Altitude is { } level &&
            map.InteriorLevel(Destination) == level;
        public int DestinationBuildingLevel => locked.Count == 1 ? StartingBuildingLevel :
            DestinationBridgeLevel == null && lockedBridge[^1].Altitude is { } level &&
            (map.RoofLevel(Destination) == level || EnteringInterior) ? level - map[Destination].Elevation : 0;
        public int? DestinationBridgeLevel => !IsSwimming && lockedBridge[^1].Altitude is { } level &&
            map.LiveBridgeAt(Destination, level) != null ? level : null;
        private FlightStep? elevationChoice;
        private readonly Dictionary<Hex, FlightStep> preferredSurfaces = new();
        private readonly List<int?> surfaceOptions = new();
        private bool TryElevationChoice(Hex hex, out FlightStep choice)
        {
            if (elevationChoice is { } step && step.Hex.Equals(hex))
            {
                choice = step;
                return true;
            }
            return preferredSurfaces.TryGetValue(hex, out choice);
        }

        public int SetElevationPreference(int index)
        {
            preferredSurfaces.Clear();
            if (!Active || !HasElevatedRouting || ChoosingFacing || AttackIntent != PhysicalAttackIntent.None || BuildingEntry.HasValue) return 0;
            int maximum = 0;
            if (IsSwimming)
            {
                for (int i = 0; i < map.Count; i++)
                {
                    var hex = HexAt(i);
                    if (map[hex].TerrainId == "water") Read(hex);
                }
            }
            foreach (var building in map.Buildings)
                if (!building.Collapsed)
                    foreach (var hex in building.Footprint) Read(hex);
            foreach (var bridge in map.Bridges)
                if (!bridge.Collapsed)
                    foreach (var hex in bridge.Footprint) Read(hex);
            return maximum;

            void Read(Hex hex)
            {
                if (hex.Equals(Destination) && WaypointCount > 0) return;
                CollectDestinationElevations(hex, surfaceOptions);
                maximum = Math.Max(maximum, surfaceOptions.Count);
                if (index >= 0 && surfaceOptions.Count > 1)
                    preferredSurfaces[hex] = new FlightStep(hex, surfaceOptions[Math.Min(index, surfaceOptions.Count - 1)]);
            }
        }
        public int? PreviewSurfaceElevation(Hex hex) => !map.Contains(hex) ? null : TryElevationChoice(hex, out var choice) ? choice.Altitude :
            RoofStep(hex, out int roof, out _, out _) ? map[hex].Elevation + roof : PreviewBridgeElevation(hex);

        public void CollectDestinationElevations(Hex hex, List<int?> output)
        {
            output.Clear();
            if (!Active || !HasElevatedRouting || ChoosingFacing || ApproachStaged || !map.Contains(hex) || !CanStop(hex)) return;
            var previous = elevationChoice;
            if (IsSwimming && map[hex].TerrainId == "water")
            {
                var tile = map[hex];
                int at = lockedBridge[^1].Altitude ?? map[Destination].WaterSurface;
                long lowest = Math.Max(tile.Elevation, (long)at - Remaining / 2);
                long highest = Math.Min((long)tile.WaterSurface - 1, (long)at + Remaining / 2);
                for (long level = lowest; level <= highest; level++) Consider((int)level);
            }
            Consider(null);
            if (map.RoofLevel(hex) is { } roof) Consider(roof);
            var spans = map.BridgesAt(hex);
            for (int i = 0; i < spans.Count; i++)
                if (!spans[i].Collapsed) Consider(spans[i].DeckLevel);
            elevationChoice = previous;

            void Consider(int? level)
            {
                elevationChoice = new FlightStep(hex, level);
                if (IsReachable(hex)) output.Add(level);
            }
        }

        public bool ChooseDestinationElevation(Hex hex, int? elevation)
        {
            if (!Active || !HasElevatedRouting || ChoosingFacing || ApproachStaged || !map.Contains(hex)) return false;
            var previous = elevationChoice;
            elevationChoice = new FlightStep(hex, elevation);
            if (IsReachable(hex)) return true;
            elevationChoice = previous;
            return false;
        }

        public bool ChangeLockedElevation(int? elevation)
        {
            if (!Active || ChoosingFacing || ApproachStaged || WaypointCount == 0) return false;
            var last = lockedBridge[^1];
            if (!Undo()) return false;
            if (ChooseDestinationElevation(last.Hex, elevation) && LockWaypoint(last.Hex)) return true;
            ChooseDestinationElevation(last.Hex, last.Altitude);
            LockWaypoint(last.Hex);
            return false;
        }
        public BridgeRoutePreference BridgePreference { get; private set; }
        public bool HasBridgeRouting => map.Bridges.Count > 0 && !IsFlight;
        public bool HasElevatedRouting => IsSwimming || HasBridgeRouting || map.Buildings.Count > 0 && !IsFlight;
        public bool IsSwimming => Mode == MovementMode.Swim;
        private readonly BridgeRoutes bridgeRoutes, pavedRoutes;
        private bool CanClaimPavement => pavedRoutes != null && !usedMinimum && lockedBridge.TrueForAll(pavedRoutes.IsPaved);
        public int PavedRemaining => CanClaimPavement ? Math.Max(0, allowance + 2 - spent) : 0;
        internal bool PavedAllowanceUsed => CanClaimPavement && spent > allowance;
        internal int PavedBonus => CanClaimPavement && locked.Count > 1 ? 2 : 0;
        public int? DestinationSwimDepth => IsSwimming
            ? map[Destination].WaterSurface - (lockedBridge[^1].Altitude ?? map[Destination].WaterSurface) : null;

        public bool TrySwimPreview(Hex hex, out int depth, out int cost)
        {
            depth = cost = 0;
            if (!IsSwimming || !Active || !map.Contains(hex) || map[hex].TerrainId != "water" || !CanStop(hex)) return false;
            if (!TryPlannedGroundRoute(hex, null, out int next, out _)) return false;
            int surface = map[hex].WaterSurface;
            depth = surface - (PreviewSurfaceElevation(hex) ?? surface);
            cost = LockedCost + next;
            return true;
        }
        private readonly List<FlightStep> lockedBridge = new(), bridgeSegment = new(), roofSegment = new();
        public IReadOnlyList<FlightStep> LockedBridge => lockedBridge;
        private readonly IReadOnlyList<Hex> lockedView;
        private readonly VtolRoutes flight;
        private readonly List<FlightStep> lockedFlight = new(), flightSegment = new();
        private readonly IReadOnlyList<FlightStep> lockedFlightView;
        public bool IsFlight => flight != null;
        public bool VerticalOnly { get; }
        internal bool Dismounting { get; }
        public IReadOnlyList<FlightStep> LockedFlight => lockedFlightView;
        public FlightStep? FlightDestination => IsFlight ? lockedFlight[^1] : null;
        public int? FlightAltitude { get; private set; }
        public int FlightLevel => FlightAltitude ?? (FlightDestination is { } step ? VtolRoutes.Surface(map[step.Hex]) : 0);
        public bool CrashLanding => WaypointCount > 0 && FlightDestination is { Altitude: null } step && !VtolRoutes.SafeLanding(map[step.Hex], Unit.Definition.Profile);

        private int FlightBudget => Mode == MovementMode.Ground && history.Count == 0 ? Math.Max(2, Remaining) : Remaining;

        public bool CanSetFlightAltitude(int? altitude)
        {
            if (!Active || !IsFlight || ChoosingFacing || (CrashLanding && !VerticalOnly)) return false;
            var at = VerticalOnly ? lockedFlight[0] : lockedFlight[^1];
            int surface = VtolRoutes.Surface(map[at.Hex]);
            if (!VerticalOnly)
                return !altitude.HasValue || Math.Abs((long)altitude.Value - (at.Altitude ?? surface)) <= FlightBudget / 2;
            if (altitude < surface) return false;
            var tile = map[at.Hex];
            bool landing = !altitude.HasValue || altitude == surface;
            var destination = new FlightStep(at.Hex, landing ? null : altitude);
            return destination.Equals(at) ||
                (at.Altitude.HasValue || VtolRoutes.SafeLanding(tile, Unit.Definition.Profile)) &&
                (landing ? tile.BuildingHeight == 0 : altitude > VtolRoutes.Clearance(tile)) &&
                Math.Abs((long)(altitude ?? surface) - (at.Altitude ?? surface)) <= Math.Max(2, allowance) / 2;
        }

        public bool SetFlightAltitude(int? altitude)
        {
            if (!CanSetFlightAltitude(altitude)) return false;
            if (VerticalOnly && WaypointCount > 0) Undo();
            FlightAltitude = altitude;
            return true;
        }

        public int NextFlightLevel(int direction)
        {
            int next = FlightLevel + direction;
            if (VerticalOnly && direction < 0)
            {
                var tile = map[Unit.Position];
                if (next <= VtolRoutes.Clearance(tile)) return VtolRoutes.Surface(tile);
            }
            return next;
        }

        public bool MatchesDestination(Hex hex) => hex.Equals(Destination) &&
            (TryElevationChoice(hex, out var choice) ? choice.Equals(lockedBridge[^1]) :
                WaypointCount > 0 || !RoofStep(hex, out _, out _, out _)) &&
            (!IsFlight || SelectedFlight(hex).Equals(FlightDestination.Value));
        public bool IsLandingDestination(Hex hex) => IsFlight && map.Contains(hex) &&
            (!FlightAltitude.HasValue || FlightAltitude == VtolRoutes.Surface(map[hex]));
        private FlightStep SelectedFlight(Hex hex) => new FlightStep(hex, IsLandingDestination(hex) ? null : FlightAltitude);

        public bool CanPreviewFlight(Hex hex) => Active && IsFlight && map.Contains(hex) &&
            (!VerticalOnly || hex.Equals(Unit.Position)) && CanStop(hex) &&
            (!CrashLanding || MatchesDestination(hex)) && flight.TryCost(SelectedFlight(hex), FlightBudget, out _, out _);
        public int FlightCost(Hex hex) => IsFlight && flight.TryCost(SelectedFlight(hex), FlightBudget, out _, out int cost)
            ? spent + cost : spent;
        private readonly int hullDownExitCost;
        public bool LeavesHullDown => hullDownExitCost > 0 && locked.Count > 1;
        public int HullDownAttempts { get; private set; }
        public int HullDownAvailable => Active && !ChoosingFacing && !Dismounting && Mode == MovementMode.Ground && !IsFlight &&
            AttackIntent == PhysicalAttackIntent.None && (!Unit.HullDown || LeavesHullDown) &&
            map.HasRule(OptionalBattleRules.HullDown) ? Math.Max(0, Remaining) / Unit.HullDownMovementCost : 0;

        public bool CycleHullDownAttempts()
        {
            int maximum = HullDownAvailable;
            if (maximum == 0) return false;
            HullDownAttempts = (HullDownAttempts + 1) % (maximum + 1);
            return true;
        }

        public bool TerrainInterrupted { get; private set; }
        internal void InterruptForTerrain(int last, List<FlightStep> forcedSteps = null, int spentBeforeHazard = 0)
        {
            TerrainInterrupted = true;
            AttackIntent = PhysicalAttackIntent.None;
            AttackTarget = null;
            HullDownAttempts = 0;
            locked.RemoveRange(last + 1, locked.Count - last - 1);
            lockedBridge.RemoveRange(last + 1, lockedBridge.Count - last - 1);
            if (IsFlight && lockedFlight.Count > last + 1)
                lockedFlight.RemoveRange(last + 1, lockedFlight.Count - last - 1);
            if (forcedSteps != null)
            {
                foreach (var step in forcedSteps)
                {
                    locked.Add(step.Hex);
                    lockedBridge.Add(step);
                }
            }
            spent = Math.Min(spent, spentBeforeHazard);
        }

        public int LockedCost => spent + (LeavesHullDown ? hullDownExitCost : 0);
        public bool IsUnsafeFlightLanding(Hex hex) => IsLandingDestination(hex) &&
            !VtolRoutes.SafeLanding(map[hex], Unit.Definition.Profile);
        private Hex? retreatGoal;
        internal Hex? RetreatGoal => retreatGoal;
        internal void RequireRetreatDestination(Hex goal) => retreatGoal = goal;
        internal bool TryRetreatPath(Hex destination, List<Hex> path, out int cost)
        {
            cost = 0;
            if (!Preview(destination, path)) return false;
            return TryPlannedGroundRoute(destination, null, out cost, out _) ||
                RoofStep(destination, out _, out cost, out _);
        }

        internal bool CanCommit(Hex destination) =>
            (roster.Turn?.RequiresWithdrawal(Unit) != true || Nullable.Equals(retreatGoal, destination)) &&
            (IsFlight || BuildingLevelLocked || HasElevatedRouting && locked.Count > 1 ?
                Destination.Equals(destination) && CanStop(destination) : IsReachable(destination)) &&
            (BuildingEntry != true || EnteringInterior && roster.CanEnterBuilding(destination, Unit.Definition.Profile)) &&
            (Unit.BuildingPosition != BuildingPosition.Interior || locked.Count == 1 || BuildingEntry == false) &&
            (usedMinimum || spent <= allowance || CanClaimPavement && spent <= allowance + 2) &&
            HasRouteClearance() && (!IsJump || CombatGeometry.CanJump(map, Unit.Position, destination, allowance,
                Unit.Definition.Profile, roof: DestinationBuildingLevel > 0,
                originLevel: Unit.LevelOn(map[Unit.Position]) - map[Unit.Position].Elevation, bridgeDeck: DestinationBridgeLevel)) &&
            CanAffordStructuralRoute();

        private bool HasRouteClearance()
        {
            var route = IsFlight ? lockedFlight : lockedBridge;
            var profile = Unit.Definition.Profile;
            foreach (var step in route)
            {
                int level = step.Altitude ?? (step.Equals(route[0]) && Unit.BuildingPosition == BuildingPosition.Interior
                    ? Unit.LevelOn(map[step.Hex]) : GroundMovement.Level(map[step.Hex], profile));
                bool onDeck = !IsFlight && step.Altitude.HasValue && map.LiveBridgeAt(step.Hex, level) != null;
                if (!map.HasBridgeClearance(step.Hex, level, profile?.Height ?? 2, onDeck)) return false;
            }
            return true;
        }

        private bool CanAffordStructuralRoute()
        {
            if (map.Buildings.Count == 0 || locked.Count < 3 || IsJump || IsFlight || Unit.Definition.Profile?.IsInfantry != false)
                return true;
            var remainingCf = new Dictionary<BattlefieldBuilding, int>();
            int cost = spent;
            for (int i = 1; i < locked.Count; i++)
            {
                var from = locked[i - 1];
                var to = locked[i];
                var previous = map.BuildingAt(from);
                var next = map.BuildingAt(to);
                bool fromRoof = lockedBridge[i - 1].Altitude.HasValue ||
                    i == 1 && StartingBuildingLevel > 0 && previous?.Height == StartingBuildingLevel;
                bool toRoof = lockedBridge[i].Altitude.HasValue ||
                    i == locked.Count - 1 && BuildingLevelLocked && next?.Height == DestinationBuildingLevel;
                if (toRoof && IsProjectedRubble(next)) return false;
                if (!fromRoof && !toRoof && (IsProjectedRubble(previous) || IsProjectedRubble(next)))
                {
                    if (!GroundMovement.TryUnitCost(Project(from, previous), Project(to, next), Unit, out int newCost) ||
                        !GroundMovement.TryUnitCost(map[from], map[to], Unit, out int oldCost)) return false;
                    cost += newCost - oldCost;
                }
                if (!from.Equals(to))
                {
                    if (!fromRoof) Spend(previous);
                    if (!toRoof) Spend(next);
                }
            }
            return cost + HullDownAttempts * Unit.HullDownMovementCost <= allowance + (CanClaimPavement ? 2 : 0);

            bool IsProjectedRubble(BattlefieldBuilding building) =>
                building != null && remainingCf.TryGetValue(building, out int cf) && cf <= 0;
            Tile Project(Hex hex, BattlefieldBuilding building) => IsProjectedRubble(building)
                ? new Tile(building.Rubble, map[hex].Elevation) : map[hex];
            void Spend(BattlefieldBuilding building)
            {
                if (building is { Collapsed: false }) remainingCf[building] = remainingCf.GetValueOrDefault(building, building.Cf) - 1;
            }
        }

        public UnitState Unit { get; }
        public MovementMode Mode { get; }
        private bool IsJump => Mode == MovementMode.Jump;
        public Hex Destination => locked[^1];
        public HexDirection ArrivalFacing(IReadOnlyList<Hex> preview = null)
        {
            if (Unit.Definition.Profile?.HasFacing == false) return Unit.Facing;
            var route = preview != null && preview.Count > 1 ? preview : lockedView;
            if (route.Count < 2) return Unit.Facing;
            Hex to = route[^1];
            int previous = route.Count - 2;
            while (previous >= 0 && route[previous].Equals(to)) previous--;
            if (previous < 0) return Unit.Facing;
            Hex from = route[previous];
            for (int index = 0; index < 6; index++)
                if (from.Neighbor((HexDirection)index).Equals(to)) return (HexDirection)index;
            if (IsJump)
            {
                var (x, z) = from.ToPlane();
                var (tx, tz) = to.ToPlane();
                return GroundMovement.SnapFacing(tx - x, tz - z, Unit.Facing, 0);
            }
            return Unit.Facing;
        }
        public IReadOnlyList<Hex> LockedPath => lockedView;
        public int WaypointCount => history.Count;
        internal MovementMode CommittedMode => usedMinimum ? MovementMode.Minimum :
            locked.Count > 1 ? Mode : MovementMode.Standstill;
        public int Remaining => usedMinimum ? 0 : Math.Max(0, allowance - spent);
        public bool ChoosingFacing { get; private set; }
        public bool Active => !cancelled && roster.Revision == revision && roster.CanPlan(Unit);
        public bool CanUndo => ChoosingFacing || history.Count != 0;

        internal MovementPlan(UnitRoster roster, BattlefieldMap map, UnitState unit, int allowance, MovementMode mode, bool verticalOnly = false, bool dismounting = false)
        {
            this.roster = roster;
            this.map = map;
            hullDownExitCost = unit.HullDown ? unit.HullDownMovementCost : 0;
            this.allowance = Math.Max(0, allowance - hullDownExitCost);
            Mode = mode;
            VerticalOnly = verticalOnly;
            Dismounting = dismounting;
            revision = roster.Revision;
            Unit = unit;
            StartingBuildingLevel = unit.BuildingFloor;
            distance = new int[map.Count];
            parent = new int[map.Count];
            visited = new bool[map.Count];
            minimum = new bool[map.Count];
            lockedView = locked.AsReadOnly();
            lockedFlightView = lockedFlight.AsReadOnly();
            locked.Add(unit.Position);
            lockedBridge.Add(new FlightStep(unit.Position, unit.SubmergedLevel ?? unit.BridgeDeckLevel ??
                (unit.BuildingPosition == BuildingPosition.Roof ? unit.LevelOn(map[unit.Position]) : (int?)null)));
            if (unit.Definition.Profile?.IsVtol == true)
            {
                FlightAltitude = unit.Altitude ?? VtolRoutes.Surface(map[unit.Position]) + (verticalOnly ? 0 : 1);
                lockedFlight.Add(new FlightStep(unit.Position, unit.Altitude));
                flight = new VtolRoutes(map, roster, unit);
            }
            else if (!IsJump)
            {
                if (!dismounting && allowance > 0 && map.HasRule(OptionalBattleRules.PavedBonus) &&
                    (mode is MovementMode.Ground or MovementMode.Sprint) &&
                    unit.Definition.Profile is { IsVehicle: true, Motive: GroundMotive.Tracked or GroundMotive.Wheeled } &&
                    (unit.OnBridgeDeck || map[unit.Position].TerrainId == "paved"))
                    pavedRoutes = new BridgeRoutes(map, roster, unit, TryGroundStep, pavementOnly: true, crossEnemy: CrossEnemy);
                if (map.Bridges.Count > 0 || pavedRoutes != null || IsSwimming)
                    bridgeRoutes = new BridgeRoutes(map, roster, unit, TryGroundStep, swimming: IsSwimming, crossEnemy: CrossEnemy);
            }
            if (!IsJump) Search();
        }

        public bool CanChooseBuildingEntry(bool enter)
        {
            if (!Active || ChoosingFacing || ApproachStaged || IsFlight || Dismounting || Mode != MovementMode.Ground ||
                Unit.Definition.Profile?.IsInfantry != true || EnteringInterior || AttackIntent != PhysicalAttackIntent.None ||
                (Unit.BuildingPosition == BuildingPosition.Interior) == enter || map.Buildings.Count == 0) return false;
            if (!enter) return true;
            foreach (var building in map.Buildings)
                foreach (var hex in building.Footprint)
                    if (TryInteriorEntry(hex, null, out _)) return true;
            return false;
        }

        private bool TryInteriorEntry(Hex hex, List<FlightStep> route, out int cost)
        {
            cost = int.MaxValue;
            var profile = Unit.Definition.Profile;
            if (EnteringInterior || !roster.CanEnterBuilding(hex, profile) || map.InteriorLevel(hex) is not { } level ||
                !map.HasBridgeClearance(hex, level, profile.Height)) return false;
            var approach = Destination;
            for (int side = 0; side < 6; side++)
            {
                var neighbor = hex.Neighbor((HexDirection)side);
                if (!map.Contains(neighbor) || map.BuildingAt(neighbor) is { Collapsed: false } ||
                    !TryGroundRoute(neighbor, BridgeRoutePreference.Below, out int prior, out bool minimum) || minimum ||
                    !GroundMovement.TryUnitCost(map[neighbor], map[hex], Unit, out int step) ||
                    step > Remaining - prior || prior + step >= cost) continue;
                cost = prior + step;
                approach = neighbor;
            }
            if (cost == int.MaxValue) return false;
            if (route != null)
            {
                TryGroundRoute(approach, BridgeRoutePreference.Below, out _, out _, route);
                route.Add(new FlightStep(hex, level));
            }
            return true;
        }

        public bool SetBuildingEntry(bool? enter)
        {
            if (EnteringInterior)
            {
                if (enter.HasValue || ChoosingFacing || !Undo()) return false;
            }
            if (enter.HasValue && !CanChooseBuildingEntry(enter.Value)) return false;
            BuildingEntry = enter;
            elevationChoice = null;
            return true;
        }

        private BridgeRoutePreference RoutePreference =>
            BuildingEntry == true ? BridgeRoutePreference.Below : BridgePreference;

        private BridgeRoutePreference RouteFor(Hex hex) =>
            BuildingEntry == null && AttackIntent == PhysicalAttackIntent.None && BridgePreference != BridgeRoutePreference.Below &&
            map.IsRooftopConnection(hex) && GroundReachable(hex, BridgeRoutePreference.Deck)
                ? BridgeRoutePreference.Deck : RoutePreference;

        private bool GroundReachable(Hex hex, BridgeRoutePreference preference) =>
            TryGroundRoute(hex, preference, out _, out _);

        public bool SetBridgePreference(BridgeRoutePreference value)
        {
            if (!Active || !HasBridgeRouting || ChoosingFacing || ApproachStaged) return false;
            BridgePreference = value;
            elevationChoice = null;
            BuildingEntry = null;
            return true;
        }

        private int? PreviewBridgeElevation(Hex hex)
        {
            if (!Active || !HasElevatedRouting || !map.Contains(hex)) return null;
            if (TryElevationChoice(hex, out var choice)) return choice.Altitude;
            if (!IsJump)
            {
                if (CanClaimPavement && !GroundSearchHasRoute(hex))
                    return pavedRoutes.DestinationElevation(hex, RouteFor(hex));
                return bridgeRoutes?.DestinationElevation(hex, RouteFor(hex));
            }
            var spans = map.BridgesAt(hex);
            for (int i = 0; i < spans.Count; i++)
                if (!spans[i].Collapsed && BridgePreference != BridgeRoutePreference.Below && CanJumpTo(hex, spans[i].DeckLevel))
                    return spans[i].DeckLevel;
            return null;
        }

        private bool CanJumpTo(Hex hex, int? elevation) =>
            !hex.Equals(Unit.Position) && 2 * Unit.Position.Distance(hex) <= allowance &&
            (!elevation.HasValue || map.LiveBridgeAt(hex, elevation) != null) &&
            CombatGeometry.CanJump(map, Unit.Position, hex, allowance, Unit.Definition.Profile,
                originLevel: Unit.LevelOn(map[Unit.Position]) - map[Unit.Position].Elevation, bridgeDeck: elevation);

        private bool JumpReachable(Hex hex) => CanJumpTo(hex, PreviewBridgeElevation(hex));

        private bool GroundSearchHasRoute(Hex hex) => bridgeRoutes?.TryPath(hex, RouteFor(hex), null,
            out _, out bool minimum) == true && !minimum;

        private bool TryPlannedGroundRoute(Hex hex, List<FlightStep> output, out int cost, out bool minimum)
        {
            if (TryElevationChoice(hex, out var choice))
            {
                if (bridgeRoutes == null)
                    return TryGroundRoute(hex, BridgeRoutePreference.Below, out cost, out minimum, output) && !choice.Altitude.HasValue;
                bool found = bridgeRoutes.TryPath(choice, output, out cost, out minimum);
                if (found && !minimum || !CanClaimPavement) return found;
                if (!pavedRoutes.TryPath(choice, null, out _, out _)) return found;
                return pavedRoutes.TryPath(choice, output, out cost, out minimum);
            }
            var preference = RouteFor(hex);
            bool reachable = TryGroundRoute(hex, preference, out cost, out minimum, output);
            if (reachable && !minimum || !CanClaimPavement) return reachable;
            if (!pavedRoutes.TryPath(hex, preference, null, out _, out _)) return reachable;
            return pavedRoutes.TryPath(hex, preference, output, out cost, out minimum);
        }

        private bool RoofStep(Hex target, out int level, out int cost, out bool minimumMove, List<FlightStep> route = null)
        {
            level = cost = 0;
            minimumMove = false;
            if (BuildingEntry.HasValue || Unit.BuildingPosition == BuildingPosition.Interior ||
                AttackIntent != PhysicalAttackIntent.None || IsFlight || IsSwimming || Mode == MovementMode.Sprint ||
                Unit.Definition.Profile is not { } profile || (!profile.IsMech && !profile.IsInfantry) ||
                map.BuildingAt(target) is not { Collapsed: false } structure) return false;
            level = structure.Height;
            int roof = map[target].Elevation + level;
            bool hasChoice = TryElevationChoice(target, out var choice);
            if ((hasChoice && choice.Altitude != roof) ||
                !map.HasBridgeClearance(target, roof, profile.Height)) return false;
            var origin = IsJump ? Unit.Position : Destination;
            if (IsJump)
            {
                cost = 2 * origin.Distance(target);
                if (cost == 0 || cost > allowance ||
                    !CombatGeometry.CanJump(map, origin, target, allowance, profile, roof: true,
                        originLevel: Unit.LevelOn(map[origin]) - map[origin].Elevation)) return false;
                route?.Add(lockedBridge[0]);
            }
            else
            {
                if (map.IsRooftopConnection(target) && (hasChoice || RouteFor(target) == BridgeRoutePreference.Deck) &&
                    bridgeRoutes?.TryPath(new FlightStep(target, roof), null, out _, out _) == true) return false;
                int best = int.MaxValue;
                var approach = origin;
                if (DestinationBridgeLevel == null && origin.Distance(target) <= 1 &&
                    TryRoofEdge(origin, DestinationBuildingLevel, target, structure, out int climb))
                {
                    if (climb <= Remaining) best = climb;
                    else if (profile.IsInfantry && origin.Equals(target) && DestinationBuildingLevel == 0 &&
                        history.Count == 0 && !Dismounting && hullDownExitCost == 0)
                    {
                        best = climb;
                        minimumMove = true;
                    }
                }
                for (int side = 0; side < 6; side++)
                {
                    var neighbor = target.Neighbor((HexDirection)side);
                    if (neighbor.Equals(origin) || !map.Contains(neighbor) ||
                        !TryRoofEdge(neighbor, 0, target, structure, out climb) ||
                        !TryGroundRoute(neighbor, BridgeRoutePreference.Below, out int prior, out bool minimum) ||
                        minimum || climb > Remaining - prior || !minimumMove && prior + climb >= best) continue;
                    best = prior + climb;
                    approach = neighbor;
                    minimumMove = false;
                }
                if (best == int.MaxValue) return false;
                cost = best;
                if (route != null)
                {
                    if (approach.Equals(origin)) route.Add(lockedBridge[^1]);
                    else TryGroundRoute(approach, BridgeRoutePreference.Below, out _, out _, route);
                }
            }
            route?.Add(new FlightStep(target, map[target].Elevation + level));
            return true;
        }

        private bool TryRoofEdge(Hex from, int floor, Hex target, BattlefieldBuilding building, out int cost)
        {
            var start = map[from];
            var end = map[target];
            cost = 0;
            if (Unit.Definition.Profile.IsInfantry)
            {
                if (from.Equals(target))
                {
                    cost = Math.Abs(building.Height - floor);
                    return cost > 0;
                }
                if (floor > 0)
                    return GroundMovement.TryUnitCost(new Tile("clear", start.Elevation + floor), GroundMovement.RoofSurface(end), Unit, out cost);
                if (!GroundMovement.TryUnitCost(start, new Tile(end.TerrainId, end.Elevation), Unit, out cost)) return false;
                cost += building.Height;
                return true;
            }
            if (from.Equals(target) || floor == 0 && map.BuildingAt(from) == building) return false;
            if (floor > 0) start = new Tile("clear", start.Elevation + floor);
            int height = end.Elevation + building.Height * (building.IsWall && floor == 0 ? 2 : 1);
            return GroundMovement.TryUnitCost(start, new Tile("clear", height), Unit, out cost);
        }

        private bool TryGroundRoute(Hex target, BridgeRoutePreference preference, out int cost, out bool minimumMove,
            List<FlightStep> route = null)
        {
            if (bridgeRoutes != null)
            {
                if (!bridgeRoutes.TryPath(target, preference, route, out cost, out minimumMove)) return false;
                if (route != null) route[0] = lockedBridge[^1];
                return true;
            }
            int index = Index(target);
            cost = distance[index];
            minimumMove = minimum[index];
            if (cost == int.MaxValue) return false;
            if (route != null)
            {
                for (; index >= 0; index = parent[index]) route.Add(new FlightStep(HexAt(index), null));
                route.Reverse();
                route[0] = lockedBridge[^1];
            }
            return true;
        }

        public bool IsReachable(Hex hex) =>
            Active && (!retreatGoal.HasValue || Nullable.Equals(retreatGoal, hex)) && map.Contains(hex) && CanStop(hex) &&
            (BuildingEntry == true ? MatchesDestination(hex) && EnteringInterior || TryInteriorEntry(hex, null, out _) :
                IsFlight ? CanPreviewFlight(hex) && !IsUnsafeFlightLanding(hex) :
                RoofStep(hex, out _, out _, out _) ||
                GroundEndpoint(hex) && (IsJump ? JumpReachable(hex) : TryPlannedGroundRoute(hex, null, out _, out _)));

        private bool GroundEndpoint(Hex hex)
        {
            if (IsSwimming) return map[hex].TerrainId == "water";
            if (hex.Equals(Unit.Position) && locked.Count == 1) return true;
            if (Unit.BuildingPosition == BuildingPosition.Interior && BuildingEntry != false) return false;
            if (map.BuildingAt(hex) is not { Collapsed: false }) return true;
            if (BuildingEntry.HasValue) return false;
            if (TryElevationChoice(hex, out var choice)) return choice.Altitude.HasValue;
            return bridgeRoutes?.DestinationElevation(hex, RoutePreference).HasValue == true;
        }

        public bool Preview(Hex destination, List<Hex> output, List<FlightStep> flightOutput = null)
        {
            output.Clear();
            flightOutput?.Clear();
            if (ChoosingFacing || ApproachStaged) return false;
            roofSegment.Clear();
            if (BuildingEntry == true)
            {
                if (!Active || !map.Contains(destination) || !TryInteriorEntry(destination, roofSegment, out _)) return false;
                foreach (var step in roofSegment) output.Add(step.Hex);
                flightOutput?.AddRange(roofSegment);
                return true;
            }
            if (Active && map.Contains(destination) && CanStop(destination) && !MatchesDestination(destination) && RoofStep(destination, out _, out _, out _, roofSegment))
            {
                foreach (var step in roofSegment) output.Add(step.Hex);
                flightOutput?.AddRange(roofSegment);
                return true;
            }
            if (IsFlight)
            {
                if (!CanPreviewFlight(destination) || (IsUnsafeFlightLanding(destination) && roster.Turn == null)) return false;
                if (!flight.Preview(SelectedFlight(destination), FlightBudget, flightSegment, out _)) return false;
                foreach (var step in flightSegment) output.Add(step.Hex);
                flightOutput?.AddRange(flightSegment);
                return true;
            }
            if (!IsReachable(destination)) return false;
            if (IsJump)
            {
                output.Add(Unit.Position);
                output.Add(destination);
                if (HasElevatedRouting && flightOutput != null)
                {
                    flightOutput.Add(lockedBridge[0]);
                    flightOutput.Add(new FlightStep(destination, PreviewBridgeElevation(destination)));
                }
                return true;
            }
            if (bridgeRoutes != null)
            {
                if (!TryPlannedGroundRoute(destination, bridgeSegment, out _, out _)) return false;
                foreach (var step in bridgeSegment) output.Add(step.Hex);
                flightOutput?.AddRange(bridgeSegment);
                return true;
            }
            for (int index = Index(destination); index >= 0; index = parent[index])
                output.Add(HexAt(index));
            output.Reverse();
            return true;
        }

        public bool LockWaypoint(Hex target) => LockWaypoint(target, refreshSearch: true);

        // A terminal candidate only uses the search from its origin. The AI confirms it or
        // undoes it before evaluating another destination from that same origin.
        internal bool LockFinalWaypoint(Hex target) => LockWaypoint(target, refreshSearch: false);

        private bool LockWaypoint(Hex target, bool refreshSearch)
        {
            if (MatchesDestination(target) || !Preview(target, segment)) return false;
            if (BuildingEntry == true)
            {
                if (!TryInteriorEntry(target, null, out int entryCost)) return false;
                history.Push((locked.Count, spent, usedMinimum));
                spent += entryCost;
                for (int i = 1; i < roofSegment.Count; i++)
                {
                    locked.Add(roofSegment[i].Hex);
                    lockedBridge.Add(roofSegment[i]);
                }
                return true;
            }
            if (roofSegment.Count > 0 && RoofStep(target, out _, out int climbCost, out bool minimumMove))
            {
                if (IsJump && locked.Count > 1) Undo();
                history.Push((locked.Count, spent, usedMinimum));
                spent += climbCost;
                usedMinimum = minimumMove;
                for (int i = 1; i < roofSegment.Count; i++)
                {
                    locked.Add(roofSegment[i].Hex);
                    lockedBridge.Add(roofSegment[i]);
                }
                if (refreshSearch && !IsJump) Search();
                return true;
            }
            if (IsFlight)
            {
                if (!flight.TryCost(SelectedFlight(target), FlightBudget, out _, out int cost)) return false;
                history.Push((locked.Count, spent, usedMinimum));
                spent += cost;
                usedMinimum = spent > allowance;
                for (int i = 1; i < flightSegment.Count; i++)
                {
                    locked.Add(segment[i]);
                    lockedFlight.Add(flightSegment[i]);
                }
                if (refreshSearch) Search();
                return true;
            }
            if (IsJump)
            {
                if (locked.Count > 1) locked.RemoveAt(1);
                if (lockedBridge.Count > 1) lockedBridge.RemoveAt(1);
                history.Clear();
                history.Push((1, 0, false));
                locked.Add(target);
                lockedBridge.Add(new FlightStep(target, PreviewBridgeElevation(target)));
                spent = 2 * Unit.Position.Distance(target);
                return true;
            }
            history.Push((locked.Count, spent, usedMinimum));
            if (bridgeRoutes != null)
            {
                if (!TryPlannedGroundRoute(target, bridgeSegment, out int cost, out bool minimumGroundMove)) return false;
                usedMinimum = minimumGroundMove;
                spent += cost;
                for (int i = 1; i < bridgeSegment.Count; i++)
                {
                    locked.Add(bridgeSegment[i].Hex);
                    lockedBridge.Add(bridgeSegment[i]);
                }
            }
            else
            {
                int index = Index(target);
                usedMinimum = minimum[index];
                spent += distance[index];
                for (int i = 1; i < segment.Count; i++)
                {
                    locked.Add(segment[i]);
                    lockedBridge.Add(new FlightStep(segment[i], null));
                }
            }
            if (refreshSearch) Search();
            return true;
        }

        public bool LockDestination()
        {
            if (!Active || ChoosingFacing || AttackIntent != PhysicalAttackIntent.None ||
                BuildingEntry == true && !EnteringInterior ||
                BuildingEntry == false && (WaypointCount == 0 || !GroundEndpoint(Destination)) ||
                (VerticalOnly && !MatchesDestination(Unit.Position)) ||
                ((Dismounting || Mode != MovementMode.Ground) && locked.Count == 1)) return false;
            HullDownAttempts = Math.Min(HullDownAttempts, HullDownAvailable);
            ChoosingFacing = true;
            return true;
        }

        public bool Undo() => Undo(refreshSearch: true);

        internal bool UndoFinalWaypoint() => Undo(refreshSearch: false);

        private bool Undo(bool refreshSearch)
        {
            if (!Active || ApproachStaged) return false;
            if (ChoosingFacing)
            {
                ChoosingFacing = false;
                return true;
            }
            if (history.Count == 0) return false;
            var previous = history.Pop();
            locked.RemoveRange(previous.Count, locked.Count - previous.Count);
            if (!IsFlight) lockedBridge.RemoveRange(previous.Count, lockedBridge.Count - previous.Count);
            if (IsFlight)
            {
                lockedFlight.RemoveRange(previous.Count, lockedFlight.Count - previous.Count);
                FlightAltitude = lockedFlight[^1].Altitude;
            }
            spent = previous.Spent;
            usedMinimum = previous.Minimum;
            if (refreshSearch && !IsJump) Search();
            return true;
        }

        public void Cancel()
        {
            if (!ApproachStaged) cancelled = true;
        }

        public PhysicalAttackIntent AttackIntent { get; private set; }
        internal MissionMove? MissionAction { get; set; }
        internal PhysicalAttackIntent CommittedIntent => CommittedMode == Mode && !Destination.Equals(Unit.Position)
            ? AttackIntent : PhysicalAttackIntent.None;

        internal UnitState AttackTarget { get; private set; }
        public bool ApproachStaged { get; private set; }

        public void CollectAttackDestinations(List<Hex> destinations)
        {
            destinations.Clear();
            if (!Active || AttackIntent == PhysicalAttackIntent.None || ApproachStaged) return;
            foreach (var target in roster.Units)
            {
                if (roster.Turn?.CanTargetWithMovement(Unit, target) != true) continue;
                for (int side = 0; side < 6; side++)
                {
                    var endpoint = target.Position.Neighbor((HexDirection)side);
                    if (!destinations.Contains(endpoint) && PreviewAttack(target, endpoint, out _))
                        destinations.Add(endpoint);
                }
            }
        }

        public bool PreviewAttack(UnitState target, Hex endpoint, out PhysicalAttackPreview preview)
        {
            preview = default;
            if (!Active || AttackIntent == PhysicalAttackIntent.None ||
                roster.Turn?.CanTargetWithMovement(Unit, target) != true ||
                endpoint.Distance(target.Position) != 1 || endpoint.Equals(Unit.Position)) return false;
            if (ApproachStaged ? !endpoint.Equals(Destination) : !IsReachable(endpoint)) return false;
            int cost = spent;
            if (!ApproachStaged)
            {
                if (IsJump) cost = 2 * Unit.Position.Distance(endpoint);
                else if (bridgeRoutes != null)
                {
                    if (!TryPlannedGroundRoute(endpoint, null, out int segmentCost, out bool minimumMove) || minimumMove)
                        return false;
                    cost += segmentCost;
                }
                else
                {
                    if (minimum[Index(endpoint)]) return false;
                    cost += distance[Index(endpoint)];
                }
            }
            int? approachLevel = ApproachStaged ? DestinationBridgeLevel : PreviewBridgeElevation(endpoint);
            if (approachLevel.HasValue && map.LiveBridgeAt(endpoint, approachLevel) is { } bridge &&
                (Unit.Definition.Profile?.Size ?? 1) > bridge.MaximumSize) return false;
            for (int side = 0; side < 6; side++)
            {
                var facing = (HexDirection)side;
                if (endpoint.Neighbor(facing).Equals(target.Position))
                    return PhysicalCombat.TryPreview(map, Unit, target, AttackIntent, endpoint, facing, cost, out preview, approachLevel: approachLevel);
            }
            return false;
        }

        public bool StageAttackApproach(Hex endpoint)
        {
            if (!Active || AttackIntent == PhysicalAttackIntent.None || ApproachStaged) return false;
            foreach (var target in roster.Units)
            {
                if (!PreviewAttack(target, endpoint, out _)) continue;
                if (!LockWaypoint(endpoint)) return false;
                if (!roster.ReserveApproach(this))
                {
                    Undo();
                    return false;
                }
                ApproachStaged = true;
                return true;
            }
            return false;
        }

        public bool CompleteAttack(UnitState target)
        {
            if (!ApproachStaged || !PreviewAttack(target, Destination, out var attack)) return false;
            AttackTarget = target;
            if (roster.Commit(this, Destination, attack.Facing)) return true;
            AttackTarget = null;
            return false;
        }

        public bool CommitAttackApproach(Hex endpoint, UnitState target)
        {
            if (!PreviewAttack(target, endpoint, out _) || !StageAttackApproach(endpoint)) return false;
            if (CompleteAttack(target)) return true;
            roster.ReleaseApproach(this);
            ApproachStaged = false;
            Cancel();
            return false;
        }

        internal bool TryLockedAttack(HexDirection facing, out PhysicalAttackPreview preview)
        {
            preview = default;
            if (AttackTarget == null || roster.Turn?.CanTargetWithMovement(Unit, AttackTarget) != true ||
                !Destination.Neighbor(facing).Equals(AttackTarget.Position)) return false;
            return PhysicalCombat.TryPreview(map, Unit, AttackTarget, AttackIntent, Destination, facing, spent, out preview, approachLevel: DestinationBridgeLevel);
        }

        public bool SetAttackIntent(PhysicalAttackIntent intent)
        {
            if (!Active || ChoosingFacing || ApproachStaged || BuildingLevelLocked) return false;
            if (intent != PhysicalAttackIntent.None &&
                (Dismounting || Unit.Withdrawing || Unit.Definition.Profile?.AllowsPhysical(intent) != true || !(intent switch
                {
                    PhysicalAttackIntent.Charge => Mode == MovementMode.Ground,
                    PhysicalAttackIntent.Dfa => Mode == MovementMode.Jump,
                    _ => false
                }))) return false;
            AttackIntent = intent;
            if (intent != PhysicalAttackIntent.None) BuildingEntry = null;
            return true;
        }

        public bool Confirm(HexDirection facing) =>
            Active && ChoosingFacing && (uint)facing < 6 &&
            roster.Commit(this, Destination, facing);

        private void Search()
        {
            if (IsFlight)
            {
                flight.Search(lockedFlight[^1], FlightBudget, VerticalOnly);
                return;
            }
            if (bridgeRoutes != null)
            {
                bridgeRoutes.Search(lockedBridge[^1], Remaining,
                    !Dismounting && hullDownExitCost == 0 && history.Count == 0 && Mode == MovementMode.Ground, locked.Count == 1);
                if (CanClaimPavement) pavedRoutes.Search(lockedBridge[^1], PavedRemaining, false, locked.Count == 1);
                return;
            }
            Array.Fill(distance, int.MaxValue);
            Array.Fill(parent, -1);
            Array.Clear(visited, 0, visited.Length);
            Array.Clear(minimum, 0, minimum.Length);
            int start = Index(Destination);
            distance[start] = 0;
            int remaining = Remaining;

            // On these small maps a stable row-major scan gives a deterministic tie break.
            while (true)
            {
                int current = -1;
                int best = int.MaxValue;
                for (int index = 0; index < distance.Length; index++)
                    if (!visited[index] && distance[index] < best)
                    {
                        current = index;
                        best = distance[index];
                    }
                if (current < 0) break;
                visited[current] = true;
                var from = HexAt(current);
                for (int direction = 0; direction < 6; direction++)
                {
                    var next = from.Neighbor((HexDirection)direction);
                    if (!map.Contains(next) || !CanTraverse(next) ||
                        !TryGroundStep(from, next, out int step) || step > remaining - best)
                        continue;
                    int index = Index(next);
                    if (best + step >= distance[index]) continue;
                    distance[index] = best + step;
                    parent[index] = current;
                }
            }

            // Minimum movement is a whole activation. It never extends a normal route.
            if (Dismounting || hullDownExitCost > 0 || history.Count != 0 || Mode != MovementMode.Ground) return;
            for (int direction = 0; direction < 6; direction++)
            {
                var next = Destination.Neighbor((HexDirection)direction);
                if (!map.Contains(next) || !CanStop(next) ||
                    !TryGroundStep(Destination, next, out _)) continue;
                int index = Index(next);
                if (distance[index] != int.MaxValue) continue;
                distance[index] = allowance;
                parent[index] = start;
                minimum[index] = true;
            }
        }

        private bool CrossEnemy => !VerticalOnly && roster.Turn?.UsesNimble(Unit, Mode) == true;
        private bool CanTraverse(Hex hex) => CrossEnemy || !roster.TryGet(hex, out var occupant) || occupant.Team == Unit.Team ||
            occupant.Airborne && occupant.LevelOn(map[hex]) != GroundMovement.Level(map[hex], Unit.Definition.Profile);
        private bool CanStop(Hex hex) => !roster.TryGet(hex, out var occupant) || occupant == Unit;
        private bool TryGroundStep(Hex from, Hex to, out int cost)
        {
            var start = map[from];
            int stairs = 0;
            if (Unit.Definition.SwimMove > 0 &&
                (start.TerrainId == "water" && (map[to].TerrainId == "water" || !from.Equals(Unit.Position)) ||
                 map[to].TerrainId == "water" && Mode != MovementMode.Ground))
            {
                cost = 0;
                return false;
            }
            if (map.BuildingAt(to) is { Collapsed: false })
            {
                cost = 0;
                return false;
            }
            if (Destination.Equals(from) && DestinationBuildingLevel > 0 && Unit.BuildingPosition != BuildingPosition.Interior)
            {
                if (Unit.Definition.Profile?.IsInfantry == true && !start.Wall) stairs = DestinationBuildingLevel;
                else start = new Tile("clear", start.Elevation + DestinationBuildingLevel);
            }
            if (!GroundMovement.TryUnitCost(start, map[to], Unit, out cost)) return false;
            cost += stairs;
            return true;
        }

        public int PreviewBuildingLevel(Hex target) =>
            MatchesDestination(target) ? DestinationBuildingLevel :
                BuildingEntry == true && map.InteriorLevel(target) is { } interior ? interior - map[target].Elevation :
                RoofStep(target, out int level, out _, out _) ? level : 0;
        private int Index(Hex hex)
        {
            var (column, row) = hex.ToOffset();
            return row * map.Width + column;
        }

        private Hex HexAt(int index) => Hex.FromOffset(index % map.Width, index / map.Width);
    }
}
