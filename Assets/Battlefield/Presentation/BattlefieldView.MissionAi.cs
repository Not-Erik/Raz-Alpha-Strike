using UnityEngine;

namespace AlphaStrike.Battlefield
{
    public sealed partial class BattlefieldView
    {
        private MissionCoordinator missionAi;
        private BattleTurn missionAiBattle;
        private Team missionAiTeam;
        private MissionAiWeights missionAiWeights;
        private int fixtureMissionAi;

        private Team AiSide => ActiveScenario?.AlliedAi == true && ActiveScenario.EnemyAi == false ||
            ActiveScenario == null && TacticalAiAllied || fixture == BattlefieldFixture.Mission && fixtureMissionAi == 2 ? Team.Allied : Team.Enemy;
        private bool MissionFixtureAutomated => fixture == BattlefieldFixture.Mission && fixtureMissionAi > 0;

        private void ConfigureMissionAi()
        {
            var asset = Resources.Load<TextAsset>("MissionAi");
            missionAiWeights = asset == null ? null : JsonUtility.FromJson<MissionAiWeights>(asset.text);
            hud.ConfigureMissionAi(
                () => fixture == BattlefieldFixture.Mission,
                () => fixtureMissionAi == 0 ? "Mission AI · Manual" : $"Mission AI · {AiSide}",
                () =>
                {
                    fixtureMissionAi = (fixtureMissionAi + 1) % 3;
                    missionAiBattle = null;
                    missionAi = null;
                    hud.SetMissionViewer(AiSide == Team.Allied ? Team.Enemy : Team.Allied);
                    EnsureActingSelection();
                });
        }

        private MissionCoordinator Coordinator(BattleTurn turn)
        {
            if (turn.Mission == null) return null;
            if (missionAiBattle == turn && missionAiTeam == AiSide) return missionAi;
            missionAiBattle = turn;
            missionAiTeam = AiSide;
            missionAi = new MissionCoordinator(turn, AiSide, missionAiWeights, PersonalityFor, units.MissionGroupFor, difficulty: manualAiDifficulty);
            return missionAi;
        }
    }

    internal sealed partial class PrototypeHud
    {
        private System.Action openScenarioEditor;
        private System.Func<bool> resumeScenarioEditor;
        internal void ConfigureScenarioEditor(System.Action open, System.Func<bool> resume) =>
            (openScenarioEditor, resumeScenarioEditor) = (open, resume);
        private System.Func<bool> showMissionAi;
        private (System.Func<string> Label, System.Action Change) missionAiSetting;
        private Team missionViewer;

        internal void ConfigureMissionAi(System.Func<bool> show, System.Func<string> label, System.Action change)
        {
            showMissionAi = show;
            missionAiSetting = (label, change);
        }

        internal void SetMissionViewer(Team viewer)
        {
            missionViewer = viewer;
            UpdateMissionPanel();
        }
    }
}
