using System.Collections.Generic;
using UnityEngine;

namespace AlphaStrike.Battlefield
{
    public sealed partial class BattlefieldView
    {
        private const string EnemyCombatAiPref = "AlphaStrike.EnemyCombatAi";
        private CombatUtilityAi combatAi;
        private CombatAiWeights configuredCombatWeights;
        private CombinedArmsAi combinedArmsAi;
        private readonly HashSet<UnitState> evaluatedTag = new(), evaluatedSupport = new();
        private BattleTurn supportBattle;
        private int supportRound;
        private bool enableEnemyCombat;
        private bool UsesCombatAi => fixture is BattlefieldFixture.AiCombatPriority or BattlefieldFixture.AiCombatMixed
            or BattlefieldFixture.AiHeatCooling or BattlefieldFixture.AiHeatFinishing or BattlefieldFixture.AiCombinedArms or BattlefieldFixture.AiAirlift ||
            MissionFixtureAutomated || fixture == BattlefieldFixture.ConstructedArmy &&
                (ActiveScenario != null ? ActiveScenario.AlliedAi || ActiveScenario.EnemyAi :
                    ActiveTacticalBattle == null ? enableEnemyCombat : TacticalAiActive);
        private bool EnemyCombatPending => UsesCombatAi && units?.Turn is
            { Phase: TurnPhase.Combat, Conclusion: BattleConclusion.Ongoing,
                PendingCombatReaction: null, SupportDefender: null } turn && turn.ActiveTeam == AiSide;

        private void ConfigureCombatAi()
        {
            var asset = Resources.Load<TextAsset>("CombatAi");
            configuredCombatWeights = asset == null ? null : JsonUtility.FromJson<CombatAiWeights>(asset.text);
            combatAi = new CombatUtilityAi(configuredCombatWeights, heatRiskWeights, combinedArmsWeights);
            enableEnemyCombat = PlayerPrefs.GetInt(EnemyCombatAiPref, 1) != 0;
            hud.ConfigureAiCombat(
                () => ShowMap(MapSize.Small, 0, scenario: BattlefieldFixture.AiCombatPriority),
                () => ShowMap(MapSize.Small, 0, scenario: BattlefieldFixture.AiCombatMixed),
                () => ShowMap(MapSize.Small, 0, scenario: BattlefieldFixture.AiHeatCooling),
                () => ShowMap(MapSize.Small, 0, scenario: BattlefieldFixture.AiHeatFinishing),
                () => ShowMap(MapSize.Standard, 0, scenario: BattlefieldFixture.AiCombinedArms),
                () => ShowMap(MapSize.Standard, 0, scenario: BattlefieldFixture.AiAirlift),
                () => $"Enemy combat · {(enableEnemyCombat ? "AI" : "Manual")}",
                () =>
                {
                    enableEnemyCombat = !enableEnemyCombat;
                    PlayerPrefs.SetInt(EnemyCombatAiPref, enableEnemyCombat ? 1 : 0);
                    PlayerPrefs.Save();
                    EnsureActingSelection();
                });
        }

