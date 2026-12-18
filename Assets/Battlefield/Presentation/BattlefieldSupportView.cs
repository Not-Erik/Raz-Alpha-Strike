using System;
using UnityEngine;

namespace AlphaStrike.Battlefield
{
    public sealed partial class BattlefieldView
    {
        private enum SupportAim { None, Tag, Narc, Artillery, Homing, Guide, Probe }
        private SupportAim supportAim;
        private int artilleryIndex;
        private ArtilleryAmmo artilleryAmmo;
        private Hex? supportPoint;
        private UnitState supportTarget;
        private BattlefieldMap auraMap;
        private Hex auraCenter;
        private int auraRadius;
        private string supportDetails;

        private void ConfigureSupport()
        {
            hud.ConfigureSupport(() => BeginSupport(SupportAim.Tag), () => BeginSupport(SupportAim.Artillery),
                () => BeginSupport(SupportAim.Probe), () => BeginSupport(SupportAim.Narc),
                () => BeginSupport(SupportAim.Homing), () => BeginSupport(SupportAim.Guide), mode =>
                {
                    if (!units.Turn.SwitchEcm(units.Selected?.State, mode)) return;
                    EnsureActingSelection();
                    RefreshSupport();
                }, CycleArtilleryAmmo, () => ToggleSplitFire(false), () => ToggleSplitFire(true),
                () => ApplyEndOption(stealth: false), () => ApplyEndOption(stealth: true), ClearWoods);
        }

        private void ClearWoods()
        {
            if (animation.Busy || !units.Turn.DeclareWoodsClearance(units.Selected?.State)) return;
            ClearShot();
            EnsureActingSelection();
        }

        private void ApplyEndOption(bool stealth)
        {
            if (animation.Busy) return;
            var turn = units.Turn;
            var unit = units.Selected?.State;
            if (!(stealth ? turn.ToggleStealth(unit) : turn.DeliberatelyOverheat(unit))) return;
            hud.ShowTurn(turn);
            RefreshSupport();
            EnsureActingSelection();
        }

        private void RefreshSupport()
        {
            var unit = units.Selected?.State;
            var turn = units.Turn;
            if (turn == null || map == null) return;
            int radius = ElectronicRules.CoverageRadius(unit);
            var center = unit?.Position ?? default;
            if (auraMap != map || auraCenter.Equals(center) == false || auraRadius != radius)
            {
                movement.DrawAura(map, center, radius);
                auraMap = map;
                auraCenter = center;
                auraRadius = radius;
            }
            int index = NextArtillery(unit, supportAim == SupportAim.Artillery ? artilleryIndex : 0);
            bool canSwitch = turn.CanSwitchEcm(unit);
            string status = radius == 0 ? null :
                $"{(unit.StealthActive ? "ECCM" : ModeLabel(unit.ElectronicMode))} · {radius} hexes";
            if (unit?.Definition.Profile?.HasAbility("STL") == true)
                status = JoinStatus(status, unit.StealthActive ? "STL on" : "STL off");
            if (movement.Plan is { Active: true } plan)
            {
                if (plan.IsSwimming)
                {
                    if (movement.HoveredHex is { } hover && plan.TrySwimPreview(hover, out int depth, out int cost))
                        status = JoinStatus(status, $"UMU preview · Depth {depth}″ · {cost}″");
                    else status = JoinStatus(status, $"UMU · Depth {plan.DestinationSwimDepth}″ · {plan.LockedCost}″ spent");
                }
                if (plan.PavedRemaining > plan.Remaining) status = JoinStatus(status, $"Paved route · {plan.PavedRemaining}″ remaining");
            }
            hud.ShowSupport(status, supportDetails, turn.CanTag(unit), turn.CanNarc(unit), index >= 0, ElectronicRules.ProbeRadius(unit) > 0,
                canSwitch ? unit.ElectronicMode : null, ElectronicRules.SuiteCount(unit) == 2,
                NextArtillery(unit, 0, homing: true) >= 0, turn.CanGuideHoming(unit), supportAim switch
                {
                    SupportAim.Tag => HudIcon.Tag,
                    SupportAim.Narc => HudIcon.Narc,
                    SupportAim.Probe => HudIcon.Probe,
                    SupportAim.Artillery => HudIcon.Artillery,
                    SupportAim.Homing => HudIcon.Homing,
                    SupportAim.Guide => HudIcon.Guide,
                    _ => null
                }, CanCycleArtilleryAmmo(unit) ? artilleryAmmo.ToString() : null, CanSplitFire(), splitFire && !linkedFire, CanSplitFire(linked: true), linkedFire, turn.CanDeliberatelyOverheat(unit),
                turn.CanToggleStealth(unit), unit?.StealthActive == true, turn.CanClearWoods(unit));
        }

