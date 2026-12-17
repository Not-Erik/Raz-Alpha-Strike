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
        internal MovementMode Mode => plan?.Mode ?? MovementMode.None;
        internal PhysicalAttackIntent AttackIntent => plan?.AttackIntent ?? PhysicalAttackIntent.None;
        internal bool SetAttackIntent(PhysicalAttackIntent intent)
        {
            if (plan?.SetAttackIntent(intent) != true) return false;
            ContactTarget = null;
            Refresh();
            return true;
        }
        internal MovementPlan Plan => plan;
        internal UnitState ContactTarget { get; private set; }
        internal PhysicalAttackPreview? ContactPreview { get; private set; }
        internal bool IsAiming => facingPointerId.HasValue;
        private readonly List<Hex> path = new();
        private readonly List<Hex> contactDestinations = new(6);
        private UnitState hoveredContact;
        private MovementPlan plan;
        private UnitPiece ghost;
        private BattlefieldMap map;
        private Hex? lastHover;
        private HexDirection facing;
        private Vector2? lastPointer;
        private Vector2 facingPress;
        private int? facingPointerId;
        private const float FacingDeadZonePixels = 6f;
        private bool showingStationaryGhost;

        internal MovementInteraction(BattlefieldUnits units, PrototypeHud hud, Transform parent, Camera camera, float elevationStep, MovementAnimation animation, Action onCommitted)
        {
            this.units = units;
            this.hud = hud;
            this.parent = parent;
            this.camera = camera;
            this.elevationStep = elevationStep;
            this.animation = animation;
            this.onCommitted = onCommitted;
            overlay = new MovementOverlay(parent);
            hud.CreateMovementBar(Undo, Cancel);
        }

        internal bool Active => plan != null && plan.Active;
        internal bool CanFocusSelection => Active && plan.WaypointCount == 0 && !plan.ChoosingFacing;

        internal void Begin(BattlefieldMap battlefield, MovementMode mode = MovementMode.Ground)
        {
            plan = units.BeginMovement(mode);
            if (plan == null) return;
            map = battlefield;
            facing = plan.Unit.Facing;
            ghost = units.CreateGhost(parent, plan.Unit);
            Refresh();
        }

        internal bool PreviewContact(UnitState target) => plan != null && plan.PreviewAttack(target, out _);

        internal void HoverContact(UnitState target, Hex? hex)
        {
            if (!Active || plan.ChoosingFacing || Nullable.Equals(lastHover, hex) && hoveredContact == target) return;
            lastHover = hex;
            hoveredContact = target;
            ContactPreview = null;
            PhysicalAttackPreview attack = default;
            bool valid = ContactTarget == null ? plan.PreviewAttack(target, out attack) :
                hex.HasValue && plan.PreviewAttack(ContactTarget, hex.Value, out attack);
            if (valid)
            {
                ContactPreview = attack;
                plan.Preview(attack.Destination, path);
                facing = attack.Facing;
                ShowGhost(attack.Destination);
                hud.ShowAction(ContactSummary(attack, ContactTarget == null ? "Click target" : "Click destination"));
            }
            else
            {
                path.Clear();
                HideGhost();
                hud.ShowAction(ContactTarget == null ? "Choose a reachable enemy that has moved" : "Choose a yellow destination");
            }
            overlay.DrawPreview(map, path, elevationStep, plan.Mode == MovementMode.Jump ? plan.Unit.Definition.JumpMove : 0);
        }

        internal bool SelectContact(UnitState target)
        {
            if (!Active || !plan.PreviewAttack(target, out _)) return false;
            ContactTarget = target;
            Refresh();
            return true;
        }

        internal bool PressContact(Hex tile)
        {
            if (!Active || ContactTarget == null) return false;
            if (plan.ChoosingFacing)
            {
                if (tile.Equals(plan.Destination)) return ConfirmPlanned();
                if (!contactDestinations.Contains(tile)) return false;
                Undo();
            }
            if (!plan.PreviewAttack(ContactTarget, tile, out var attack) || !plan.LockAttack(ContactTarget, tile)) return false;
            Refresh();
            facing = attack.Facing;
            ContactPreview = attack;
            ShowGhost(attack.Destination);
            hud.ShowAction(ContactSummary(attack, "Click again or Space"));
            return true;
        }

        internal static string ContactSummary(PhysicalAttackPreview attack, string instruction) =>
            $"TN {attack.Number}  {attack.Hits / 36.0:P1}  ·  Damage {attack.TargetDamage}\nSelf {attack.SelfOnHit}/{attack.SelfOnMiss} hit/miss\n{instruction}";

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
            if (plan.ChoosingFacing)
            {
                // Screen position is device-independent, allowing future touch direction gestures.
                if (overUi || lastPointer == pointer) return;
                lastPointer = pointer;
                if ((pointer - facingPress).sqrMagnitude <= FacingDeadZonePixels * FacingDeadZonePixels) return;
                var plane = new Plane(parent.up, ghost.transform.position);
                var ray = camera.ScreenPointToRay(pointer);
                var startRay = camera.ScreenPointToRay(facingPress);
                if (!plane.Raycast(ray, out float hit) || !plane.Raycast(startRay, out float startHit)) return;
                var delta = parent.InverseTransformVector(ray.GetPoint(hit) - startRay.GetPoint(startHit));
                facing = GroundMovement.SnapFacing(delta.x, delta.z, facing, 0.001);
                ghost.Face(facing);
                return;
            }

            if (overUi) hex = null;
            if (Nullable.Equals(lastHover, hex)) return;
            lastHover = hex;
            if (hex.HasValue && plan.Preview(hex.Value, path))
            {
                facing = plan.ArrivalFacing(path);
                ShowGhost(hex.Value);
            }
            else
            {
                path.Clear();
                facing = plan.ArrivalFacing();
                if (plan.WaypointCount > 0) ShowGhost(plan.Destination);
                else HideGhost();
            }
            overlay.DrawPreview(map, path, elevationStep, plan.Mode == MovementMode.Jump ? plan.Unit.Definition.JumpMove : 0);
        }

        // Returns true only when this press captures the facing gesture.
        internal bool Press(Hex? tile, Vector2 position, int pointerId, bool overUi)
        {
            if (!Active || AttackIntent != PhysicalAttackIntent.None || overUi || plan.ChoosingFacing || !tile.HasValue) return false;
            if (!tile.Value.Equals(plan.Destination))
            {
                if (plan.LockWaypoint(tile.Value)) Refresh();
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
            if (AttackIntent != PhysicalAttackIntent.None) return plan.AttackTarget != null && Commit(facing);
            if (IsAiming) return Commit(facing);
            if (plan.WaypointCount == 0 || !plan.LockDestination()) return false;
            if (Commit(plan.ArrivalFacing())) return true;
            Undo();
            return false;
        }

        private bool Commit(HexDirection finalFacing)
        {
            Hex from = plan.Unit.Position;
            int edges = plan.Mode == MovementMode.Jump ? from.Distance(plan.Destination) : plan.LockedPath.Count - 1;
            if (!plan.Confirm(finalFacing)) return false;
            animation.Start(units.Selected, plan.LockedPath, map, elevationStep, plan.Unit.Movement);
            hud.ShowUnit(plan.Unit);
            hud.RecordMovement(plan.Unit, from, edges);
            hud.ShowTurn(units.Turn);
            Cancel();
            hud.ShowAction("Activation spent");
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
            if (!Active) return;
            if (!plan.Undo())
            {
                if (ContactTarget == null) return;
                ContactTarget = null;
            }
            Refresh();
        }

        internal void ClearContact()
        {
            if (!Active || ContactTarget == null) return;
            if (plan.ChoosingFacing) plan.Undo();
            ContactTarget = null;
            Refresh();
        }

        internal void Cancel()
        {
            facingPointerId = null;
            plan?.Cancel();
            plan = null;
            ContactTarget = null;
            ContactPreview = null;
            if (ghost != null)
            {
                HideGhost();
                UnityEngine.Object.Destroy(ghost.gameObject);
                ghost = null;
            }
            overlay.Clear();
            hud.HideMovementBar();
            hud.ShowAction(null);
        }

        internal void Dispose() => overlay.Dispose();

        private void Refresh()
        {
            path.Clear();
            lastHover = null;
            hoveredContact = null;
            ContactPreview = null;
            facing = plan.ArrivalFacing();
            lastPointer = plan.ChoosingFacing ? facingPress : null;
            hud.ShowAction(AttackIntent != PhysicalAttackIntent.None ?
                (ContactTarget == null ? "Choose a reachable enemy that has moved" : "Choose a yellow destination") :
                plan.ChoosingFacing ? "Facing  /  Release to confirm" :
                plan.Mode == MovementMode.Jump ? (plan.WaypointCount > 0 ? "Jump  /  Hold landing hex" : "Jump  /  Choose landing") :
                plan.WaypointCount > 0 ? $"{plan.Remaining}″ left  /  Hold last waypoint" :
                $"{plan.Remaining}″ left  /  Choose waypoint");
            overlay.DrawPlan(map, plan, elevationStep);
            if (ContactTarget != null)
            {
                if (!plan.ChoosingFacing)
                {
                    contactDestinations.Clear();
                    for (int side = 0; side < 6; side++)
                    {
                        var hex = ContactTarget.Position.Neighbor((HexDirection)side);
                        if (plan.PreviewAttack(ContactTarget, hex, out _)) contactDestinations.Add(hex);
                    }
                }
                overlay.DrawContact(map, contactDestinations, elevationStep);
            }
            overlay.DrawPreview(map, path, elevationStep, plan.Mode == MovementMode.Jump ? plan.Unit.Definition.JumpMove : 0);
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
