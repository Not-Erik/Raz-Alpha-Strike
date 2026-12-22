using System;
using System.IO;
using System.Linq;
using UnityEngine;
using UnityEngine.UI;

namespace AlphaStrike.Battlefield
{
    internal sealed partial class PrototypeHud
    {
        private TutorialLesson[] tutorials;
        private TutorialLesson tutorial;
        private TutorialProgress tutorialProgress;
        private TutorialStore tutorialStore;
        private string tutorialGroup, tutorialMessage;
        private RectTransform tutorialLayer, tutorialPanel, tutorialShade;
        private RectTransform[] tutorialBorder, tutorialDiagram;
        private HudIconGraphic[] tutorialDiagramIcons;
        private HudText tutorialTitle, tutorialInstruction, tutorialHintText;
        private Button tutorialPrevious, tutorialNext, tutorialRetry, tutorialSkip, tutorialExit, tutorialHint;
        private Button[] tutorialButtons;
        private TutorialStep tutorialStep;
        private Func<string, bool> loadTutorialFixture;
        private Func<TutorialStep, bool> achievedTutorialGoal;
        private Func<string, Vector2?> tutorialWorldPoint;
        private Func<bool> canChangeTutorial;
        private Action stopTutorial;
        private bool tutorialEvidence, tutorialHintOpen, tutorialContext, tutorialHasBoard, tutorialStorageReadOnly;
        private float tutorialStarted;
        private float tutorialNextFocusLookup;
        private RectTransform tutorialUiTarget;

        internal bool HasTutorial => tutorial != null;
        internal bool IsPracticeLesson => HasTutorial && !tutorialContext;
        internal bool TutorialReferenceScreen => HasTutorial && !tutorialHasBoard;
        internal TutorialStep ActiveTutorialStep => tutorialStep;
        internal bool TutorialWindowOpen(string window) => window switch
        {
            "unit" => open == Drawer.Information,
            "log" => logExpanded || open == Drawer.Log,
            "objectives" => open == Drawer.Objectives,
            _ => false
        };
        internal void ConfigureTutorials(Func<string, bool> load, Func<TutorialStep, bool> achieved,
            Func<string, Vector2?> worldPoint, Func<bool> canChange, Action stop, string directory = null)
        {
            (loadTutorialFixture, achievedTutorialGoal, tutorialWorldPoint, canChangeTutorial, stopTutorial) =
                (load, achieved, worldPoint, canChange, stop);
            tutorialStore = new TutorialStore(directory ?? Path.Combine(Application.persistentDataPath, "Tutorials"));
        }

        private void OpenTutorials()
        {
            tutorialGroup = null;
            SetDrawer(Drawer.Tutorials);
        }

        private bool LoadTutorialCatalog()
        {
            try
            {
                tutorials ??= TutorialCatalog.Load();
                if (tutorialProgress != null) return true;
                try { tutorialProgress = tutorialStore.Load(); }
                catch (Exception error) when (ArmyLibrary.FileError(error) || error is ArgumentException)
                {
                    tutorialProgress = new TutorialProgress();
                    tutorialMessage = "Saved progress could not be read. This session will leave the existing file intact.";
                    tutorialStorageReadOnly = true;
                }
                return true;
            }
            catch (Exception error) when (ArmyLibrary.FileError(error) || error is ArgumentException)
            {
                tutorialMessage = error.Message;
                return false;
            }
        }

