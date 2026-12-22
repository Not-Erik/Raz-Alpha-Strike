using TMPro;
using System.Collections;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using UnityEngine.UI;

namespace AlphaStrike.Battlefield
{
    public sealed class CombatPreviewSceneTests
    {
        [UnityTest]
        public IEnumerator RealFourHexLanesPreviewCancelAndResolveDamage()
        {
            yield return SceneManager.LoadSceneAsync("Battlefield");
            var view = Object.FindAnyObjectByType<BattlefieldView>();
            view.Animation.Speed = PlaybackSpeed.Instant;
            var allied = Find("Allied Atlas");
            var enemy = Find("Enemy Atlas");
            var flank = Find("Allied Atlas 2");
            var blocked = Find("Enemy Atlas 5");

            view.SelectUnit(allied, 1);
            Assert.That(view.CombatShortcut(true), Is.True);
            view.SelectUnit(enemy, 2);
            Assert.That(view.CombatShortcut(true), Is.True);
            view.SelectUnit(flank, 3);
            var movement = view.Movement;
            var start = flank.State.Position;
            movement.Press(Hex.FromOffset(15, 8), Vector2.zero, 1, false);
            movement.Press(start, Vector2.zero, 1, false);
            movement.Press(start, Vector2.zero, 1, false);
            // Stationary facing after paid backtracking, restored to northwest.
            var center = flank.transform.position;
            var end = Camera.main.WorldToScreenPoint(center + new Vector3(-1.5f, 0, 0.866f));
            var projected = Camera.main.WorldToScreenPoint(center);
            movement.AbortHold();
            movement.Press(start, projected, 1, false);
            movement.Hover(null, end, false);
            movement.Release(1, false);
            Assert.That(flank.State.Movement, Is.EqualTo(MovementMode.Ground));
            view.SelectUnit(blocked, 4);
            Assert.That(view.CombatShortcut(true), Is.True);

            view.SelectUnit(enemy, 5);
            Assert.That(GameObject.Find("Battle actions"), Is.Null);
            Assert.That(GameObject.Find("Attack preview"), Is.Null);
            view.SelectUnit(allied, 5);
            Assert.That(GameObject.Find("Action Attack").transform.Find("Icon").GetComponent<Graphic>().color, Is.EqualTo(PrototypeHud.Amber));
            float previousZoom = Camera.main.orthographicSize;
            Assert.That(view.HandleTab(), Is.True, "Tab chooses a legal target before any manual selection.");
            Assert.That(Camera.main.orthographicSize, Is.EqualTo(previousZoom), "Selection starts a transition.");
            view.TickTargetCamera(0.14f);
            Assert.That(Camera.main.orthographicSize, Is.LessThan(previousZoom).And.GreaterThan(previousZoom / 1.15f));
            view.TickTargetCamera(1);
            Assert.That(GameObject.Find("Declare shot").GetComponent<Button>().interactable, Is.True);
            var screen = Camera.main.WorldToScreenPoint(enemy.transform.position + Vector3.up * 0.52f);
            view.PressBoard(screen, 1, 6);
            var line = GameObject.Find("Combat sight line").GetComponent<LineRenderer>();
            Assert.That(line.enabled, Is.True);
            var centered = Camera.main.WorldToViewportPoint(enemy.transform.position);
            Assert.That(centered.x, Is.EqualTo(0.5f).Within(0.01f));
            Assert.That(centered.y, Is.EqualTo(0.5f).Within(0.01f));
            Assert.That(line.startColor, Is.EqualTo((Color)new Color32(0x79, 0xB7, 0x80, 255)));
            Assert.That(view.CycleTarget(), Is.True);
            view.TickTargetCamera(1);
            Assert.That(Camera.main.orthographicSize, Is.EqualTo(previousZoom / 1.15f).Within(0.001f));
            Assert.That(line.sharedMaterial.GetFloat("_DashRepeat"), Is.GreaterThan(0));
            Assert.That(line.startColor, Is.EqualTo((Color)new Color32(0xAA, 0xAB, 0xB0, 255)));
            Assert.That(GameObject.Find("Declare shot").GetComponent<Button>().interactable, Is.False);
            Assert.That(view.CombatShortcut(false), Is.False);
            Assert.That(view.CycleTarget(), Is.True);
            Assert.That(view.CombatShortcut(false), Is.True);
            Assert.That(view.CombatShortcut(false), Is.False);

            view.SelectUnit(flank, 7);
            Assert.That(view.CycleTarget(), Is.True);
            Assert.That(Label("Attack target").text, Is.EqualTo("ATLAS-TST-1"));
            Assert.That(Label("Attack distance and range").text, Is.EqualTo("4 hexes · Medium"));
            var panel = GameObject.Find("Attack preview").GetComponent<RectTransform>();
            var panelCenter = ScreenCenter(panel.gameObject);
            Assert.That(panelCenter.x / Screen.width, Is.EqualTo(0.5f).Within(0.01f));
            Assert.That(panel.anchorMin.y, Is.EqualTo(1));
            var corners = new Vector3[4];
            panel.GetWorldCorners(corners);
            float top = RectTransformUtility.WorldToScreenPoint(null, corners[1]).y;
            Assert.That(top, Is.InRange(Screen.height - 16, Screen.height - 3));
            Assert.That(Label("Attack probability").fontSize, Is.GreaterThan(Label("Required attack roll").fontSize));
            Assert.That(Label("Attack probability").enableAutoSizing, Is.False);
            Assert.That(panel.Find("Modifier Cover/Value").GetComponent<TMP_Text>().text, Is.EqualTo("+1"));
            Canvas.ForceUpdateCanvases();
            foreach (string modifier in new[] { "Skill", "Combat", "Target", "Range", "Woods", "Cover", "Water" })
            {
                var label = panel.Find($"Modifier {modifier}/Value").GetComponent<TMP_Text>();
                Assert.That(label.textInfo.characterCount, Is.EqualTo(label.text.Length), modifier);
                Assert.That(label.textInfo.characterInfo[0].isVisible, Is.True, modifier);
                Assert.That(label.textInfo.characterInfo[0].character, Is.EqualTo(label.text[0]), modifier);
            }
            Assert.That(Label("Required attack roll").text, Is.EqualTo($"{HudIcons.Mark(HudIcon.Dice)} 7+"));
            Assert.That(Label("Predicted attack damage").text, Does.StartWith(HudIcons.Mark(HudIcon.Damage)));
            Assert.That(GameObject.Find("Action Physical").transform.Find("Hotkey").GetComponent<TMP_Text>().text, Is.EqualTo("3"));
            Assert.That(GameObject.Find("Action Skip").transform.Find("Hotkey").GetComponent<TMP_Text>().text, Is.EqualTo("4"));
            Assert.That(GameObject.Find("Focus selected"), Is.Null);
            Assert.That(line.startColor, Is.EqualTo((Color)new Color32(0xBC, 0x8F, 0xD8, 255)));
            Assert.That(enemy.transform.Find("Selection rim").GetComponent<MeshRenderer>().enabled, Is.True);
            Assert.That(flank.State.Overheat, Is.EqualTo(2));
            var overheatPlus = GameObject.Find("Increase overheat").GetComponent<Button>();
            Assert.That(overheatPlus.GetComponentInChildren<HudIconGraphic>().Icon, Is.EqualTo(HudIcon.Plus));
            Assert.That(overheatPlus.GetComponentInChildren<HudIconGraphic>().rectTransform.rect.width,
                Is.LessThan(overheatPlus.GetComponent<RectTransform>().rect.width));
            overheatPlus.onClick.Invoke();
            Assert.That(Label("Overheat value").text, Is.EqualTo($"{HudIcons.Mark(HudIcon.Overheat)} 1/2"));
            GameObject.Find("Cancel target").GetComponent<Button>().onClick.Invoke();
            view.TickTargetCamera(1);
            Assert.That(Camera.main.orthographicSize, Is.EqualTo(previousZoom).Within(0.001f));
            Assert.That(line.enabled, Is.False);
            Assert.That(enemy.transform.Find("Selection rim").GetComponent<MeshRenderer>().enabled, Is.False);
            Assert.That(view.CombatShortcut(false), Is.False, "Cancel must clear the target.");
            Assert.That(view.CycleTarget(), Is.True, "Cancel must keep the acting unit available.");
            Assert.That(view.Hud.PressAction(4), Is.True);
            Assert.That(GameObject.Find("Turn and phase").GetComponent<TMP_Text>().text, Does.Contain("Combat · Enemy"));
            GameObject.Find("Toggle combat log").GetComponent<Button>().onClick.Invoke();
            var recent = GameObject.Find("Recent combat log");
            Assert.That(recent.GetComponent<Image>().raycastTarget, Is.False);
            Assert.That(recent.GetComponentInChildren<TMP_Text>().raycastTarget, Is.True);
            Assert.That(view.Hud.Contains(ScreenCenter(recent)), Is.False);
            for (int i = 0; i < 6 && !recent.GetComponentInChildren<TMP_Text>().text.Contains("\u00A0+\u00A0"); i++)
                view.ReadCameraWheel(ScreenCenter(recent), 120, false);
            Assert.That(recent.GetComponentInChildren<TMP_Text>().text, Does.Contain("\u00A0+\u00A0"));
            view.Hud.ShowFloatingAttack(new Vector3(Screen.width / 2f, Screen.height / 2f, 1), "TN 7  ·  Hit 58.3%");
            var floating = GameObject.Find("Floating attack preview");
            Assert.That(floating.GetComponent<Image>().raycastTarget, Is.False);
            Assert.That(floating.GetComponentInChildren<TMP_Text>().raycastTarget, Is.False);
            var floatingCenter = ScreenCenter(floating);
            bool blockedWhileVisible = view.Hud.Contains(floatingCenter);
            view.Hud.ShowFloatingAttack(default, null);
            Assert.That(view.Hud.Contains(floatingCenter), Is.EqualTo(blockedWhileVisible));
            GameObject.Find("Menu").GetComponent<Button>().onClick.Invoke();
            GameObject.Find("Log").GetComponent<Button>().onClick.Invoke();
            Assert.That(System.Array.Exists(Object.FindObjectsByType<TMP_Text>(FindObjectsSortMode.None),
                label => label.text.Contains("(Standard, TN") && label.text.Contains("damage") && label.text.Contains("checks") &&
                    label.text.Contains("woods") && label.text.Contains("spotting")), Is.True);
            Assert.That(enemy.State.Readout.Armor, Is.LessThanOrEqualTo(enemy.State.Definition.Profile.Armor));
        }