        private static string JoinStatus(string current, string message) => current == null ? message : current + "\n" + message;

        private static string ModeLabel(ElectronicMode mode) =>
            mode == ElectronicMode.Split ? "ECM + ECCM" : mode == ElectronicMode.Eccm ? "ECCM" : "ECM";

        private int NextArtillery(UnitState unit, int first, bool homing = false)
        {
            if (unit == null) return -1;
            int count = unit.Definition.Artillery.Count;
            for (int offset = 0; offset < count; offset++)
            {
                int index = (first + offset) % count;
                if ((!homing || unit.Definition.Artillery[index].SupportsHoming) &&
                    units.Turn.ArtilleryRemaining(unit, index) > 0) return index;
            }
            return -1;
        }

        private void BeginSupport(SupportAim aim)
        {
            CancelBsp();
            if (animation.Busy || movement.IsAiming || movement.ContactPending || loadingBay.HasValue ||
                units.Turn.DismountCarrier != null) return;
            var unit = units.Selected?.State;
            bool homing = aim == SupportAim.Homing;
            int next = NextArtillery(unit, supportAim == aim ? artilleryIndex + 1 : 0, homing);
            if ((aim == SupportAim.Artillery || homing) && next < 0 || aim == SupportAim.Tag && !units.Turn.CanTag(unit) ||
                aim == SupportAim.Guide && !units.Turn.CanGuideHoming(unit) ||
                aim == SupportAim.Narc && !units.Turn.CanNarc(unit) || aim == SupportAim.Probe && ElectronicRules.ProbeRadius(unit) == 0) return;
            ClearShot();
            supportAim = aim;
            artilleryIndex = next;
            supportDetails = aim switch
            {
                SupportAim.Tag => "TAG · choose a target",
                SupportAim.Narc => "Narc · choose a target",
                SupportAim.Artillery => $"{unit.Definition.Artillery[next].Code} · choose an impact hex",
                SupportAim.Homing => "Arrow IV homing · choose a reference hex",
                SupportAim.Guide => "Guide homing artillery · choose a painted target within 21 hexes of the reference hex",
                _ => $"Probe · choose a target within {ElectronicRules.ProbeRadius(unit)} hexes"
            };
            RefreshSupport();
        }

        private bool CancelSupport()
        {
            if (supportAim == SupportAim.None) return false;
            supportAim = SupportAim.None;
            supportPoint = null;
            supportTarget = null;
            supportDetails = null;
            artilleryAmmo = ArtilleryAmmo.Standard;
            lastSupportHover = null;
            lastSupportUnit = null;
            if (map != null) movement.DrawBlast(map, default, -1);
            return true;
        }

        private Hex? lastSupportHover;
        private UnitState lastSupportUnit;

        private bool CanCycleArtilleryAmmo(UnitState unit) => supportAim == SupportAim.Artillery && unit != null &&
            unit.Definition.ArtilleryAmmunition != ArtilleryAmmo.Standard &&
            units.Turn.CanUseArtilleryAmmunition(unit, artilleryIndex, unit.Definition.ArtilleryAmmunition);

        private void CycleArtilleryAmmo()
        {
            var unit = units.Selected?.State;
            if (!CanCycleArtilleryAmmo(unit) || animation.Busy) return;
            artilleryAmmo = artilleryAmmo == ArtilleryAmmo.Standard ? unit.Definition.ArtilleryAmmunition : ArtilleryAmmo.Standard;
            var previewHex = supportPoint ?? lastSupportHover;
            var target = supportPoint.HasValue ? supportTarget : lastSupportUnit;
            lastSupportHover = null;
            if (previewHex.HasValue) PreviewSupport(previewHex, target);
            else supportDetails = $"{unit.Definition.Artillery[artilleryIndex].Code} · {artilleryAmmo} · choose an impact hex";
            RefreshSupport();
        }

        private ArtilleryPreview ArtilleryAt(Hex hex, UnitState target)
        {
            var turn = units.Turn;
            var shooter = units.Selected.State;
            if (supportAim == SupportAim.Homing) return turn.PreviewArtillery(shooter, artilleryIndex, hex, homing: true);
            var shot = turn.PreviewArtillery(shooter, artilleryIndex, hex, target, ammunition: artilleryAmmo);
            return shot.Legal || target == null ? shot : turn.PreviewArtillery(shooter, artilleryIndex, hex, ammunition: artilleryAmmo);
        }