        private void DrawTutorials()
        {
            bool available = LoadTutorialCatalog();
            drawerTitle.text = tutorialGroup ?? "Tutorials";
            if (tutorialMessage != null) Paragraph(tutorialMessage);
            if (!available) return;
            if (tutorialGroup == null)
            {
                var resume = tutorials.FirstOrDefault(lesson => lesson.id == tutorialProgress.lesson);
                if (resume != null) SettingsRow("Resume tutorial", "Resume · " + resume.title, () => StartTutorial(resume));
                var start = tutorials.First(lesson => lesson.category == TutorialCatalog.Categories[0]);
                SettingsRow("Beginner path", "Recommended beginner path", () =>
                {
                    tutorialGroup = start.category;
                    SetDrawer(Drawer.TutorialCategory);
                });
                foreach (string group in TutorialCatalog.Categories)
                {
                    int total = tutorials.Count(lesson => lesson.category == group);
                    int done = tutorials.Count(lesson => lesson.category == group && tutorialProgress.completed.Contains(lesson.id));
                    SettingsRow("Tutorial category " + group, $"{group}  {done}/{total}", () =>
                    {
                        tutorialGroup = group;
                        SetDrawer(Drawer.TutorialCategory);
                    });
                }
                return;
            }
            if (tutorialGroup == TutorialCatalog.Categories[0])
                Paragraph("Start here, then work through Basic Combat in order. All lessons are available independently.");
            foreach (var lesson in tutorials.Where(item => item.category == tutorialGroup))
            {
                string title = tutorialProgress.completed.Contains(lesson.id) ? "✓  " + lesson.title : lesson.title;
                SettingsRow("Tutorial " + lesson.id, title, () => StartTutorial(lesson));
            }
        }

        internal bool StartTutorial(string id)
        {
            if (!LoadTutorialCatalog() || tutorials.FirstOrDefault(lesson => lesson.id == id) is not { } next) return false;
            return StartTutorial(next);
        }

        private bool StartTutorial(TutorialLesson lesson)
        {
            if (canChangeTutorial?.Invoke() != true) return false;
            tutorial = lesson;
            tutorialContext = false;
            tutorialProgress.Begin(lesson);
            tutorialGroup = lesson.category;
            tutorialHasBoard = false;
            SetDrawer(Drawer.None);
            EnterTutorialStep(rebuild: true);
            return true;
        }

        private void ShowContextTutorial()
        {
            ShowContextTutorial(null);
        }

        internal void ShowContextTutorial(string reference)
        {
            if (tutorialContext) { ExitTutorial(); return; }
            if (HasTutorial || canChangeTutorial?.Invoke() != true) return;
            tutorialContext = true;
            tutorialHasBoard = false;
            var lesson = reference != null && LoadTutorialCatalog() ? tutorials.FirstOrDefault(item => item.id == reference) : null;
            tutorial = lesson == null ? new TutorialLesson
            {
                title = "Battlefield help",
                steps = new[]
                {
                    new TutorialStep
                    {
                        instruction = "Select a unit to see its legal actions. Tab cycles the current selection context. Use Space to commit a preview, or right-click or Esc to go back.",
                        diagram = "Select|Preview|Confirm"
                    }
                }
            } : new TutorialLesson { title = lesson.title, steps = lesson.steps.Where(step => step.Goal == TutorialGoal.Read).ToArray() };
            if (reference == null) SetDrawer(Drawer.None);
            tutorialContextStep = 0;
            EnterTutorialStep(rebuild: false);
        }

        private void EnterTutorialStep(bool rebuild)
        {
            if (tutorialArmy != null) { CloseTutorialArmy(); tutorialHasBoard = false; }
            tutorialStep = tutorial.steps[tutorialContext ? tutorialContextStep : tutorialProgress.step];
            tutorialEvidence = tutorialStep.Goal == TutorialGoal.Read;
            tutorialHintOpen = false;
            tutorialStarted = Time.unscaledTime;
            tutorialUiTarget = null;
            tutorialNextFocusLookup = 0;
            if (rebuild && tutorialStep.fixture != null)
            {
                SetDrawer(Drawer.None);
                tutorialHasBoard = tutorialStep.fixture switch
                {
                    "army" => OpenTutorialArmy(false),
                    "army-pilot" => OpenTutorialArmy(true),
                    _ => loadTutorialFixture(tutorialStep.fixture)
                };
                if (!tutorialHasBoard) tutorialHintOpen = true;
            }
            if (tutorialLayer == null) CreateTutorialOverlay();
            tutorialLayer.SetAsLastSibling();
            tutorialLayer.gameObject.SetActive(true);
            tutorialShade.gameObject.SetActive(TutorialReferenceScreen);
            UpdateTutorialText();
            LayoutTutorial();
            SaveTutorial();
        }

        private void SaveTutorial()
        {
            if (tutorialContext || tutorialStorageReadOnly) return;
            try { tutorialStore.Save(tutorialProgress); }
            catch (Exception error) when (ArmyLibrary.FileError(error))
            { tutorialMessage = "Progress could not be saved. " + error.Message; }
        }

