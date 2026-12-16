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
        private readonly List<Hex> path = new();
        private MovementPlan plan;
        private UnitPiece ghost;
        private BattlefieldMap map;
        private Hex? lastHover;
        private HexDirection facing;
        private Vector2? lastPointer;
        private Vector2 currentPointer;
        private bool showingStationaryGhost;

        internal MovementInteraction(BattlefieldUnits units, PrototypeHud hud, Transform parent, Camera camera, float elevationStep)
        {
            this.units = units;
            this.hud = hud;
            this.parent = parent;
            this.camera = camera;
            this.elevationStep = elevationStep;
            overlay = new MovementOverlay(parent);
            hud.CreateMovementBar(Undo, Cancel);
        }

        internal bool Active => plan != null && plan.Active;
        internal bool CanFocusSelection => Active && plan.WaypointCount == 0 && !plan.ChoosingFacing;

        internal void Begin(BattlefieldMap battlefield)
        {
            Cancel();
            plan = units.BeginMovement();
            if (plan == null) return;
            map = battlefield;
            facing = plan.Unit.Facing;
            ghost = units.CreateGhost(parent, plan.Unit);
            Refresh();
        }

        internal void PositionBar()
        {
            if (!Active || (!plan.ChoosingFacing && plan.WaypointCount == 0)) return;
            var anchor = camera.WorldToScreenPoint(parent.TransformPoint(Position(plan.Destination)));
            anchor.y -= 14 + Screen.height * 0.71f / (2 * camera.orthographicSize);
            hud.PlaceMovementBar(anchor, plan.CanUndo);
        }

        internal void Hover(Hex? hex, Vector2 pointer, bool overUi)
        {
            if (!Active) return;
            currentPointer = pointer;
            if (plan.ChoosingFacing)
            {
                // Screen position is device-independent, allowing future touch direction gestures.
                if (overUi || lastPointer == pointer) return;
                lastPointer = pointer;
                var plane = new Plane(parent.up, ghost.transform.position);
                var ray = camera.ScreenPointToRay(pointer);
                if (!plane.Raycast(ray, out float hit)) return;
                var delta = parent.InverseTransformPoint(ray.GetPoint(hit)) - ghost.transform.localPosition;
                facing = GroundMovement.SnapFacing(delta.x, delta.z, facing, 0.22);
                ghost.Face(facing);
                return;
            }

            if (overUi) hex = null;
            if (Nullable.Equals(lastHover, hex)) return;
            lastHover = hex;
            if (hex.HasValue && plan.Preview(hex.Value, path))
                ShowGhost(hex.Value);
            else
            {
                path.Clear();
                if (plan.WaypointCount > 0) ShowGhost(plan.Destination);
                else HideGhost();
            }
            overlay.DrawPreview(map, path, elevationStep);
        }

        internal void Click(Hex? tile)
        {
            if (!Active) return;
            if (plan.ChoosingFacing)
            {
                if (!plan.Confirm(facing)) return;
                units.ApplySelectedPosition(map, elevationStep);
                hud.ShowUnit(units.Describe());
                Cancel();
                return;
            }

            if (!tile.HasValue) return;
            if (tile.Value.Equals(plan.Destination))
            {
                plan.LockDestination();
                Refresh();
            }
            else if (plan.LockWaypoint(tile.Value)) Refresh();
        }

        internal void Undo()
        {
            if (!Active || !plan.Undo()) return;
            facing = plan.Unit.Facing;
            Refresh();
        }

        internal void Cancel()
        {
            plan?.Cancel();
            plan = null;
            if (ghost != null)
            {
                HideGhost();
                UnityEngine.Object.Destroy(ghost.gameObject);
                ghost = null;
            }
            overlay.Clear();
            hud.HideMovementBar();
        }

        internal void Dispose() => overlay.Dispose();

        private void Refresh()
        {
            path.Clear();
            lastHover = null;
            lastPointer = plan.ChoosingFacing ? currentPointer : null;
            overlay.DrawPlan(map, plan, elevationStep);
            overlay.DrawPreview(map, path, elevationStep);
            if (plan.WaypointCount > 0 || plan.ChoosingFacing) ShowGhost(plan.Destination);
            else
            {
                HideGhost();
                hud.HideMovementBar();
            }
            PositionBar();
        }

        private void ShowGhost(Hex hex)
        {
            SetStationaryGhost(hex.Equals(plan.Unit.Position));
            ghost.transform.localPosition = Position(hex);
            ghost.Face(facing);
            ghost.gameObject.SetActive(true);
        }

        private void HideGhost()
        {
            SetStationaryGhost(false);
            ghost.gameObject.SetActive(false);
        }

        private void SetStationaryGhost(bool show)
        {
            if (show == showingStationaryGhost) return;
            showingStationaryGhost = show;
            if (units.Selected != null) units.Selected.ShowVisuals(!show);
        }

        private Vector3 Position(Hex hex) => MovementOverlay.Position(map, hex, elevationStep);
    }
}
