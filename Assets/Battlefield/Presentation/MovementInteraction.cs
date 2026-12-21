using System;
using System.Collections.Generic;
using UnityEngine;

namespace AlphaStrike.Battlefield
{
    internal sealed class MovementInteraction
    {
        private readonly BattlefieldUnits units;
        private readonly PrototypeHud hud;
        private readonly Transform parent;
        private readonly Camera camera;
        private readonly float elevationStep;
        private readonly MovementOverlay overlay;
        private readonly MovementAnimation animation;
        private readonly Action onCommitted;
        private readonly Func<Hex, float, float> rampRestHeight;
        internal MovementMode Mode => plan?.Mode ?? MovementMode.None;
        internal bool VerticalOnly => Active && plan.VerticalOnly;
        internal PhysicalAttackIntent AttackIntent => plan?.AttackIntent ?? PhysicalAttackIntent.None;
        internal bool SetAttackIntent(PhysicalAttackIntent intent)
        {
            if (plan?.SetAttackIntent(intent) != true) return false;
            Refresh();
            return true;
        }
        internal MovementPlan Plan => plan;
        internal bool ContactPending => plan?.ApproachStaged == true;
        internal UnitState HoveredContact { get; private set; }
        internal PhysicalAttackPreview? ContactPreview { get; private set; }
        internal bool IsAiming => facingPointerId.HasValue;
        private readonly List<Hex> path = new();
        private readonly List<FlightStep> flightPath = new();
        private readonly List<Hex> contactDestinations = new(6);
        private readonly List<int?> elevationOptions = new();
        private readonly Stack<int?[]> elevationHistory = new();

        private int preferredElevation = -1, reachableElevationCount;
        private bool CanCycleLockedElevation => Active && !animation.Busy && !plan.ChoosingFacing && plan.BuildingEntry == null &&
            AttackIntent == PhysicalAttackIntent.None && elevationHistory.TryPeek(out var options) && options.Length > 1;
        internal bool CanCycleElevation => CanCycleLockedElevation || Active && !animation.Busy &&
            !plan.ChoosingFacing && plan.BuildingEntry == null && AttackIntent == PhysicalAttackIntent.None && reachableElevationCount > 1;
        private MovementPlan plan;
        private UnitPiece ghost;
        private BattlefieldMap map;
        private Hex? lastHover;
        internal Hex? HoveredHex => lastHover;
        private HexDirection facing;
        private Vector2? lastPointer;
        private Vector2 facingPress;
        private int? facingPointerId;
        private const float FacingDeadZonePixels = 6f;
        private bool showingStationaryGhost;

        internal MovementInteraction(BattlefieldUnits units, PrototypeHud hud, Transform parent, Camera camera, float elevationStep, MovementAnimation animation, Action onCommitted, Func<Hex, int, MeshRenderer> deckAt, Func<Hex, float, float> rampRestHeight)
        {
            this.units = units;
            this.hud = hud;
            this.parent = parent;
            this.camera = camera;
            this.elevationStep = elevationStep;
            this.animation = animation;
            this.onCommitted = onCommitted;
            this.rampRestHeight = rampRestHeight;
            overlay = new MovementOverlay(parent, deckAt, rampRestHeight);
            hud.CreateFlightControls(ChangeAltitude);
        }

        internal bool Active => plan != null && plan.Active;
        internal bool CanFocusSelection => Active && !plan.VerticalOnly && plan.WaypointCount == 0 && !plan.ChoosingFacing;

        internal void Begin(BattlefieldMap battlefield, MovementMode mode = MovementMode.Ground, bool verticalOnly = false)
        {
            plan = units.BeginMovement(mode, verticalOnly);
            if (plan == null) return;
            map = battlefield;
            facing = plan.Unit.Facing;
            ghost = units.CreateGhost(parent, plan.Unit);
            Refresh();
            if (!verticalOnly) units.Turn.RequestMovementEdge(plan.Unit, mode);
        }

        internal void RefreshEdgePlan()
        {
            if (plan == null || plan.Active) return;
            var mode = plan.Mode;
            var intent = plan.AttackIntent;
            Cancel();
            Begin(map, mode);
            if (intent != PhysicalAttackIntent.None) SetAttackIntent(intent);
        }

        internal void ChangeAltitude(int delta)
        {
            if (!Active || !plan.IsFlight || animation.Busy) return;
            if (plan.SetFlightAltitude(plan.NextFlightLevel(delta))) Refresh();
        }

        internal bool PreviewContact(UnitState target) => ContactPending &&
            plan.PreviewAttack(target, plan.Destination, out _);

