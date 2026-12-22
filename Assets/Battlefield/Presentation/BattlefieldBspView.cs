using System;

namespace AlphaStrike.Battlefield
{
    internal enum BspCommand { Buy, Refund, Aim, Confirm, Back, Ready, LightCover, HeavyCover, Decline }

    public sealed partial class BattlefieldView
    {
        private bool nextBspEnabled = true, aimBsp;
        private static readonly int[] bspBudgets = { 5, 12, 20, 35 };
        private static readonly string[] bspTierNames = { "Extraction Raid", "Objective Raid", "Diversionary Raid", "Planetary Assault" };
        private int bspTier = 1;
        private BattlefieldSupport bspKind;
        private Hex? bspPoint, bspLaneEnd, bspHover;
        private UnitState bspTarget, bspHoverTarget;
        private string bspDetails;

        private void ConfigureBsp() => hud.ConfigureBsp(() => nextBspEnabled, () => nextBspEnabled = !nextBspEnabled,
            () =>
            {
                bspKind = BattlefieldSupport.LightStrike;
                ShowMap(MapSize.Standard, 0, scenario: BattlefieldFixture.BattlefieldSupport);
            }, () => $"{bspTierNames[bspTier]} · {bspBudgets[bspTier]} per side",
            () => bspTier = (bspTier + 1) % bspBudgets.Length, RunBsp);

        private static int BspButton(BspCommand command) => 1 << (int)command;
        private bool BspCombat => units.Turn.Phase == TurnPhase.Combat && units.Turn.Conclusion == BattleConclusion.Ongoing;
        private static bool BspOffensive(BattlefieldSupport kind) =>
            SupportRules.Profile(kind).Target is SupportTarget.Unit or SupportTarget.Point or SupportTarget.Lane;

        private bool HasOffensiveBsp(BattleTurn turn, Team side)
        {
            for (int i = 0; i < SupportRules.Count; i++)
                if (BspOffensive((BattlefieldSupport)i) && turn.SupportCount(side, (BattlefieldSupport)i) > 0) return true;
            return false;
        }

        private void RefreshBsp()
        {
            var turn = units.Turn;
            if (turn == null || map == null) return;
            if (turn.SupportDefender is { } defender && turn.IncomingSupport is { } incoming)
            {
                const BattlefieldSupport light = BattlefieldSupport.LightAirCover, heavy = BattlefieldSupport.HeavyAirCover;
                int choices = BspButton(BspCommand.Decline);
                string message = $"{defender} defense · {incoming.Profile.Name} incoming";
                if (turn.CanRespondWith(defender, light))
                {
                    choices |= BspButton(BspCommand.LightCover);
                    message += $"\nLight TN {SupportRules.AirCoverNumber(light, incoming.Kind)}";
                }
                if (turn.CanRespondWith(defender, heavy))
                {
                    choices |= BspButton(BspCommand.HeavyCover);
                    message += $"\nHeavy TN {SupportRules.AirCoverNumber(heavy, incoming.Kind)}";
                }
                hud.ShowBsp(message, choices);
                return;
            }
            bool setup = turn.SupportSetupTeam.HasValue;
            var active = turn.SupportSetupTeam ?? turn.ActiveTeam;
            if (!active.HasValue || (!setup && (!BspCombat || !HasOffensiveBsp(turn, active.Value))))
            {
                CancelBsp();
                hud.ShowBsp(null);
                return;
            }
            var profile = SupportRules.Profile(bspKind);
            if (aimBsp)
            {
                int buttons = BspButton(BspCommand.Back);
                if (!setup) buttons |= BspButton(BspCommand.Confirm);
                string instruction = profile.Target switch
                {
                    SupportTarget.Minefield => "Choose a minefield center",
                    SupportTarget.Unit => "Choose an opposing unit",
                    SupportTarget.Lane when bspPoint.HasValue => "Choose the lane end, four hexes from the start",
                    SupportTarget.Lane => "Choose a lane start",
                    _ => "Choose an impact hex"
                };
                hud.ShowBsp($"{profile.Name}\n{bspDetails ?? instruction}", buttons,
                    BspButton(BspCommand.Back) | (CanConfirmBsp() ? BspButton(BspCommand.Confirm) : 0));
                return;
            }

            hud.ShowBspCards(turn, active.Value, setup, bspDetails);
        }

        private void RunBsp(BspCommand command, BattlefieldSupport? option)
        {
            var turn = units.Turn;
            if (turn == null || animation.Busy) return;
            if (turn.SupportDefender is { } defender)
            {
                bool accepted = command switch
                {
                    BspCommand.LightCover => turn.RespondToSupport(defender, BattlefieldSupport.LightAirCover),
                    BspCommand.HeavyCover => turn.RespondToSupport(defender, BattlefieldSupport.HeavyAirCover),
                    BspCommand.Decline => turn.RespondToSupport(defender, null),
                    _ => false
                };
                if (accepted)
                {
                    hud.ShowTurn(turn);
                    EnsureActingSelection();
                }
                RefreshBsp();
                return;
            }
            bool setup = turn.SupportSetupTeam.HasValue;
            if ((turn.SupportSetupTeam ?? turn.ActiveTeam) is not { } side || (!setup && !BspCombat)) return;
            bspDetails = null;
            switch (command)
            {
                case BspCommand.Buy when option is { } purchase: turn.PurchaseSupport(side, purchase); break;
                case BspCommand.Refund when option is { } refund: turn.RefundSupport(side, refund); break;
                case BspCommand.Aim when option is { } aim:
                    if (turn.SupportCount(side, aim) == 0 ||
                        (setup ? SupportRules.Profile(aim).Target != SupportTarget.Minefield : !BspOffensive(aim))) break;
                    bspKind = aim;
                    ClearShot();
                    aimBsp = true;
                    break;
                case BspCommand.Confirm: ConfirmBsp(); break;
                case BspCommand.Back: CancelBsp(); break;
                case BspCommand.Ready:
                    if (turn.CompleteSupportSetup(side))
                    {
                        bspKind = BattlefieldSupport.LightStrike;
                        turn.RollInitiative();
                        hud.ShowTurn(turn);
                        EnsureActingSelection();
                    }
                    else bspDetails = "Place or refund purchased minefields before locking support.";
                    break;
            }
            RefreshBsp();
        }

