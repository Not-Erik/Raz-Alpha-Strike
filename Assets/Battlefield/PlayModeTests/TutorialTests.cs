using System;
using System.Collections;
using System.IO;
using System.Linq;
using System.Reflection;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using UnityEngine.UI;
using Object = UnityEngine.Object;

namespace AlphaStrike.Battlefield
{
    public sealed class TutorialTests
    {
        private string directory;

        [SetUp] public void SetUp() => directory = Path.Combine(Path.GetTempPath(), "AlphaStrikeTutorialTests-" + Guid.NewGuid().ToString("N"));
        [TearDown] public void TearDown()
        {
            if (Directory.Exists(directory)) Directory.Delete(directory, true);
        }

        [Test]
        public void CatalogDeclaresEveryCategoryAndMissionAndCompletesWithFullEvidence()
        {
            var lessons = TutorialCatalog.Load();
            Assert.That(lessons.Select(lesson => lesson.category).Distinct(), Is.EquivalentTo(TutorialCatalog.Categories));
            Assert.That(lessons.Where(lesson => lesson.category == "Missions").Select(lesson => lesson.id),
                Is.EquivalentTo(MissionTemplates.All.Select(kind => "mission-" + kind)));
            var store = new TutorialStore(directory);
            var progress = store.Load();
            foreach (var lesson in lessons)
            {
                progress.Begin(lesson);
                for (int i = 0; i < lesson.steps.Length; i++)
                    Assert.That(progress.Advance(lesson, true), Is.EqualTo(i == lesson.steps.Length - 1), lesson.id);
            }
            store.Save(progress);
            Assert.That(store.Load().completed, Is.EquivalentTo(lessons.Select(lesson => lesson.id)));
        }

        [Test]
        public void SavingResumesStepAndEvidenceWithoutAwardingSkippedWork()
        {
            var lesson = TutorialCatalog.Load().Single(item => item.id == "navigation");
            var store = new TutorialStore(directory);
            var progress = store.Load();
            progress.Begin(lesson);
            progress.Advance(lesson, true);
            store.Save(progress);
            progress = store.Load();
            progress.Begin(lesson);
            Assert.That(progress.step, Is.EqualTo(1));
            Assert.That(progress.Advance(lesson, false), Is.True);
            store.Save(progress);
            Assert.That(store.Load().completed, Does.Not.Contain(lesson.id));
        }

        [UnityTest]
        public IEnumerator TutorialActionsDriveProgressAndRestoreBattleOptions()
        {
            yield return SceneManager.LoadSceneAsync("Battlefield");
            var view = Start();
            var hud = view.Hud;
            var stored = new TutorialStore(directory);
            SetField(view, "nextAttackMethod", AttackMethod.DualFactor);
            view.Animation.Speed = PlaybackSpeed.Double;
            Click("Tutorials");
            Click("Tutorial category Basic Combat");
            Click("Tutorial ground");
            Assert.That(Button("Tutorial Next").interactable, Is.False);
            Assert.That(Call<string>(view, "CheckpointIssue"), Does.Contain("separately"));
            Click("Menu");
            Assert.That(GameObject.Find("Settings"), Is.Null);
            Assert.That(GameObject.Find("Battle saves"), Is.Null);
            Click("Close drawer");
            var initial = Unit(Team.Allied).State.Position;
            var turn = Field<BattlefieldUnits>(view, "units").Turn;
            var initiative = (turn.AlliedRoll, turn.EnemyRoll);
            Move(view, BattleAction.Ground, 4, 7);
            yield return null;
            Assert.That(Button("Tutorial Next").interactable, Is.True);
            Click("Tutorial Retry");
            Assert.That(Unit(Team.Allied).State.Position, Is.EqualTo(initial));
            turn = Field<BattlefieldUnits>(view, "units").Turn;
            Assert.That((turn.AlliedRoll, turn.EnemyRoll), Is.EqualTo(initiative));
            Assert.That(Button("Tutorial Next").interactable, Is.False);
            Move(view, BattleAction.Ground, 4, 7);
            yield return null;
            Click("Tutorial Next");
            Assert.That(stored.Load().completed, Does.Contain("ground"));
            Assert.That(Field<AttackMethod>(view, "nextAttackMethod"), Is.EqualTo(AttackMethod.DualFactor));
            Assert.That(view.Animation.Speed, Is.EqualTo(PlaybackSpeed.Double));

            Assert.That(hud.StartTutorial("bsp"), Is.True);
            Click("BSP Buy Light Strike");
            yield return null;
            Click("Tutorial Next");
            Click("Tutorial Exit");
            Assert.That(stored.Load().step, Is.EqualTo(1));
            Click("Close drawer");
            Click("Resume tutorial");
            Assert.That(hud.ActiveTutorialStep.Goal, Is.EqualTo(TutorialGoal.BspReady));
            Click("BSP Ready");
            yield return null;
            Click("Tutorial Next");
            Click("Tutorial Previous");
            Assert.That(hud.ActiveTutorialStep.Goal, Is.EqualTo(TutorialGoal.BspReady));
            Click("Tutorial Skip");
            Click("Tutorial Next");
            Assert.That(stored.Load().completed, Does.Contain("bsp"));
        }