        [UnityTest]
        public IEnumerator ResolutionSettingAppliesWhenStartingANewFixture()
        {
            yield return SceneManager.LoadSceneAsync("Battlefield");
            GameObject.Find("Menu").GetComponent<Button>().onClick.Invoke();
            GameObject.Find("Settings").GetComponent<Button>().onClick.Invoke();
            GameObject.Find("Gameplay").GetComponent<Button>().onClick.Invoke();
            var setting = GameObject.Find("Resolution method").GetComponent<Button>();
            Assert.That(setting.GetComponentInChildren<TMP_Text>().text, Does.Contain("Standard"));
            setting.onClick.Invoke();
            yield return null;
            setting = GameObject.Find("Resolution method").GetComponent<Button>();
            Assert.That(setting.GetComponentInChildren<TMP_Text>().text, Does.Contain("MAR"));
            Assert.That(System.Array.Exists(Object.FindObjectsByType<TMP_Text>(FindObjectsSortMode.None),
                label => label.text == "Current battle: Standard"), Is.True);
            MainMenuTestNavigation.Open();
            GameObject.Find("Scenarios").GetComponent<Button>().onClick.Invoke();
            MainMenuTestNavigation.FilterScenario("Small");
            GameObject.Find("Small").GetComponent<Button>().onClick.Invoke();
            yield return null;
            GameObject.Find("Menu").GetComponent<Button>().onClick.Invoke();
            GameObject.Find("Settings").GetComponent<Button>().onClick.Invoke();
            GameObject.Find("Gameplay").GetComponent<Button>().onClick.Invoke();
            Assert.That(System.Array.Exists(Object.FindObjectsByType<TMP_Text>(FindObjectsSortMode.None),
                label => label.text == "Current battle: MAR"), Is.True);
            GameObject.Find("Resolution method").GetComponent<Button>().onClick.Invoke();
            yield return null;
            Assert.That(GameObject.Find("Resolution method").GetComponentInChildren<TMP_Text>().text, Does.Contain("Dual-Factor"));
        }

