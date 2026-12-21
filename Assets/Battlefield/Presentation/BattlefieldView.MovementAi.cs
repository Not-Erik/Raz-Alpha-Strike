using System;
using UnityEngine;

namespace AlphaStrike.Battlefield
{
    public sealed partial class BattlefieldView
    {
        [Serializable]
        private sealed class MovementAiSettings
        {
            public MovementAiWeights weights = new();
            public PilotPersonality[] pilots = Array.Empty<PilotPersonality>();
        }

        [Serializable]
        private sealed class PilotPersonality
        {
            public string pilotId = "";
            public MovementPersonality personality = MovementPersonality.Balanced;
        }

        private const string EnemyAiPref = "AlphaStrike.EnemyMovementAi";
        private const string AiPersonalityPref = "AlphaStrike.MovementAiPersonality";
        private const string AiLogPref = "AlphaStrike.MovementAiLog";
        private MovementUtilityAi movementAi;
        private HeatRiskWeights heatRiskWeights;
        private CombinedArmsWeights combinedArmsWeights;
        private MovementAiSettings movementAiSettings;
        private bool enableEnemyMovement, logMovementAi;
        private MovementPersonality enemyPersonality;
        private BattleTurn aiPausedBattle;
        private AiDifficulty manualAiDifficulty;
        private int aiPausedTurn;

        internal static BattlefieldFixture MovementAiBoard(BattlefieldFixture scenario) => scenario switch
        {
            BattlefieldFixture.AiUrban => BattlefieldFixture.Urban,
            BattlefieldFixture.AiMixed => BattlefieldFixture.MixedGround,
            BattlefieldFixture.AiBridges => BattlefieldFixture.RiverBridges,
            _ => scenario
        };

        private bool EnemyMovementPending => units?.Turn is { Phase: TurnPhase.Movement, Conclusion: BattleConclusion.Ongoing } turn &&
            turn.ActiveTeam == AiSide &&
            (turn != aiPausedBattle || turn.Number != aiPausedTurn) &&
            (fixture is BattlefieldFixture.AiOpen or BattlefieldFixture.AiUrban or BattlefieldFixture.AiMixed or BattlefieldFixture.AiBridges ||
             fixture is BattlefieldFixture.AiHeatCooling or BattlefieldFixture.AiCombinedArms or BattlefieldFixture.AiAirlift ||
             MissionFixtureAutomated || fixture == BattlefieldFixture.ConstructedArmy &&
                 (ActiveScenario != null ? ActiveScenario.AlliedAi || ActiveScenario.EnemyAi :
                     ActiveTacticalBattle == null ? enableEnemyMovement : TacticalAiActive));

        private void ConfigureMovementAi()
        {
            var asset = Resources.Load<TextAsset>("MovementAi");
            movementAiSettings = (asset != null ? JsonUtility.FromJson<MovementAiSettings>(asset.text) : null) ?? new MovementAiSettings();
            var heatAsset = Resources.Load<TextAsset>("HeatRiskAi");
            heatRiskWeights = (heatAsset == null ? null : JsonUtility.FromJson<HeatRiskWeights>(heatAsset.text)) ?? new HeatRiskWeights();
            var combinedAsset = Resources.Load<TextAsset>("CombinedArmsAi");
            combinedArmsWeights = (combinedAsset == null ? null : JsonUtility.FromJson<CombinedArmsWeights>(combinedAsset.text)) ?? new CombinedArmsWeights();
            combinedArmsAi = new CombinedArmsAi(combinedArmsWeights);
            movementAi = new MovementUtilityAi(movementAiSettings.weights, heatRiskWeights, combinedArmsWeights);
            enableEnemyMovement = PlayerPrefs.GetInt(EnemyAiPref, 1) != 0;
            logMovementAi = PlayerPrefs.GetInt(AiLogPref, 0) != 0;
            enemyPersonality = (MovementPersonality)Mathf.Clamp(PlayerPrefs.GetInt(AiPersonalityPref, 1), 0, 2);
            hud.ConfigureAiMovement(
                () => ShowMap(MapSize.Small, 0, scenario: BattlefieldFixture.AiOpen),
                () => ShowMap(MapSize.Standard, 0, scenario: BattlefieldFixture.AiUrban),
                () => ShowMap(MapSize.Standard, 0, scenario: BattlefieldFixture.AiMixed),
                () => ShowMap(MapSize.Standard, 0, scenario: BattlefieldFixture.AiBridges),
                () => $"Enemy movement · {(enableEnemyMovement ? "AI" : "Manual")}",
                () =>
                {
                    enableEnemyMovement = !enableEnemyMovement;
                    PlayerPrefs.SetInt(EnemyAiPref, enableEnemyMovement ? 1 : 0);
                    PlayerPrefs.Save();
                    EnsureActingSelection();
                },
                () => $"AI personality · {enemyPersonality}",
                () =>
                {
                    enemyPersonality = (MovementPersonality)(((int)enemyPersonality + 1) % 3);
                    PlayerPrefs.SetInt(AiPersonalityPref, (int)enemyPersonality);
                    PlayerPrefs.Save();
                },
                () => $"AI decisions · {(logMovementAi ? "On" : "Off")}",
                () =>
                {
                    logMovementAi = !logMovementAi;
                    PlayerPrefs.SetInt(AiLogPref, logMovementAi ? 1 : 0);
                    PlayerPrefs.Save();
                });
            ConfigureCombatAi();
            ConfigureMissionAi();
        }