        internal void HoverContact(UnitState target, Hex? hex)
        {
            if (!Active || animation.Busy) return;
            if (ContactPending)
            {
                ContactPreview = plan.PreviewAttack(target, plan.Destination, out var attack) ? attack : null;
                HoveredContact = ContactPreview.HasValue ? target : null;
                return;
            }

            if (Nullable.Equals(lastHover, hex)) return;
            lastHover = hex;
            if (hex.HasValue && contactDestinations.Contains(hex.Value) && plan.Preview(hex.Value, path, flightPath))
            {
                facing = plan.ArrivalFacing(path);
                ShowGhost(hex.Value, preview: true);
            }
            else
            {
                path.Clear();
                flightPath.Clear();
                HideGhost();
            }
            DrawPreview();
        }

        internal bool PressContact(Hex tile)
        {
            if (!Active || !plan.StageAttackApproach(tile)) return false;
            HideGhost();
            overlay.Clear();
            animation.Start(units.Selected, plan.LockedPath, map, elevationStep, plan.Mode, plan.ArrivalFacing(),
                initialFloor: plan.StartingBuildingLevel, surfaceRoute: plan.HasElevatedRouting ? plan.LockedBridge : null,
                destinationFloor: plan.DestinationBuildingLevel);
            return true;
        }

        internal bool ConfirmContact(UnitState target)
        {
            if (!ContactPending || animation.Busy) return false;
            Hex from = plan.Unit.Position;
            int edges = plan.Mode == MovementMode.Jump ? from.Distance(plan.Destination) : plan.LockedPath.Count - 1;
            if (!plan.CompleteAttack(target)) return false;
            units.Selected.Face(plan.Unit.Facing);
            hud.ShowUnit(plan.Unit);
            hud.RecordMovement(plan.Unit, from, edges);
            hud.ShowTurn(units.Turn);
            Cancel();
            onCommitted();
            return true;
        }

        internal void DrawTransportTiles(BattlefieldMap field, IReadOnlyList<Hex> destinations)
        {
            HideGhost();
            overlay.Clear();
            overlay.DrawContact(field, destinations, elevationStep, null);
        }

        internal void RestorePlan()
        {
            if (Active) Refresh();
            else overlay.Clear();
        }

        internal void Hover(Hex? hex, Vector2 pointer, bool overUi)
        {
            if (!Active) return;
            if (plan.ChoosingFacing)
            {
                // Screen position is device-independent, allowing future touch direction gestures.
                if (plan.Unit.Definition.Profile?.HasFacing == false || overUi || lastPointer == pointer) return;
                lastPointer = pointer;
                if ((pointer - facingPress).sqrMagnitude <= FacingDeadZonePixels * FacingDeadZonePixels) return;
                var plane = new Plane(parent.up, ghost.FocusPoint);
                var ray = camera.ScreenPointToRay(pointer);
                var startRay = camera.ScreenPointToRay(facingPress);
                if (!plane.Raycast(ray, out float hit) || !plane.Raycast(startRay, out float startHit)) return;
                var delta = parent.InverseTransformVector(ray.GetPoint(hit) - startRay.GetPoint(startHit));
                facing = GroundMovement.SnapFacing(delta.x, delta.z, facing, 0.001);
                ghost.Face(facing);
                return;
            }

            if (plan.VerticalOnly) return;
            if (overUi) hex = null;
            if (Nullable.Equals(lastHover, hex)) return;
            lastHover = hex;
            if (hex.HasValue && plan.Preview(hex.Value, path, flightPath))
            {
                facing = plan.ArrivalFacing(path);
                ShowGhost(hex.Value, preview: true);
            }
            else
            {
                path.Clear();
                flightPath.Clear();
                facing = plan.ArrivalFacing();
                if (plan.WaypointCount > 0) ShowGhost(plan.Destination);
                else HideGhost();
            }
            DrawPreview();
            hud.ShowFlightPlan(plan, path.Count > 0 ? hex : null);
        }

        private void DrawPreview()
        {
            if (plan.IsFlight) overlay.DrawFlightPreview(map, flightPath, elevationStep, plan.Unit.Definition.Profile);
            else overlay.DrawPreview(map, path, elevationStep, plan.Mode == MovementMode.Jump ? plan.Unit.JumpMove : 0,
                plan.Unit.Definition.Profile, plan.WaypointCount == 0 || plan.Mode == MovementMode.Jump ? plan.StartingBuildingLevel : 0,
                path.Count > 0 ? plan.PreviewBuildingLevel(path[^1]) : 0, plan.HasElevatedRouting ? flightPath : null);
        }

