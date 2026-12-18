using UnityEngine;

namespace AlphaStrike.Battlefield
{
    public sealed partial class BattlefieldView
    {
        private readonly UnitPiece[] splitTargets = new UnitPiece[2];
        private readonly BattleTurn.SplitShot[] splitShots = new BattleTurn.SplitShot[2];
        private UnitState splitAvailabilityActor;
        private bool splitAvailable, linkedAvailable, splitFire, linkedFire;
        private int splitFocus;
        private bool splitReady;
        private AttackPreview splitPrimaryPreview, splitSecondaryPreview;

        private bool CanSplitFire(bool linked = false)
        {
            var turn = units.Turn;
            var actor = units.Selected?.State;
            if (animation.Busy || aimBsp || supportAim != SupportAim.None ||
                !turn.IsCombatAttacker(actor) || turn.SupportDefender.HasValue) return false;
            if (splitAvailabilityActor == actor) return linked ? linkedAvailable : splitAvailable;
            splitAvailabilityActor = actor;
            splitAvailable = linkedAvailable = false;
            bool canSplit = turn.CanSplitWeapons(actor);
            bool hasRear = actor.Definition.Profile.HasRatedAbility("REAR");
            if (canSplit || hasRear)
            {
                foreach (var primary in units.Visuals)
                foreach (var secondary in units.Visuals)
                {
                    if (!splitAvailable && canSplit && FindSplit(primary, secondary, out _, out _)) splitAvailable = true;
                    if (!linkedAvailable && hasRear && FindSplit(primary, secondary, out _, out _, linked: true)) linkedAvailable = true;
                    if ((!canSplit || splitAvailable) && (!hasRear || linkedAvailable)) return linked ? linkedAvailable : splitAvailable;
                }
            }
            return linked ? linkedAvailable : splitAvailable;
        }

        private bool FindSplit(UnitPiece primary, UnitPiece secondary, out BattleTurn.SplitShot first, out BattleTurn.SplitShot second, bool linked = false)
        {
            first = second = default;
            var actor = units.Selected.State;
            if (primary == secondary && (linked || units.Turn.Method != AttackMethod.Standard) || primary.State.Team == actor.Team || secondary.State.Team == actor.Team ||
                primary.State.IsDestroyed || secondary.State.IsDestroyed || primary.State.Carrier != null || secondary.State.Carrier != null)
                return false;
            var turn = units.Turn;
            if (linked)
            {
                if (!turn.TryPreviewRearAndForward(actor, primary.State, secondary.State, out var rear, out var forward)) return false;
                first = new BattleTurn.SplitShot(primary.State, rear.Damage.Minimal ? 1 : rear.Damage.Points, WeaponMode.Rear);
                second = new BattleTurn.SplitShot(secondary.State, forward.Damage.Points);
                return true;
            }
            foreach (var firstMode in SplitModes(actor, primary.State))
            foreach (var secondMode in SplitModes(actor, secondary.State))
            {
                int primaryLimit = turn.SplitPointLimit(actor, primary.State, firstMode);
                int secondaryLimit = turn.SplitPointLimit(actor, secondary.State, secondMode);
                for (int a = primaryLimit; a > 0; a--)
                for (int b = secondaryLimit; b > 0; b--)
                {
                    first = new BattleTurn.SplitShot(primary.State, a, firstMode);
                    second = new BattleTurn.SplitShot(secondary.State, b, secondMode);
                    if (turn.TryPreviewSplitAttack(actor, first, second, out _, out _)) return true;
                }
            }
            return false;
        }

        private bool TrySplit(out AttackPreview first, out AttackPreview second) =>
            linkedFire
                ? units.Turn.TryPreviewRearAndForward(units.Selected?.State, splitShots[0].Target, splitShots[1].Target, out first, out second,
                    overheat, splitShots[1].Flak, splitShots[1].Heat)
                : units.Turn.TryPreviewSplitAttack(units.Selected?.State, splitShots[0], splitShots[1], out first, out second);

        private void ToggleSplitFire(bool linked)
        {
            if (splitFire && linkedFire == linked)
            {
                var focused = splitTargets[splitFocus];
                ClearShot(keepTargetCamera: focused != null);
                if (focused != null) SelectTarget(focused, preferLegalWeapon: true);
                RefreshSupport();
                return;
            }
            if (!CanSplitFire(linked)) return;
            var initial = shotTarget;
            ClearShot(keepTargetCamera: initial != null);
            splitFire = true;
            linkedFire = linked;
            physicalSelected = false;
            if (initial == null || !SelectSplitTarget(initial)) RefreshSplitFire();
            RefreshSupport();
        }