        private void SetManualAiDifficulty(AiDifficulty value)
        {
            if (manualAiDifficulty == value) return;
            manualAiDifficulty = value;
            movementAi = new MovementUtilityAi(movementAiSettings.weights, heatRiskWeights, combinedArmsWeights, value);
            combatAi = new CombatUtilityAi(configuredCombatWeights, heatRiskWeights, combinedArmsWeights, value);
            combinedArmsAi = new CombinedArmsAi(combinedArmsWeights, value);
            missionAiBattle = null;
            missionAi = null;
        }

        private MovementPersonality PersonalityFor(UnitState unit)
        {
            if (unit.Pilot != null && movementAiSettings.pilots != null)
                foreach (var entry in movementAiSettings.pilots)
                    if (entry != null && Guid.TryParse(entry.pilotId, out var id) && id == unit.Pilot.Id &&
                        Enum.IsDefined(typeof(MovementPersonality), entry.personality)) return entry.personality;
            return enemyPersonality;
        }

        internal bool RunEnemyMovement()
        {
            if (!EnemyMovementPending || animation.Busy || hud.HasOpenDrawer || units.Turn.PendingCommandChoice.HasValue ||
                units.Turn.PendingCombatReaction != null) return false;
            var turn = units.Turn;
            if (turn.DismountCarrier != null && turn.FollowingDismount == null)
            {
                if (combinedArmsAi.TryDisembark(turn, out var unload))
                {
                    if (logMovementAi) hud.RecordBattleEvent("AI transport", null, unload);
                }
                else turn.FinishUnloading();
                CompleteEnemyMovement();
                return true;
            }

            // The roster's deployment order breaks activation ties. The turn owns all eligibility and quotas.
            var coordinator = Coordinator(turn);
            var unit = coordinator != null ? coordinator.NextMover() : MovementUtilityAi.NextMover(units.Roster, AiSide);

            if (unit != null)
            {
                var guide = coordinator?.Guidance(unit);
                var origin = unit.Position;
                var order = movementAi.Choose(units.Roster, unit, PersonalityFor(unit), logMovementAi, out var decision, guide: guide);
                if (order.Plan != null && !order.Plan.VerticalOnly && turn.RequestMovementEdge(unit, order.Plan.Mode)) return true;
                if (decision != null && guide != null) decision = coordinator.Reason(unit) + ". " + decision;
                if (decision != null) hud.RecordBattleEvent($"AI movement · {unit.Definition.DisplayName}", null, decision);
                if (order.Plan != null && order.Carrier != null)
                {
                    if (turn.Embark(order.Plan, order.Carrier, order.Bay))
                    {
                        coordinator?.RecordMovement(unit, origin, guide);
                        CompleteEnemyMovement();
                        return true;
                    }
                }
                else if (order.Plan != null && movement.CommitPlan(order.Plan, order.Facing, map, order.Contact, order.Approach, order.MissionAction))
                {
                    coordinator?.RecordMovement(unit, origin, guide);
                    return true;
                }
                if (turn.Hold(unit))
                {
                    coordinator?.RecordMovement(unit, origin, guide);
                    CompleteEnemyMovement();
                    return true;
                }
            }

            // Do not consume an activation or loop if the authoritative state cannot accept an order.
            aiPausedBattle = turn;
            aiPausedTurn = turn.Number;
            hud.RecordEvent("AI movement paused for this turn. Use manual movement.");
            CompleteEnemyMovement();
            return true;
        }

        private void CompleteEnemyMovement()
        {
            hud.ShowTurn(units.Turn);
            EnsureActingSelection();
        }
    }
}