        internal void TickTutorial()
        {
            if (!HasTutorial) return;
            if (!tutorialEvidence && tutorialHasBoard &&
                (tutorialArmy != null ? tutorialArmy.TutorialCompleted(tutorialStep.Goal) : achievedTutorialGoal(tutorialStep)))
            {
                tutorialEvidence = true;
                UpdateTutorialText();
            }
            tutorialRetry.interactable = canChangeTutorial?.Invoke() == true && tutorialStep.fixture != null;
            LayoutTutorial();
        }

        private void AdvanceTutorial(bool skip)
        {
            if (!HasTutorial || canChangeTutorial?.Invoke() != true || (!skip && !tutorialEvidence)) return;
            if (tutorialContext)
            {
                if (++tutorialContextStep < tutorial.steps.Length) EnterTutorialStep(rebuild: false);
                else ExitTutorial();
                return;
            }
            if (tutorialProgress.Advance(tutorial, tutorialEvidence && !skip)) ExitTutorial();
            else EnterTutorialStep(rebuild: true);
        }

        private void PreviousTutorial()
        {
            if (!HasTutorial || canChangeTutorial?.Invoke() != true) return;
            if (tutorialContext)
            {
                if (tutorialContextStep == 0) return;
                tutorialContextStep--;
            }
            else
            {
                if (tutorialProgress.step == 0) return;
                tutorialProgress.step--;
            }
            EnterTutorialStep(rebuild: true);
        }

        private void RetryTutorial()
        {
            if (HasTutorial && canChangeTutorial?.Invoke() == true) EnterTutorialStep(rebuild: true);
        }

        private void ExitTutorial()
        {
            if (!HasTutorial || canChangeTutorial?.Invoke() != true) return;
            bool context = tutorialContext;
            SaveTutorial();
            CloseTutorialArmy();
            tutorial = null;
            tutorialContext = false;
            tutorialStep = null;
            tutorialLayer.gameObject.SetActive(false);
            if (context) return;
            stopTutorial?.Invoke();
            OpenMainMenu();
            SetDrawer(Drawer.TutorialCategory);
        }

        private void CreateTutorialOverlay()
        {
            tutorialLayer = HudWidgets.Rect(canvasRect, "Tutorial overlay");
            HudWidgets.Fill(tutorialLayer);
            tutorialShade = HudWidgets.Rect(tutorialLayer, "Tutorial reading background");
            HudWidgets.Fill(tutorialShade);
            HudWidgets.Surface(tutorialShade, new Color(.08f, .09f, .10f, .97f));
            tutorialBorder = new RectTransform[4];
            for (int i = 0; i < tutorialBorder.Length; i++)
            {
                tutorialBorder[i] = HudWidgets.Rect(tutorialLayer, "Tutorial highlight " + i);
                HudWidgets.Surface(tutorialBorder[i], HudWidgets.Amber).raycastTarget = false;
            }
            tutorialPanel = Panel("Tutorial instructions");
            tutorialPanel.SetParent(tutorialLayer, false);
            tutorialTitle = HudWidgets.Label(tutorialPanel, "Tutorial title", "", 17, HudWidgets.Amber);
            tutorialInstruction = HudWidgets.Label(tutorialPanel, "Tutorial instruction text", "", 15);
            tutorialHintText = HudWidgets.Label(tutorialPanel, "Tutorial hint text", "", 14, HudWidgets.Secondary);
            tutorialDiagram = new RectTransform[3];
            tutorialDiagramIcons = new HudIconGraphic[3];
            for (int i = 0; i < tutorialDiagram.Length; i++)
            {
                var tile = HudWidgets.Rect(tutorialPanel, "Tutorial diagram " + i);
                HudWidgets.Surface(tile, HudWidgets.Background).raycastTarget = false;
                var caption = HudWidgets.Label(tile, "Diagram caption", "", 13);
                caption.alignment = TMPro.TextAlignmentOptions.Center;
                tutorialDiagramIcons[i] = HudIconGraphic.Create(tile, HudIcon.Hold, 14);
                HudWidgets.Anchor(tutorialDiagramIcons[i].rectTransform, .5f, 1);
                tutorialDiagramIcons[i].rectTransform.anchoredPosition = new Vector2(0, -3);
                tutorialDiagramIcons[i].color = HudWidgets.Amber;
                tutorialDiagram[i] = tile;
            }
            tutorialPrevious = Control("Previous", PreviousTutorial);
            tutorialNext = Control("Next", () => AdvanceTutorial(false));
            tutorialRetry = Control("Retry", RetryTutorial);
            tutorialSkip = Control("Skip", () => AdvanceTutorial(true));
            tutorialExit = Control("Exit", ExitTutorial);
            tutorialHint = Control("Hint", () => { tutorialHintOpen = !tutorialHintOpen; UpdateTutorialText(); });
            tutorialButtons = new[] { tutorialPrevious, tutorialNext, tutorialRetry, tutorialSkip, tutorialHint, tutorialExit };
            return;

            Button Control(string label, Action run) => HudWidgets.Button(tutorialPanel, "Tutorial " + label, label, run);
        }