        [TestCase(1280, 720)]
        [TestCase(1920, 1080)]
        [TestCase(800, 450)]
        [TestCase(720, 360)]
        public void AttackPanelConstrainsTheDetailsInsteadOfShrinkingText(int width, int height)
        {
            var root = new GameObject("Test attack panel", typeof(RectTransform));
            try
            {
                var panel = new AttackPreviewPanel(root.GetComponent<RectTransform>(), _ => { }, () => { }, () => { },
                    _ => { }, _ => { }, () => { }, () => { });
                panel.SetReadout("AM-PRM-RH7", "12 hexes · Medium", "7+", "83.3%", "0–4", new string('W', 800),
                    true, new int?[] { 4, 0, 1, 2, 0, 0, 0 });
                panel.SetMode("Semi-guided LRM", 2, true);
                panel.SetAllocations(true, 1, true, 1);
                panel.SetOverheat(1, 2);
                panel.Layout(width, height, 40, false);
                Assert.That(panel.Root.rect.width, Is.LessThan(width - 80));
                Assert.That(panel.Height + AttackPreviewPanel.TopMargin, Is.LessThanOrEqualTo(height / 2f));
                var rect = (RectTransform)panel.Root.Find("Attack controls/Firing mode selector");
                var center = panel.Root.InverseTransformPoint(rect.TransformPoint(rect.rect.center)).x;
                Assert.That(center, Is.EqualTo(0).Within(0.01f));
                float before = panel.Root.rect.width;
                panel.SetOverheat(0, 0);
                panel.SetMode("Direct fire", 1);
                panel.Layout(width, height, 40, false);
                Assert.That(panel.Root.rect.width, Is.LessThan(before));
                Assert.That(panel.Root.InverseTransformPoint(rect.TransformPoint(rect.rect.center)).x, Is.EqualTo(0).Within(0.01f));
                Assert.That(rect.Find("Previous firing mode").gameObject.activeSelf, Is.False);
                Assert.That(rect.Find("Next firing mode").gameObject.activeSelf, Is.False);
            }
            finally { Object.DestroyImmediate(root); }
        }

        private static TMP_Text Label(string name) => GameObject.Find(name).GetComponent<TMP_Text>();

        private static Vector2 ScreenCenter(GameObject overlay)
        {
            var rect = (RectTransform)overlay.transform;
            return RectTransformUtility.WorldToScreenPoint(null, rect.TransformPoint(rect.rect.center));
        }

        private static UnitPiece Find(string name) => GameObject.Find(name).GetComponent<UnitPiece>();
    }
}
