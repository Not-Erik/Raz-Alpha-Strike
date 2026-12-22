using System;
using System.Linq;
using UnityEngine;

namespace AlphaStrike.Battlefield
{
    public sealed partial class BattlefieldView
    {
        private (AttackMethod Method, bool Ammo, bool Spa, bool Bsp, bool Environment, bool Fire,
            OptionalBattleRules Optional, bool MovementAi, bool CombatAi, PlaybackSpeed Speed, int BspTier)? tutorialSettings;
        private MissionKind? tutorialMission;
        private ArmyBattleSetup previousTutorialMission;
        private int tutorialRound;
        private decimal tutorialBsp;
        private bool tutorialWeapon, tutorialMelee;
        private Vector3 tutorialCamera;
        private Quaternion tutorialRotation;

        internal void ConfigureTutorials(string directory = null) => hud.ConfigureTutorials(StartTutorialFixture, TutorialAchieved,
            TutorialWorldPoint, () => !animation.Busy, StopTutorialFixture, directory);

        private string TutorialContextReference()
        {
            if (hud.HasOpenCampaignSetup) return "campaign-start";
            if (hud.HasOpenStrategicMap) return "atlas";
            if (hud.HasOpenDatabaseEditor) return "database-tools";
            if (hud.HasOpenArmyBuilder) return "army-browser";
            if (editingPreview && editorHistory != null)
                return mapEditor == scenarioEditorView ? "scenario-tools" : "map-tools";
            return null;
        }

        private bool StartTutorialFixture(string route)
        {
            if (animation.Busy) return false;
            if (!tutorialSettings.HasValue)
            {
                tutorialSettings = (nextAttackMethod, nextAlternateAmmunition, nextPilotAbilities, nextBspEnabled,
                    nextEnvironmentEnabled, nextFireEnabled, nextOptionalRules, enableEnemyMovement, enableEnemyCombat, animation.Speed, bspTier);
                previousTutorialMission = missionFixture;
            }
            nextAttackMethod = route switch
            {
                "mar" => AttackMethod.MultipleAttackRolls,
                "dual" => AttackMethod.DualFactor,
                _ => AttackMethod.Standard
            };
            bspTier = 1;
            nextAlternateAmmunition = nextPilotAbilities = nextBspEnabled = nextEnvironmentEnabled = nextFireEnabled = true;
            nextOptionalRules = OptionalBattleRules.All & ~(OptionalBattleRules.Morale | OptionalBattleRules.ForcedWithdrawal);
            enableEnemyMovement = enableEnemyCombat = false;
            animation.Speed = PlaybackSpeed.Instant;
            tutorialWeapon = tutorialMelee = false;
            tutorialSelected = false;
            tutorialMission = null;
            if (route.StartsWith("mission:", StringComparison.Ordinal) &&
                Enum.TryParse(route.Substring("mission:".Length), out MissionKind kind))
            {
                tutorialMission = kind;
                ShowMissionFixture(kind);
            }
            else
            {
                bool support = route is "bsp" or "bsp-ready";
                var selectedFixture = support ? BattlefieldFixture.BattlefieldSupport : BattlefieldFixture.Tutorial;
                ShowMap(support ? MapSize.Standard : MapSize.Small, 0, scenario: selectedFixture);
                if (route == "bsp-ready") units.Turn.PurchaseSupport(Team.Allied, BattlefieldSupport.LightStrike);
                if (route is "combat" or "heat" or "melee" or "mar" or "dual")
                {
                    for (int i = 0; i < 4 && units.Turn.Phase == TurnPhase.Movement && units.Turn.ActiveTeam is { } moving; i++)
                        units.Turn.PassMovementSide(moving);
                    if (units.Turn.Phase == TurnPhase.Combat && units.Turn.ActiveTeam == Team.Enemy)
                        units.Turn.FinishCombatSide(Team.Enemy);
                    RefreshAfterTurnControl();
                }
                else if (selectedFixture == BattlefieldFixture.Tutorial && units.Turn.ActiveTeam == Team.Enemy)
                {
                    units.Turn.PassMovementSide(Team.Enemy);
                    RefreshAfterTurnControl();
                }
            }
            tutorialRound = units.Turn.Number;
            tutorialBsp = units.Turn.RemainingSupportPoints(Team.Allied);
            tutorialCamera = viewCamera.transform.position;
            tutorialRotation = viewCamera.transform.rotation;
            return true;
        }

