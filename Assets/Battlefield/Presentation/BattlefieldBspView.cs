using System;

namespace AlphaStrike.Battlefield
{
    public sealed partial class BattlefieldView
    {
        private enum BspCommand { Previous, Next, Buy, Refund, Aim, Confirm, Back, Ready, LightCover, HeavyCover, Decline }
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
            () => bspTier = (bspTier + 1) % bspBudgets.Length, index => RunBsp((BspCommand)index));

        private static int BspButton(BspCommand command) => 1 << (int)command;
        private bool BspCombat => units.Turn.Phase == TurnPhase.Combat && units.Turn.Conclusion == BattleConclusion.Ongoing;
        private static bool BspOffensive(BattlefieldSupport kind) =>
            SupportRules.Profile(kind).Target is SupportTarget.Unit or SupportTarget.Point or SupportTarget.Lane;

        private bool SelectBsp(Team side, int step, bool setup)
        {
            for (int i = 1; i <= SupportRules.Count; i++)
            {
                var option = (BattlefieldSupport)(((int)bspKind + i * step + SupportRules.Count) % SupportRules.Count);
                if (!setup && (!BspOffensive(option) || units.Turn.SupportCount(side, option) == 0)) continue;
                bspKind = option;
                return true;
            }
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
            if (!active.HasValue || (!setup && (!BspCombat ||
                ((!BspOffensive(bspKind) || turn.SupportCount(active.Value, bspKind) == 0) && !SelectBsp(active.Value, 1, false)))))
            {
                CancelBsp();
                hud.ShowBsp(null);
                return;
            }
            var side = active.Value;
            var profile = SupportRules.Profile(bspKind);
            int count = turn.SupportCount(side, bspKind);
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

            int cycle = BspButton(BspCommand.Previous) | BspButton(BspCommand.Next);
            int shown = cycle | BspButton(BspCommand.Aim);
            int enabled = cycle;
            if (count > 0 && (!setup || profile.Target == SupportTarget.Minefield)) enabled |= BspButton(BspCommand.Aim);
            string text = $"{side} BSP · {profile.Name} ({count})";
            if (setup)
            {
                text += $"\n{turn.RemainingSupportPoints(side)} remaining · {profile.Cost} to buy";
                shown |= BspButton(BspCommand.Buy) | BspButton(BspCommand.Refund) | BspButton(BspCommand.Ready);
                enabled |= BspButton(BspCommand.Ready);
                if (turn.RemainingSupportPoints(side) >= profile.Cost) enabled |= BspButton(BspCommand.Buy);
                if (count > 0) enabled |= BspButton(BspCommand.Refund);
                if (profile.Target != SupportTarget.Minefield) shown &= ~BspButton(BspCommand.Aim);
            }
            hud.ShowBsp(bspDetails ?? text, shown, enabled);
        }

        private void RunBsp(BspCommand command)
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
                case BspCommand.Previous: SelectBsp(side, -1, setup); break;
                case BspCommand.Next: SelectBsp(side, 1, setup); break;
                case BspCommand.Buy: turn.PurchaseSupport(side, bspKind); break;
                case BspCommand.Refund: turn.RefundSupport(side, bspKind); break;
                case BspCommand.Aim:
                    if (turn.SupportCount(side, bspKind) == 0) break;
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