        [UnityTest]
        public IEnumerator EveryLessonCanFinishThroughItsRealEntryPoint()
        {
            yield return SceneManager.LoadSceneAsync("Battlefield");
            var view = Start();
            foreach (var lesson in TutorialCatalog.Load())
            {
                Assert.That(view.Hud.StartTutorial(lesson.id), Is.True, lesson.id);
                foreach (var step in lesson.steps)
                {
                    yield return null;
                    switch (step.Goal)
                    {
                        case TutorialGoal.Camera:
                            Call(view, "MoveCamera", new Vector2(0, 18), 0f, 0f, 0f);
                            break;
                        case TutorialGoal.Select:
                            Press(view, Unit(Team.Allied));
                            break;
                        case TutorialGoal.Inspect:
                            var runtime = new SceneInputScope();
                            var input = runtime.Input;
                            try
                            {
                                var mouse = InputSystem.AddDevice<Mouse>();
                                var world = GameObject.Find("Hex 4,7").transform.position;
                                input.Set(mouse.position, Camera.main.WorldToScreenPoint(world));
                                yield return null;
                                yield return null;
                                Assert.That(Field<Hex?>(view, "previousHover"), Is.EqualTo(Hex.FromOffset(4, 7)));
                            }
                            finally { runtime.Dispose(); }
                            break;
                        case TutorialGoal.UnitDetails: Click("Unit identity"); break;
                        case TutorialGoal.Ground: Move(view, BattleAction.Ground, 4, 7); break;
                        case TutorialGoal.Jump: Move(view, BattleAction.Jump, 4, 7); break;
                        case TutorialGoal.Sprint: Move(view, BattleAction.Sprint, 3, 7); break;
                        case TutorialGoal.Target: Press(view, Unit(Team.Enemy)); break;
                        case TutorialGoal.Weapon:
                            Press(view, Unit(Team.Enemy));
                            Assert.That(view.CombatShortcut(false), Is.True, lesson.id);
                            break;
                        case TutorialGoal.Melee:
                            Assert.That(view.ExecuteAction(BattleAction.Physical), Is.True, lesson.id);
                            Press(view, Unit(Team.Enemy));
                            Assert.That(view.CombatShortcut(false), Is.True, lesson.id);
                            break;
                        case TutorialGoal.Round:
                            for (int i = 0; i < 10 && !Button("Tutorial Next").interactable; i++)
                            { Click("Phase action"); view.Hud.TickTutorial(); }
                            break;
                        case TutorialGoal.Log: Click("Toggle combat log"); break;
                        case TutorialGoal.Objectives: Click("Objective summary"); break;
                        case TutorialGoal.BspPurchase: Click("BSP Buy Light Strike"); break;
                        case TutorialGoal.BspReady: Click("BSP Ready"); break;
                        case TutorialGoal.Overheat:
                            Press(view, Unit(Team.Enemy));
                            Click("Increase overheat");
                            break;
                        case TutorialGoal.Charge:
                        case TutorialGoal.Dfa:
                            Assert.That(view.ExecuteAction(step.Goal == TutorialGoal.Charge ? BattleAction.Charge : BattleAction.Dfa),
                                Is.True, step.Goal.ToString());
                            var destinations = new System.Collections.Generic.List<Hex>();
                            view.Movement.Plan.CollectAttackDestinations(destinations);
                            Assert.That(destinations, Is.Not.Empty, step.Goal.ToString());
                            Assert.That(view.Movement.PressContact(destinations[0]), Is.True);
                            Assert.That(view.Movement.ConfirmContact(Unit(Team.Enemy).State), Is.True);
                            break;
                        case TutorialGoal.ArmyScale:
                            Click("Battle scale");
                            Object.FindObjectsByType<Button>().Single(button =>
                                button.GetComponentInChildren<HudText>()?.text.StartsWith("Scale 1 ·", StringComparison.Ordinal) == true)
                                .onClick.Invoke();
                            break;
                        case TutorialGoal.ArmyAdd:
                            Click("Unit list row 1");
                            Canvas.ForceUpdateCanvases();
                            var variant = GameObject.Find("Unit list row 2").GetComponent<ArmyDragHandle>();
                            var drag = new PointerEventData(EventSystem.current)
                            {
                                button = PointerEventData.InputButton.Left,
                                eligibleForClick = true,
                                pointerDrag = variant.gameObject,
                                position = Center((RectTransform)variant.transform)
                            };
                            variant.OnBeginDrag(drag);
                            drag.position = Center((RectTransform)GameObject.Find("BLUFOR column").transform);
                            drag.pointerDrag.GetComponent<ArmyDragSurface>().OnEndDrag(drag);
                            break;
                        case TutorialGoal.ArmyPilot:
                            Click("Edit card pilot");
                            GameObject.Find("Pilot name input").GetComponent<TMPro.TMP_InputField>().text = "Practice name";
                            Click("Apply pilot");
                            break;
                    }
                    view.Hud.TickTutorial();
                    Assert.That(Button("Tutorial Next").interactable, Is.True, $"{lesson.id}: {step.Goal}");
                    Click("Tutorial Next");
                }
                Assert.That(view.Hud.HasTutorial, Is.False, lesson.id);
            }
            Assert.That(new TutorialStore(directory).Load().completed, Has.Count.EqualTo(TutorialCatalog.Load().Length));
        }