        private bool SelectSplitTarget(UnitPiece piece)
        {
            bool sameTarget = !linkedFire && units.Turn.Method == AttackMethod.Standard && splitTargets[1] == null;
            if (piece == splitTargets[1] || piece == splitTargets[0] && !sameTarget)
            {
                FocusSplitTarget(piece == splitTargets[0] ? 0 : 1);
                return true;
            }
            if (splitTargets[1] != null) return false;
            if (splitTargets[0] != null)
            {
                if (!FindSplit(splitTargets[0], piece, out var first, out var second, linkedFire)) return false;
                splitShots[0] = first;
                splitShots[1] = second;
                splitTargets[1] = piece;
                FocusSplitTarget(1);
            }
            else
            {
                foreach (var other in units.Visuals)
                {
                    if (!FindSplit(piece, other, out var first, out _, linkedFire)) continue;
                    splitTargets[0] = piece;
                    splitShots[0] = first;
                    FocusSplitTarget(0);
                    return true;
                }
                return false;
            }
            return true;
        }

        private void FocusSplitTarget(int slot)
        {
            if (splitTargets[slot] == null) return;
            splitFocus = slot;
            var target = splitTargets[slot];
            if (shotTarget != target) FocusTarget(target.FocusPoint);
            shotTarget = target;
            RefreshSplitFire();
        }

        private bool CycleSplitTarget()
        {
            if (splitTargets[1] != null)
            {
                FocusSplitTarget(1 - splitFocus);
                return true;
            }
            foreach (var piece in units.Visuals)
                if ((piece != splitTargets[0] || !linkedFire && units.Turn.Method == AttackMethod.Standard) && SelectSplitTarget(piece)) return true;
            return false;
        }

        private void RemoveSplitTarget(int slot)
        {
            if (!splitFire || splitTargets[slot] == null) return;
            units.MarkTarget(splitTargets[slot], false);
            if (slot == 0)
            {
                if (linkedFire && splitTargets[1] != null) units.MarkTarget(splitTargets[1], false);
                splitTargets[0] = linkedFire ? null : splitTargets[1];
                splitShots[0] = splitShots[1];
            }
            splitTargets[1] = null;
            splitShots[1] = default;
            overheat = 0;
            if (splitTargets[0] != null) FocusSplitTarget(0);
            else
            {
                shotTarget = null;
                if (targetingZoom is { } previous) EaseZoom(previous);
                targetingZoom = null;
                focusGoal = null;
                RefreshSplitFire();
            }
        }

        private bool TryEditSplit(int slot, BattleTurn.SplitShot shot, bool apply = false)
        {
            var original = splitShots[slot];
            splitShots[slot] = shot;
            bool legal = splitTargets[1] != null && TrySplit(out _, out _);
            if (!legal || !apply) splitShots[slot] = original;
            return legal;
        }

        private void EditSplitPoints(int slot, int delta)
        {
            if (!splitFire || linkedFire) return;
            var shot = splitShots[slot];
            if (TryEditSplit(slot, new BattleTurn.SplitShot(shot.Target, shot.Points + delta, shot.Mode, shot.Flak, shot.Heat, shot.Overheat), true)) FocusSplitTarget(slot);
        }

        private System.Collections.Generic.List<WeaponMode> SplitModes(UnitState actor, UnitState target)
        {
            var modes = new System.Collections.Generic.List<WeaponMode>();
            var last = units.Turn.AlternateAmmunitionEnabled ? WeaponMode.SwarmILrm : WeaponMode.Torpedo;
            for (var mode = WeaponMode.Direct; mode <= last; mode++)
                if (units.Turn.SplitPointLimit(actor, target, mode) > 0) modes.Add(mode);
            return modes;
        }

        private bool OtherSplitMode(int slot, bool apply = false, int direction = 1)
        {
            if (linkedFire || units.Turn.Method == AttackMethod.Standard) return false;
            var shot = splitShots[slot];
            var modes = SplitModes(units.Selected.State, shot.Target);
            for (int step = 1; step < modes.Count; step++)
            {
                int index = modes.IndexOf(shot.Mode);
                var mode = modes[(index + step * direction + modes.Count) % modes.Count];
                if (mode != shot.Mode && TryEditSplit(slot, new BattleTurn.SplitShot(shot.Target, shot.Points,
                    mode, overheat: shot.Overheat), apply)) return true;
            }
            return false;
        }

        private int SplitOverheatLimit(AttackPreview preview) =>
            linkedFire ? (splitFocus == 1 ? units.Turn.MaxOverheat(units.Selected.State, preview) : 0) :
            Mathf.Min(units.Turn.MaxOverheat(units.Selected.State, preview),
                units.Selected.State.Overheat - splitShots[1 - splitFocus].Overheat);

        private void ChangeSplitOverheat(int delta)
        {
            if (!splitReady || linkedFire && splitFocus != 1) return;
            var preview = splitFocus == 0 ? splitPrimaryPreview : splitSecondaryPreview;
            var shot = splitShots[splitFocus];
            int next = Mathf.Clamp((linkedFire ? overheat : shot.Overheat) + delta, 0, SplitOverheatLimit(preview));
            if (linkedFire) overheat = next;
            else if (!TryEditSplit(splitFocus, new BattleTurn.SplitShot(shot.Target, shot.Points, shot.Mode,
                shot.Flak, shot.Heat, next), true)) return;
            RefreshSplitFire();
        }