        private void PreviewSupport(Hex? hex, UnitState target)
        {
            hex = supportPoint ?? hex;
            target = supportPoint.HasValue ? supportTarget : target;
            if (Nullable.Equals(lastSupportHover, hex) && lastSupportUnit == target) return;
            lastSupportHover = hex;
            lastSupportUnit = target;
            if (!hex.HasValue) { movement.DrawBlast(map, default, -1); return; }
            var turn = units.Turn;
            var unit = units.Selected.State;
            if (supportAim is SupportAim.Artillery or SupportAim.Homing)
            {
                var shot = ArtilleryAt(hex.Value, target);
                movement.DrawBlast(map, hex.Value, shot.Legal ? shot.Radius : -1);
                string timing = shot.FlightTurns == 0 ? "This turn" : $"Impact turn {turn.Number + shot.FlightTurns}";
                string style = shot.Homing ? "Homing · requires TAG on arrival" : shot.FlightTurns > 0 ? "Off-board fire" :
                    shot.Spotter == null ? "Direct fire" : "Indirect fire";
                string effect = shot.Homing ? shot.DamageAt(0).ToString() : shot.Ammunition == ArtilleryAmmo.Cluster
                    ? $"{shot.DamageAt(0)}/{shot.Fringe} (core/fringe)"
                    : $"{shot.DamageAt(0)}/{shot.DamageAt(2)}";
                if (shot.Ammunition == ArtilleryAmmo.Illumination) effect = $"Illumination · {shot.Radius} hexes · 10 turns";
                if (shot.Ammunition == ArtilleryAmmo.Flechette) effect += " · conventional infantry";
                supportDetails = shot.Legal
                    ? $"{shot.Profile.Code} · {style}\n{timing} · {HudIcons.Mark(HudIcon.Dice)} {shot.Number} · {HudIcons.Mark(HudIcon.Hit)} {shot.HitChance:P1} · {HudIcons.Mark(HudIcon.Damage)} " +
                      effect +
                      (supportPoint.HasValue ? " · Space" : "") : shot.Reason;
            }
            else if ((supportAim == SupportAim.Tag || supportAim == SupportAim.Narc) && target != null)
            {
                var shot = supportAim == SupportAim.Tag ? turn.PreviewTag(unit, target) : turn.PreviewNarc(unit, target);
                supportDetails = shot.Legal ? $"{(supportAim == SupportAim.Tag ? "TAG" : "Narc")} · {HudIcons.Mark(HudIcon.Dice)} {shot.Number} · {HudIcons.Mark(HudIcon.Hit)} {shot.PointHitChance:P1}" +
                    (supportPoint.HasValue ? " · Space" : "") : shot.Reason;
            }
            else if (supportAim == SupportAim.Guide && target != null)
                supportDetails = turn.CanGuideHoming(unit, target) ? "Guide to this TAG target · confirm" : "Target has no eligible TAG designation";
            else if (supportAim == SupportAim.Probe && target != null)
                supportDetails = turn.CanScan(unit, target) ? "Probe contact" : "Outside probe range or jammed";
        }

        private void PickSupport(Hex? hex, UnitState target)
        {
            if (!hex.HasValue) return;
            if (supportAim == SupportAim.Probe)
            {
                if (units.Turn.CanScan(units.Selected.State, target))
                    hud.ShowProbeScan(target);
                CancelSupport();
                return;
            }
            if (Nullable.Equals(supportPoint, hex) && supportTarget == target)
            {
                ConfirmSupport();
                return;
            }
            supportPoint = hex;
            supportTarget = target;
            lastSupportHover = null;
            PreviewSupport(hex, target);
        }

        private bool ConfirmSupport()
        {
            if (!supportPoint.HasValue || animation.Busy) return false;
            var unit = units.Selected?.State;
            var turn = units.Turn;
            bool accepted = supportAim == SupportAim.Tag ? turn.DeclareTag(unit, supportTarget) :
                supportAim == SupportAim.Narc ? turn.DeclareNarc(unit, supportTarget) :
                supportAim == SupportAim.Guide ? turn.GuideHoming(unit, supportTarget) :
                supportAim == SupportAim.Homing ? turn.DeclareArtillery(unit, artilleryIndex, supportPoint.Value, homing: true) :
                supportAim == SupportAim.Artillery &&
                (supportTarget != null && turn.DeclareArtillery(unit, artilleryIndex, supportPoint.Value, supportTarget, ammunition: artilleryAmmo) ||
                    turn.DeclareArtillery(unit, artilleryIndex, supportPoint.Value, ammunition: artilleryAmmo));
            if (!accepted) return false;
            CancelSupport();
            hud.ShowTurn(turn);
            EnsureActingSelection();
            return true;
        }
    }
}