        [UnityTest]
        public IEnumerator TutorialOverlayAndHighlightsFitAtScaleLimits()
        {
            const string preference = "AlphaStrike.HudScale";
            bool had = PlayerData.HasKey(preference);
            float original = PlayerData.GetFloat(preference);
            try
            {
                foreach (float scale in new[] { 1f, 1.625f })
                {
                    PlayerData.SetFloat(preference, scale);
                    yield return SceneManager.LoadSceneAsync("Battlefield");
                    var view = Start();
                    Assert.That(view.Hud.StartTutorial("ground"), Is.True);
                    yield return null;
                    Canvas.ForceUpdateCanvases();
                    var panel = (RectTransform)GameObject.Find("Tutorial instructions").transform;
                    var highlight = GameObject.Find("Tutorial board highlight");
                    Assert.That(highlight.GetComponent<Collider>(), Is.Null);
                    Assert.That(highlight.GetComponent<LineRenderer>().enabled, Is.True);
                    var viewport = (RectTransform)panel.parent;
                    var corners = new Vector3[4];
                    panel.GetWorldCorners(corners);
                    Assert.That(corners.All(corner => viewport.rect.Contains(viewport.InverseTransformPoint(corner))), Is.True);
                    Click("Tutorial Exit");
                }
            }
            finally
            {
                if (had) PlayerData.SetFloat(preference, original);
                else PlayerData.DeleteKey(preference);
            }
        }