        private void CycleSplitDesignation(bool heat)
        {
            if (linkedFire && splitFocus == 0 || !TrySplit(out var first, out var second)) return;
            var preview = splitFocus == 0 ? first : second;
            var shot = splitShots[splitFocus];
            int current = heat ? preview.Allocation.Heat : preview.Allocation.Flak;
            int limit = preview.DesignationRolls;
            for (int offset = 1; offset <= limit; offset++)
            {
                int next = (current + offset) % (limit + 1);
                var edit = new BattleTurn.SplitShot(shot.Target, shot.Points, shot.Mode,
                    heat ? preview.Allocation.Flak : next, heat ? next : preview.Allocation.Heat, shot.Overheat);
                if (TryEditSplit(splitFocus, edit, true))
                {
                    RefreshSplitFire();
                    return;
                }
            }
        }

        private void RefreshSplitFire()
        {
            bool ready = splitReady = TrySplit(out splitPrimaryPreview, out splitSecondaryPreview);
            shotLegal = ready;
            if (shotTarget != null)
            {
                var preview = ready ? (splitFocus == 0 ? splitPrimaryPreview : splitSecondaryPreview) :
                    units.Turn.PreviewAttack(units.Selected.State, shotTarget.State, mode: splitShots[0].Mode, overheat: 0);
                bool cycle = ready && OtherSplitMode(splitFocus);
                PreviewShot(shotTarget.State.Position, ModelDesignation(shotTarget.State), preview, false, showWeaponPanel: false);
                shotLegal = ready;
                int maxOv = ready ? SplitOverheatLimit(preview) : 0;
                hud.ShowShot(ModelDesignation(shotTarget.State), preview, ready, linkedFire ? (splitFocus == 1 ? overheat : 0) : splitShots[splitFocus].Overheat, maxOv,
                    legalModes: cycle ? 2 : 1, canCycle: cycle, canAllocate: ready);
            }
            else
            {
                sightLine.enabled = false;
                hud.ShowShot(null, null);
            }
            hud.ShowSplitDraft(ready, linkedFire, units.Turn.Method == AttackMethod.Standard);
            for (int i = 0; i < splitTargets.Length; i++)
            {
                var target = splitTargets[i];
                if (target != null) units.MarkTarget(target, true);
                var shot = splitShots[i];
                int points = ready && units.Turn.Method == AttackMethod.Standard ? (i == 0 ? splitPrimaryPreview : splitSecondaryPreview).MaximumDamage : shot.Points;
                hud.ShowSplitRow(i, target == null ? null : ModelDesignation(target.State), points, i == splitFocus,
                    !linkedFire && target != null && TryEditSplit(i, new BattleTurn.SplitShot(shot.Target, shot.Points - 1, shot.Mode, shot.Flak, shot.Heat, shot.Overheat)),
                    !linkedFire && target != null && TryEditSplit(i, new BattleTurn.SplitShot(shot.Target, shot.Points + 1, shot.Mode, shot.Flak, shot.Heat, shot.Overheat)));
            }
        }

        private void UpdateSplitTip(UnitPiece hovered)
        {
            bool ready = splitReady;
            for (int i = 0; i < splitTargets.Length; i++)
            {
                var target = splitTargets[i];
                hud.PlaceSplitMarker(i, target == null ? default : viewCamera.WorldToScreenPoint(target.FocusPoint),
                    target != null && ready && (i == 0 || target != splitTargets[0]) ?
                        (i == 0 ? splitPrimaryPreview : splitSecondaryPreview).MaximumDamage : 0);
            }
            int index = hovered == null ? splitFocus : hovered == splitTargets[1] ? 1 : hovered == splitTargets[0] ? 0 : -1;
            if (index < 0)
            {
                hud.ShowFloatingAttack(default, null);
                return;
            }
            var piece = splitTargets[index];
            if (piece == null || !ready)
            {
                hud.ShowFloatingAttack(default, null);
                return;
            }
            var state = piece.State;
            ShowTipAt(state.Position, hud.AttackTip(index == 0 ? splitPrimaryPreview : splitSecondaryPreview), state.Definition.Profile,
                state.Altitude ?? state.BridgeDeckLevel);
        }

        private bool ConfirmSplitFire()
        {
            if (!splitFire || splitTargets[1] == null) return false;
            var first = splitShots[0];
            var second = splitShots[1];
            var turn = units.Turn;
            bool declared = linkedFire
                ? turn.DeclareRearAndForward(units.Selected.State, first.Target, second.Target, overheat, second.Flak, second.Heat)
                : turn.DeclareSplitAttack(units.Selected.State, first, second);
            if (!declared) return false;
            ClearShot();
            hud.ShowTurn(turn);
            EnsureActingSelection();
            return true;
        }

        private void ClearSplitFire()
        {
            splitAvailabilityActor = null;
            if (!splitFire) return;
            for (int i = 0; i < splitTargets.Length; i++)
            {
                if (splitTargets[i] != null) units.MarkTarget(splitTargets[i], false);
                splitTargets[i] = null;
                splitShots[i] = default;
            }
            splitFocus = 0;
            splitFire = linkedFire = false;
            hud.HideSplitDraft();
        }
    }
}