        internal bool RunEnemyCombat()
        {
            if (!UsesCombatAi || animation.Busy || hud.HasOpenDrawer) return false;
            var turn = units.Turn;
            if (turn.Mission != null && turn.PendingCommandChoice == AiSide)
            {
                RespondToReaction(0, 0);
                return true;
            }
            if (turn.PendingCombatReaction?.Unit.Team == AiSide)
            {
                // The reaction belongs to the AI, but strategy for spending it is deferred.
                RespondToReaction(0, 0);
                return true;
            }
            if (!EnemyCombatPending) return false;
            var coordinator = Coordinator(turn);
            if (coordinator != null && coordinator.TryScan(out var scanner, out var scan))
            {
                if (logMovementAi) hud.RecordBattleEvent($"AI mission · {scanner.Definition.DisplayName}", null, scan);
                return true;
            }
            if (supportBattle != turn || supportRound != turn.Number)
            {
                supportBattle = turn;
                supportRound = turn.Number;
                evaluatedTag.Clear();
                evaluatedSupport.Clear();
            }
            // Paint before shooters declare. This also gives an already-moved physical attacker its separate TAG shot.
            foreach (var piece in units.Visuals)
            {
                var actor = piece.State;
                if (actor.Team != AiSide || !turn.CanTag(actor) || !evaluatedTag.Add(actor)) continue;
                var paint = combinedArmsAi.ChooseSupport(turn, actor, PersonalityFor(actor), logMovementAi,
                    out var notes, designationOnly: true);
                if (!paint.Commit(turn)) continue;
                if (notes != null) hud.RecordBattleEvent($"AI support · {actor.Definition.DisplayName}", null, notes);
                return true;
            }
            var guidance = combinedArmsAi.ChooseHoming(turn, AiSide);
            if (guidance.Commit(turn))
            {
                if (logMovementAi) hud.RecordBattleEvent("AI homing", null, guidance.ToString());
                return true;
            }
            var attacker = coordinator != null ? coordinator.NextAttacker() : CombatUtilityAi.NextAttacker(turn, AiSide);
            foreach (var piece in units.Visuals)
            {
                var actor = piece.State;
                if (actor.Team != AiSide || !turn.CanUseSupplemental(actor) ||
                    actor.Definition.Artillery.Count == 0 && !turn.CanNarc(actor) || !evaluatedSupport.Add(actor)) continue;
                var support = combinedArmsAi.ChooseSupport(turn, actor, PersonalityFor(actor), logMovementAi, out var notes,
                    protectedSite: coordinator == null ? null : coordinator.ProtectsSite);
                if (!support.Commit(turn)) continue;
                if (support.Shot.Homing && support.Shot.FlightTurns == 0) evaluatedTag.Clear();
                if (notes != null) hud.RecordBattleEvent($"AI support · {actor.Definition.DisplayName}", null, notes);
                return true;
            }
            if (attacker == null)
            {
                if (!turn.FinishCombatSide(AiSide)) return false;
                hud.ShowTurn(turn);
                EnsureActingSelection();
                return true;
            }
            var order = combatAi.Choose(turn, attacker, PersonalityFor(attacker), logMovementAi, out var decision,
                objectivePriority: coordinator == null ? null : target => coordinator.AttackPriority(attacker, target));
            if (coordinator != null && coordinator.TryStructureAttack(attacker, order.Utility))
            {
                if (logMovementAi) hud.RecordBattleEvent($"AI combat · {attacker.Definition.DisplayName}", null,
                    coordinator.Reason(attacker) + " · structure attack.");
                return true;
            }
            if (decision != null && coordinator != null) decision = coordinator.Reason(attacker) + ". " + decision;
            if (!order.Commit(turn, attacker))
            {
                if (!turn.SkipAttack(attacker)) return false;
                decision += " The declaration was rejected during confirmation. The unit passed.";
            }
            if (decision != null) hud.RecordBattleEvent($"AI combat · {attacker.Definition.DisplayName}", null, decision);
            return true;
        }

        private bool RunEnemyEnd()
        {
            var turn = units.Turn;
            if (!UsesCombatAi || turn is not { Phase: TurnPhase.End, End: EndStep.Finish, Conclusion: BattleConclusion.Ongoing })
                return false;
            foreach (var piece in units.Visuals)
            {
                var unit = piece.State;
                if (unit.Team != AiSide || !combinedArmsAi.TryElectronicMode(turn, unit, logMovementAi, out var notes)) continue;
                if (notes != null) hud.RecordBattleEvent($"AI electronics · {unit.Definition.DisplayName}", null, notes);
            }
            if (!turn.AdvanceWithoutInput(AiSide)) return false;
            hud.ShowTurn(turn);
            EnsureActingSelection();
            return true;
        }
    }
}