        internal bool CycleElevation()
        {
            if (!CanCycleElevation) return false;
            var hovered = lastHover;
            if (CanCycleLockedElevation)
            {
                var options = elevationHistory.Peek();
                int current = Array.IndexOf(options, plan.LockedBridge[^1].Altitude);
                if (!plan.ChangeLockedElevation(options[(current + 1) % options.Length])) return false;
            }
            else preferredElevation = (preferredElevation + 1) % reachableElevationCount;
            Refresh();
            if (hovered.HasValue) Hover(hovered, default, false);
            return true;
        }

        internal bool ChooseBuildingEntry(bool? enter)
        {
            if (!Active || !plan.SetBuildingEntry(enter)) return false;
            Refresh();
            return true;
        }

        // Returns true only when this press captures the facing gesture.
        internal bool Press(Hex? tile, Vector2 position, int pointerId, bool overUi)
        {
            if (!Active || AttackIntent != PhysicalAttackIntent.None || overUi || plan.ChoosingFacing || !tile.HasValue) return false;
            if (!plan.MatchesDestination(tile.Value))
            {
                plan.CollectDestinationElevations(tile.Value, elevationOptions);
                if (plan.LockWaypoint(tile.Value))
                {
                    if (plan.Mode == MovementMode.Jump) elevationHistory.Clear();
                    elevationHistory.Push(elevationOptions.ToArray());
                    Refresh();
                }
                return false;
            }

            if (!plan.LockDestination()) return false;
            facingPress = position;
            facingPointerId = pointerId;
            Refresh();
            return true;
        }

        internal bool IsHolding(int pointerId) => Active && facingPointerId == pointerId;

        internal void Release(int pointerId, bool overUi)
        {
            if (!IsHolding(pointerId)) return;
            if (overUi || !Commit(facing)) AbortHold();
        }

        internal bool ConfirmPlanned()
        {
            // A hover preview alone does not authorize movement.
            if (!Active) return false;
            if (AttackIntent != PhysicalAttackIntent.None) return false;
            if (IsAiming) return Commit(facing);
            if (plan.VerticalOnly && !plan.MatchesDestination(plan.Unit.Position) && !plan.LockWaypoint(plan.Unit.Position))
                return false;
            if ((!plan.VerticalOnly && plan.WaypointCount == 0 && plan.HullDownAttempts == 0) || !plan.LockDestination()) return false;
            if (Commit(plan.ArrivalFacing())) return true;
            Undo();
            return false;
        }

        private bool Commit(HexDirection finalFacing) => CommitPlan(plan, finalFacing, map);

        internal bool CommitPlan(MovementPlan committed, HexDirection finalFacing, BattlefieldMap board,
            UnitState contact = null, Hex approach = default, MissionMove? mission = null)
        {
            Hex from = committed.Unit.Position;
            var piece = units.Find(committed.Unit);
            if (piece == null || !(mission.HasValue ? units.Turn.CommitMissionMove(committed, mission.Value, finalFacing) :
                contact == null ? committed.Confirm(finalFacing) : committed.CommitAttackApproach(approach, contact))) return false;
            int edges = committed.Mode == MovementMode.Jump ? from.Distance(committed.Destination) : committed.LockedPath.Count - 1;
            if (committed.IsFlight)
            {
                edges = 0;
                for (int i = 1; i < committed.LockedPath.Count; i++)
                    if (!committed.LockedPath[i].Equals(committed.LockedPath[i - 1])) edges++;
            }
            if (!committed.Unit.IsDestroyed && !committed.Unit.Withdrawn && committed.Unit.Position.Equals(committed.Destination))
                animation.Start(piece, committed.LockedPath, board, elevationStep, committed.Unit.Movement,
                    flight: committed.IsFlight ? committed.LockedFlight : null, initialFloor: committed.StartingBuildingLevel,
                    surfaceRoute: committed.HasElevatedRouting ? committed.LockedBridge : null);
            if (piece == units.Selected) hud.ShowUnit(committed.Unit.IsDestroyed || committed.Unit.Withdrawn ? null : committed.Unit);
            hud.RecordMovement(committed.Unit, from, edges, committed.IsFlight ? committed.LockedCost : null);
            hud.ShowTurn(units.Turn);
            Cancel();
            onCommitted();
            return true;
        }

        internal void AbortHold()
        {
            if (facingPointerId.HasValue) Undo();
        }

        internal void Undo()
        {
            facingPointerId = null;
            bool undoFacing = plan?.ChoosingFacing == true;
            if (Active && plan.Undo())
            {
                if (!undoFacing && elevationHistory.Count > 0) elevationHistory.Pop();
                Refresh();
            }
        }