        private void StopTutorialFixture()
        {
            if (tutorialSettings is not { } prior) return;
            tutorialSettings = null;
            nextAttackMethod = prior.Method;
            nextAlternateAmmunition = prior.Ammo;
            nextPilotAbilities = prior.Spa;
            nextBspEnabled = prior.Bsp;
            nextEnvironmentEnabled = prior.Environment;
            nextFireEnabled = prior.Fire;
            nextOptionalRules = prior.Optional;
            enableEnemyMovement = prior.MovementAi;
            enableEnemyCombat = prior.CombatAi;
            animation.Speed = prior.Speed;
            bspTier = prior.BspTier;
            tutorialMission = null;
            missionFixture = previousTutorialMission;
            previousTutorialMission = null;
            ShowMap(MapSize.Small, 0);
        }

        private void RecordTutorialAttack(bool melee)
        {
            if (!tutorialSettings.HasValue) return;
            if (melee) tutorialMelee = true;
            else tutorialWeapon = true;
        }

        private bool TutorialAchieved(TutorialStep step)
        {
            var pupil = units.Visuals.FirstOrDefault(piece => piece.State.Team == Team.Allied)?.State;
            return step.Goal switch
            {
                TutorialGoal.Camera => (viewCamera.transform.position - tutorialCamera).sqrMagnitude > .06f ||
                    Quaternion.Angle(viewCamera.transform.rotation, tutorialRotation) > 1,
                TutorialGoal.Select => pupil != null && units.Selected?.State == pupil && tutorialSelected,
                TutorialGoal.Inspect => previousHover.HasValue,
                TutorialGoal.UnitDetails => hud.TutorialWindowOpen("unit"),
                TutorialGoal.Ground => pupil?.Movement == MovementMode.Ground && Moved(),
                TutorialGoal.Jump => pupil?.Movement == MovementMode.Jump && Moved(),
                TutorialGoal.Sprint => pupil?.Movement == MovementMode.Sprint && Moved(),
                TutorialGoal.Target => shotTarget?.State.Team == Team.Enemy && shotLegal,
                TutorialGoal.Weapon => tutorialWeapon,
                TutorialGoal.Melee => tutorialMelee,
                TutorialGoal.Round => units.Turn.Number > tutorialRound,
                TutorialGoal.Log => hud.TutorialWindowOpen("log"),
                TutorialGoal.Objectives => tutorialMission.HasValue && hud.TutorialWindowOpen("objectives"),
                TutorialGoal.BspPurchase => units.Turn.RemainingSupportPoints(Team.Allied) < tutorialBsp,
                TutorialGoal.BspReady => units.Turn.SupportSetupTeam != Team.Allied,
                TutorialGoal.Charge => pupil?.MovementAttackIntent == PhysicalAttackIntent.Charge,
                TutorialGoal.Dfa => pupil?.MovementAttackIntent == PhysicalAttackIntent.Dfa,
                TutorialGoal.Overheat => overheat > 0 && shotLegal,
                _ => false
            };

            bool Moved() => !pupil.Position.Equals(Hex.FromOffset(5, 7));
        }

        private bool tutorialSelected;
        private void RecordTutorialSelection(UnitPiece piece)
        {
            if (tutorialSettings.HasValue && piece?.State.Team == Team.Allied) tutorialSelected = true;
        }

        private Vector2? TutorialWorldPoint(string key)
        {
            Vector3 world;
            if (key is "ally" or "enemy")
            {
                var side = key == "ally" ? Team.Allied : Team.Enemy;
                var piece = units.Visuals.FirstOrDefault(unit => unit != null && unit.State.Team == side && !unit.State.IsDestroyed);
                if (piece == null) return null;
                world = piece.FocusPoint + Vector3.up * .6f;
            }
            else
            {
                var parts = key.Split(':');
                if (parts.Length != 3 || parts[0] != "hex" ||
                    !int.TryParse(parts[1], out int col) || !int.TryParse(parts[2], out int row)) return null;
                var hex = Hex.FromOffset(col, row);
                if (!map.Contains(hex)) return null;
                world = transform.TransformPoint(MovementOverlay.Position(map, hex, ElevationStep));
            }
            Vector3 screen = viewCamera.WorldToScreenPoint(world);
            return screen.z > 0 ? (Vector2?)screen : null;
        }
    }
}
