using UnityEngine;

namespace AlphaStrike.Battlefield
{
    public sealed partial class BattlefieldView
    {
        private const string EnemyCombatAiPref = "AlphaStrike.EnemyCombatAi";
        private CombatUtilityAi combatAi;
        private bool enableEnemyCombat;
        private bool UsesCombatAi => fixture is BattlefieldFixture.AiCombatPriority or BattlefieldFixture.AiCombatMixed
            or BattlefieldFixture.AiHeatCooling or BattlefieldFixture.AiHeatFinishing ||
            fixture == BattlefieldFixture.ConstructedArmy && enableEnemyCombat;
        private bool EnemyCombatPending => UsesCombatAi && units?.Turn is
            { Phase: TurnPhase.Combat, ActiveTeam: Team.Enemy, Conclusion: BattleConclusion.Ongoing,
                PendingCombatReaction: null, SupportDefender: null, AwaitsHomingTarget: false };

        private void ConfigureCombatAi()
        {
            var asset = Resources.Load<TextAsset>("CombatAi");
            combatAi = new CombatUtilityAi(asset == null ? null : JsonUtility.FromJson<CombatAiWeights>(asset.text), heatRiskWeights);
            enableEnemyCombat = PlayerPrefs.GetInt(EnemyCombatAiPref, 1) != 0;
            hud.ConfigureAiCombat(
                () => ShowMap(MapSize.Small, 0, scenario: BattlefieldFixture.AiCombatPriority),
                () => ShowMap(MapSize.Small, 0, scenario: BattlefieldFixture.AiCombatMixed),
                () => ShowMap(MapSize.Small, 0, scenario: BattlefieldFixture.AiHeatCooling),
                () => ShowMap(MapSize.Small, 0, scenario: BattlefieldFixture.AiHeatFinishing),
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
            if (turn.PendingCombatReaction?.Unit.Team == Team.Enemy)
            {
                // The reaction belongs to the AI, but strategy for spending it is deferred.
                RespondToReaction(0, 0);
                return true;
            }
            if (!EnemyCombatPending) return false;
            var attacker = CombatUtilityAi.NextAttacker(turn, Team.Enemy);
            if (attacker == null)
            {
                if (!turn.FinishCombatSide(Team.Enemy)) return false;
                hud.ShowTurn(turn);
                EnsureActingSelection();
                return true;
            }
            var order = combatAi.Choose(turn, attacker, PersonalityFor(attacker), logMovementAi, out var decision);
            if (!order.Commit(turn, attacker))
            {
                if (!turn.SkipAttack(attacker)) return false;
                decision += " The declaration was rejected during confirmation. The unit passed.";
            }
            if (decision != null) hud.RecordBattleEvent($"AI combat · {attacker.Definition.DisplayName}", null, decision);
            return true;
        }
    }
}