        internal void Cancel()
        {
            facingPointerId = null;
            plan?.Cancel();
            plan = null;
            elevationHistory.Clear();
            preferredElevation = -1;
            reachableElevationCount = 0;
            elevationOptions.Clear();
            HoveredContact = null;
            ContactPreview = null;
            if (ghost != null)
            {
                HideGhost();
                UnityEngine.Object.Destroy(ghost.gameObject);
                ghost = null;
            }
            overlay.Clear();
            hud.ShowFlightPlan(null);
        }

        internal void DrawAura(BattlefieldMap battlefield, Hex hex, int radius) => overlay.DrawAura(battlefield, hex, radius, elevationStep);

        internal void DrawBlast(BattlefieldMap battlefield, Hex hex, int radius) => overlay.DrawBlast(battlefield, hex, radius, elevationStep);
        internal void DrawBsp(BattlefieldMap battlefield, Hex hex, int radius, HexDirection? lane = null) =>
            overlay.DrawBsp(battlefield, hex, radius, lane, elevationStep);
        internal void DrawEnvironment(BattlefieldMap battlefield) => overlay.DrawEnvironment(battlefield, elevationStep);
        internal void DrawBspMines(BattlefieldMap battlefield, System.Collections.Generic.IReadOnlyList<SupportMinefield> fields, Team? setup) =>
            overlay.DrawBspMines(battlefield, fields, setup, elevationStep);

        internal void Dispose() => overlay.Dispose();

        private void Refresh()
        {
            reachableElevationCount = plan.SetElevationPreference(preferredElevation);
            path.Clear();
            flightPath.Clear();
            lastHover = null;
            HoveredContact = null;
            ContactPreview = null;
            facing = plan.ArrivalFacing();
            lastPointer = plan.ChoosingFacing ? facingPress : null;
            if (AttackIntent == PhysicalAttackIntent.None) overlay.DrawPlan(map, plan, elevationStep);
            else
            {
                plan.CollectAttackDestinations(contactDestinations);
                overlay.DrawContact(map, contactDestinations, elevationStep, plan.Unit.Definition.Profile, plan);
            }
            bool showVerticalPreview = plan.VerticalOnly && !plan.MatchesDestination(plan.Unit.Position) &&
                plan.Preview(plan.Unit.Position, path, flightPath);
            DrawPreview();
            hud.ShowFlightPlan(plan, showVerticalPreview ? plan.Unit.Position : null);
            if (showVerticalPreview) ShowGhost(plan.Unit.Position, preview: true);
            else if (plan.WaypointCount > 0 || plan.ChoosingFacing) ShowGhost(plan.Destination);
            else HideGhost();
            hud.RefreshActions();
        }

        private void ShowGhost(Hex hex, bool preview = false)
        {
            SetStationaryGhost(hex.Equals(plan.Unit.Position));
            ghost.transform.localPosition = Position(hex) + Vector3.up * elevationStep *
                (preview ? plan.PreviewBuildingLevel(hex) : plan.DestinationBuildingLevel);
            if ((preview ? plan.PreviewSurfaceElevation(hex) : plan.IsSwimming ? plan.LockedBridge[^1].Altitude : plan.DestinationBridgeLevel) is { } deck)
            {
                var pos = ghost.transform.localPosition;
                pos.y = deck * elevationStep;
                ghost.transform.localPosition = pos;
            }
            var resting = ghost.transform.localPosition;
            if (plan.IsFlight)
            {
                var step = preview ? flightPath[^1] : plan.FlightDestination.Value;
                float altitude = MovementOverlay.FlightPosition(map, step, elevationStep, plan.Unit.Definition.Profile).y;
                if (!step.Altitude.HasValue)
                {
                    float rest = rampRestHeight(hex, altitude);
                    if (rest > altitude)
                    {
                        resting.y = altitude = rest;
                        ghost.transform.localPosition = resting;
                    }
                }
                ghost.SetFlightHeight(altitude);
            }
            else
            {
                resting.y = rampRestHeight(hex, resting.y);
                ghost.transform.localPosition = resting;
            }
            ghost.Face(facing);
            ghost.gameObject.SetActive(true);
        }

        private void HideGhost()
        {
            SetStationaryGhost(false);
            if (ghost != null) ghost.gameObject.SetActive(false);
        }

        private void SetStationaryGhost(bool show)
        {
            if (show == showingStationaryGhost) return;
            showingStationaryGhost = show;
            if (units.Selected != null) units.Selected.ShowVisuals(!show);
        }

        private Vector3 Position(Hex hex) => MovementOverlay.Position(map, hex, elevationStep,
            plan.IsFlight ? null : plan.Unit.Definition.Profile);
    }
}