        private void UpdateTutorialText()
        {
            int index = tutorialContext ? tutorialContextStep : tutorialProgress.step;
            tutorialTitle.text = $"{tutorial.title}  ·  {index + 1}/{tutorial.steps.Length}";
            tutorialInstruction.text = tutorialStep.instruction;
            tutorialHintText.text = tutorialHintOpen
                ? tutorialStep.hint ?? "Use Retry to restore the exercise, or Skip to continue without credit."
                : tutorialEvidence && tutorialStep.Goal != TutorialGoal.Read ? "Action complete." : "";
            tutorialHint.gameObject.SetActive(tutorialStep.hint != null);
            tutorialPrevious.interactable = index > 0;
            tutorialNext.interactable = tutorialEvidence;
            tutorialSkip.interactable = !tutorialContext;
            var parts = tutorialStep.diagram?.Split('|') ?? Array.Empty<string>();
            for (int i = 0; i < tutorialDiagram.Length; i++)
            {
                tutorialDiagram[i].gameObject.SetActive(i < parts.Length);
                if (i >= parts.Length) continue;
                string part = parts[i];
                tutorialDiagram[i].GetComponentInChildren<HudText>().text = part;
                tutorialDiagramIcons[i].Icon = DiagramIcon(part, i);
            }
        }

        private static HudIcon DiagramIcon(string label, int position)
        {
            if (label.Contains(" PV", StringComparison.Ordinal) || label.Contains("point", StringComparison.OrdinalIgnoreCase))
                return HudIcon.Score;
            if (label.Contains("damage", StringComparison.OrdinalIgnoreCase)) return HudIcon.Damage;
            if (label.Contains("route", StringComparison.OrdinalIgnoreCase)) return HudIcon.Movement;
            if (label.Contains("confirm", StringComparison.OrdinalIgnoreCase) || label.Contains("save", StringComparison.OrdinalIgnoreCase))
                return HudIcon.Confirm;
            return position == 0 ? HudIcon.Target : position == 1 ? HudIcon.Guide : HudIcon.Confirm;
        }