        [UnityTest]
        public IEnumerator ContextHelpReturnsToItsOriginalScreenWithoutRecordingCredit()
        {
            yield return SceneManager.LoadSceneAsync("Battlefield");
            var view = Start();
            Click("Army Builder");
            view.Hud.ShowContextTutorial("army-browser");
            Assert.That(view.Hud.TutorialReferenceScreen, Is.True);
            Assert.That(Field<bool>(view.Hud, "tutorialContext"), Is.True);
            Click("Tutorial Next");
            Click("Tutorial Exit");
            Assert.That(view.Hud.HasOpenArmyBuilder, Is.True);
            view.Hud.ShowContextTutorial("army-browser");
            Assert.That(view.Hud.HasTutorial, Is.True);
            view.Hud.ShowContextTutorial("army-browser");
            Assert.That(view.Hud.HasTutorial, Is.False);
            Assert.That(new TutorialStore(directory).Load().completed, Is.Empty);
        }

#if UNITY_EDITOR
        [UnityTest, Explicit("Graphics-enabled tutorial evidence at 1920 × 1080.")]
        public IEnumerator CaptureTutorialsAt1080p()
        {
            yield return SceneManager.LoadSceneAsync("Battlefield");
            var view = Start();
            var camera = Camera.main;
            using var capture = new MechRegionTests.Capture(camera, 1920, 1080);
            if (!capture.Available) Assert.Ignore("Capture requires a graphics device.");
            var canvas = GameObject.Find("Battlefield HUD").GetComponent<Canvas>();
            var scaler = canvas.GetComponent<CanvasScaler>();
            var mode = canvas.renderMode;
            var originalScale = scaler.scaleFactor;
            int mask = camera.cullingMask;
            canvas.renderMode = RenderMode.ScreenSpaceCamera;
            canvas.worldCamera = camera;
            canvas.planeDistance = camera.nearClipPlane + .1f;
            camera.cullingMask |= 1 << canvas.gameObject.layer;
            string reports = Path.GetFullPath(Path.Combine(Application.dataPath, "..", "..", "Reports"));
            try
            {
                Click("Tutorials");
                Save("Library");
                Assert.That(view.Hud.StartTutorial("ground"), Is.True);
                yield return null;
                Save("Movement");
                Click("Tutorial Exit");
                Assert.That(view.Hud.StartTutorial("bsp"), Is.True);
                yield return null;
                Save("Support");
                Click("Tutorial Exit");
                Assert.That(view.Hud.StartTutorial("campaign-travel"), Is.True);
                yield return null;
                Save("CampaignReference");
                Click("Tutorial Exit");
                Assert.That(view.Hud.StartTutorial("army-browser"), Is.True);
                Click("Tutorial Next");
                yield return null;
                Save("ArmyPractice");
                Click("Tutorial Exit");
            }
            finally
            {
                canvas.renderMode = mode;
                canvas.scaleFactor = scaler.scaleFactor = originalScale;
                camera.cullingMask = mask;
            }

            void Save(string name)
            {
                canvas.scaleFactor = scaler.scaleFactor = Mathf.Min(1920 / Field<float>(view.Hud, "width"), 1080 / Field<float>(view.Hud, "height"));
                capture.Save(Path.Combine(reports, $"AlphaStrike_Tutorial_{name}.png"), () =>
                {
                    view.Hud.TickTutorial();
                    if (name != "Movement") return;
                    var marker = GameObject.Find("Tutorial board highlight").GetComponent<LineRenderer>();
                    Assert.That(marker.enabled, Is.True);
                    Vector2 highlight = camera.WorldToScreenPoint(marker.transform.position);
                    Vector2 hex = camera.WorldToScreenPoint(GameObject.Find("Hex 4,7").transform.position);
                    Assert.That(Vector2.Distance(highlight, hex), Is.LessThan(6), $"Tutorial outline {highlight} should frame the indicated hex {hex}.");
                });
            }
        }
#endif

        private BattlefieldView Start()
        {
            var view = Object.FindAnyObjectByType<BattlefieldView>();
            view.ConfigureTutorials(directory);
            MainMenuTestNavigation.Open();
            return view;
        }

        private static void Move(BattlefieldView view, BattleAction mode, int col, int row)
        {
            if (mode != BattleAction.Ground) Assert.That(view.ExecuteAction(mode), Is.True, mode.ToString());
            var destination = Hex.FromOffset(col, row);
            Assert.That(view.Movement.Plan.IsReachable(destination), Is.True, mode.ToString());
            view.Movement.Press(destination, Vector2.zero, 1, false);
            Assert.That(view.CombatShortcut(false), Is.True, mode.ToString());
        }

        private static UnitPiece Unit(Team team) => Object.FindObjectsByType<UnitPiece>().First(unit => !unit.IsMovementGhost && unit.State.Team == team);
        private static Vector2 Center(RectTransform rect) => RectTransformUtility.WorldToScreenPoint(null, rect.TransformPoint(rect.rect.center));
        private static void Press(BattlefieldView view, UnitPiece piece)
            => view.PressBoard(Camera.main.WorldToScreenPoint(piece.FocusPoint + Vector3.up * .55f), 1, 1);

        private static Button Button(string name)
        {
            var button = GameObject.Find(name)?.GetComponent<Button>();
            Assert.That(button, Is.Not.Null, name);
            return button;
        }
        private static void Click(string name)
        {
            var button = Button(name);
            Assert.That(button.interactable, Is.True, name);
            button.onClick.Invoke();
        }
        private const BindingFlags Flags = BindingFlags.Instance | BindingFlags.NonPublic;
        private static void SetField(object obj, string name, object value) => obj.GetType().GetField(name, Flags).SetValue(obj, value);
        private static T Field<T>(object obj, string name) => (T)obj.GetType().GetField(name, Flags).GetValue(obj);
        private static T Call<T>(object obj, string name, params object[] args) => (T)obj.GetType().GetMethod(name, Flags).Invoke(obj, args);
        private static void Call(object obj, string name, params object[] args) => obj.GetType().GetMethod(name, Flags).Invoke(obj, args);
    }
}