        private bool ReadBspBoard(Hex? hex, UnitState target)
        {
            var turn = units.Turn;
            if (!aimBsp) return turn.SupportDefender.HasValue;
            if (!hex.HasValue) return true;
            var profile = SupportRules.Profile(bspKind);
            if (turn.SupportSetupTeam is { } side)
            {
                if (turn.PlaceSupportMinefield(side, bspKind, hex.Value)) CancelBsp();
            }
            else if (profile.Target == SupportTarget.Lane)
            {
                if (bspPoint.HasValue && Nullable.Equals(bspLaneEnd, hex)) ConfirmBsp();
                else if (!bspPoint.HasValue || bspLaneEnd.HasValue)
                {
                    bspPoint = hex;
                    bspLaneEnd = null;
                }
                else if (BspAt(bspPoint.Value, null, hex).Legal) bspLaneEnd = hex;
            }
            else if (Nullable.Equals(bspPoint, hex) && (profile.Target != SupportTarget.Unit || bspTarget == target)) ConfirmBsp();
            else if (BspAt(hex.Value, target, null).Legal)
            {
                bspPoint = hex;
                bspTarget = profile.Target == SupportTarget.Unit ? target : null;
            }
            bspHover = null;
            if (aimBsp) PreviewBsp(hex, target);
            RefreshBsp();
            return true;
        }

        private SupportPreview BspAt(Hex point, UnitState target, Hex? end) =>
            units.Turn.PreviewSupport(units.Turn.ActiveTeam ?? Team.Allied, bspKind, point, target, end);

        private void PreviewBsp(Hex? hover, UnitState target)
        {
            if (Nullable.Equals(bspHover, hover) && bspHoverTarget == target) return;
            bspHover = hover;
            bspHoverTarget = target;
            var profile = SupportRules.Profile(bspKind);
            if (units.Turn.SupportSetupTeam is { } side)
            {
                bool canPlace = hover.HasValue && units.Turn.CanPlaceSupportMinefield(side, bspKind, hover.Value);
                movement.DrawBsp(map, hover ?? default, canPlace ? profile.Radius : -1);
                bspDetails = canPlace ? $"Place · TN {profile.Number} · {profile.Damage} damage" : null;
                return;
            }

            var point = bspPoint ?? hover;
            var end = bspLaneEnd ?? (bspPoint.HasValue && profile.Target == SupportTarget.Lane ? hover : null);
            if (!point.HasValue)
            {
                movement.DrawBsp(map, default, -1);
                bspDetails = null;
                return;
            }
            var preview = BspAt(point.Value, bspPoint.HasValue ? bspTarget : target, end);
            HexDirection? lane = preview.Legal && end.HasValue && SupportRules.TryLane(point.Value, end.Value, out var direction)
                ? direction : null;
            movement.DrawBsp(map, point.Value, preview.Legal ? profile.Radius : bspPoint.HasValue && profile.Target == SupportTarget.Lane ? 0 : -1, lane);
            string damage = profile.Fringe > 0 ? $"{profile.Damage} inner / {profile.Fringe} outer" : profile.Damage.ToString();
            bspDetails = preview.Legal
                ? $"TN {profile.Number} · {preview.HitChance:P1} · {damage} damage" +
                  (profile.Target == SupportTarget.Point ? " · scatters on miss" : profile.Target == SupportTarget.Lane ? " per target" : "")
                : preview.Reason;
        }

        private bool CanConfirmBsp() => bspPoint is { } point && BspAt(point, bspTarget, bspLaneEnd).Legal;

        private bool ConfirmBsp()
        {
            if (!aimBsp || animation.Busy || units.Turn.ActiveTeam is not { } side ||
                bspPoint is not { } point || !units.Turn.DeclareSupport(side, bspKind, point, bspTarget, bspLaneEnd)) return false;
            CancelBsp();
            hud.ShowTurn(units.Turn);
            EnsureActingSelection();
            RefreshBsp();
            return true;
        }

        private bool CancelBsp()
        {
            bool active = aimBsp;
            aimBsp = false;
            bspPoint = bspLaneEnd = bspHover = null;
            bspTarget = bspHoverTarget = null;
            bspDetails = null;
            if (active && map != null) movement.DrawBsp(map, default, -1);
            return active;
        }

        private void DrawBspMines() => movement.DrawBspMines(map, units.Turn.SupportMinefields, units.Turn.SupportSetupTeam);
    }
}