        private void LayoutTutorial()
        {
            float w = Mathf.Min(345, width - 24);
            float x = TutorialReferenceScreen ? (width - w) / 2 : width - w - 12;
            float instructionHeight = Mathf.Ceil(tutorialInstruction.GetPreferredValues(tutorialInstruction.text, w - 16, 0).y) + 6;
            if (!tutorialEvidence && !tutorialHintOpen && tutorialHintText.text.Length == 0 &&
                Time.unscaledTime - tutorialStarted > 25 && tutorialStep.hint != null)
                tutorialHintText.text = "Need a pointer? Select Hint.";
            float helpHeight = tutorialHintText.text.Length == 0 ? 0 :
                Mathf.Ceil(tutorialHintText.GetPreferredValues(tutorialHintText.text, w - 16, 0).y) + 4;
            bool diagram = tutorialDiagram[0].gameObject.activeSelf;
            float titleHeight = Mathf.Max(26, Mathf.Ceil(tutorialTitle.GetPreferredValues(tutorialTitle.text, w - 16, 0).y) + 5);
            float row = titleHeight + 6 + instructionHeight + helpHeight + (diagram ? 53 : 0);
            float panelHeight = row + 56;
            float y = TutorialReferenceScreen ? Mathf.Max(18, (height - panelHeight) / 2) : tutorialArmy != null ?
                Mathf.Max(8, height - panelHeight - 12) :
                Mathf.Clamp(height * .51f - panelHeight / 2, 14, Mathf.Max(14, height - panelHeight - 78));
            var target = TutorialHighlight();
            if (tutorialHasBoard && width >= w * 2 + 30 && (HasOpenDrawer ||
                target is { } bounds && bounds.Overlaps(new Rect(x, y, w, panelHeight))))
                x = 12;
            HudWidgets.Place(tutorialPanel, x, y, w, panelHeight);
            HudWidgets.Place(tutorialTitle.rectTransform, 8, 3, w - 16, titleHeight);
            HudWidgets.Place(tutorialInstruction.rectTransform, 8, titleHeight + 5, w - 16, instructionHeight);
            HudWidgets.Place(tutorialHintText.rectTransform, 8, titleHeight + 5 + instructionHeight, w - 16, helpHeight);
            float tileWidth = (w - 24) / 3;
            for (int i = 0; i < tutorialDiagram.Length; i++)
            {
                HudWidgets.Place(tutorialDiagram[i], 8 + i * (tileWidth + 4), row - 49, tileWidth, 45);
                HudWidgets.Place(tutorialDiagram[i].GetComponentInChildren<HudText>(true).rectTransform, 3, 17, tileWidth - 6, 27);
            }
            float buttonWidth = (w - 24) / 3;
            for (int i = 0; i < tutorialButtons.Length; i++)
                HudWidgets.Place((RectTransform)tutorialButtons[i].transform, 8 + i % 3 * (buttonWidth + 4), row + i / 3 * 25, buttonWidth, 23);
            for (int i = 0; i < tutorialBorder.Length; i++) tutorialBorder[i].gameObject.SetActive(target.HasValue);
            if (target is not { } rect) return;
            const float line = 2;
            HudWidgets.Place(tutorialBorder[0], rect.x, rect.y, rect.width, line);
            HudWidgets.Place(tutorialBorder[1], rect.x, rect.yMax - line, rect.width, line);
            HudWidgets.Place(tutorialBorder[2], rect.x, rect.y, line, rect.height);
            HudWidgets.Place(tutorialBorder[3], rect.xMax - line, rect.y, line, rect.height);
        }

        private Rect? TutorialHighlight()
        {
            if (tutorialStep.focus is not { } key) return null;
            if (key.StartsWith("ui:", StringComparison.Ordinal))
            {
                if (Time.unscaledTime >= tutorialNextFocusLookup &&
                    (tutorialUiTarget == null || !tutorialUiTarget.gameObject.activeInHierarchy))
                {
                    tutorialUiTarget = GameObject.Find(key.Substring(3))?.transform as RectTransform;
                    tutorialNextFocusLookup = Time.unscaledTime + .15f;
                }
                if (tutorialUiTarget == null || !tutorialUiTarget.gameObject.activeInHierarchy) return null;
                var control = tutorialUiTarget;
                control.GetWorldCorners(tutorialCorners);
                Vector2 min = canvasRect.InverseTransformPoint(tutorialCorners[0]);
                Vector2 max = canvasRect.InverseTransformPoint(tutorialCorners[2]);
                return new Rect(min.x - canvasRect.rect.xMin - 2, canvasRect.rect.yMax - max.y - 2,
                    max.x - min.x + 4, max.y - min.y + 4);
            }
            if (tutorialWorldPoint(key) is not { } screen || !new Rect(0, 0, Screen.width, Screen.height).Contains(screen)) return null;
            var canvas = canvasRect.GetComponent<Canvas>();
            var camera = canvas.renderMode == RenderMode.ScreenSpaceOverlay ? null : canvas.worldCamera;
            RectTransformUtility.ScreenPointToLocalPointInRectangle(canvasRect, screen, camera, out var point);
            return new Rect(point.x - canvasRect.rect.xMin - 22, canvasRect.rect.yMax - point.y - 22, 44, 44);
        }

        private readonly Vector3[] tutorialCorners = new Vector3[4];
        private int tutorialContextStep;
    }
}
