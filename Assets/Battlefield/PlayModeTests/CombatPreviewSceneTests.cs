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
            var text = GameObject.Find("Shot details").GetComponent<TMP_Text>().text;
            Assert.That(text.Split('\n')[0], Is.EqualTo("ATLAS-TST-1 - 4 hexes - medium"));
            var panel = GameObject.Find("Attack preview").GetComponent<RectTransform>();
            var panelCenter = ScreenCenter(panel.gameObject);
            Assert.That(panelCenter.x / Screen.width, Is.EqualTo(0.5f).Within(0.01f));
            Assert.That(panel.anchorMin.y, Is.EqualTo(1));
            var corners = new Vector3[4];
            panel.GetWorldCorners(corners);
            float top = RectTransformUtility.WorldToScreenPoint(null, corners[1]).y;
            Assert.That(top, Is.InRange(Screen.height - 16, Screen.height - 3));
            var details = GameObject.Find("Shot details").GetComponent<TMP_Text>();
            Assert.That(details.fontSize, Is.EqualTo(15));
            Assert.That(details.enableAutoSizing, Is.False);
            Assert.That(details.preferredHeight, Is.LessThanOrEqualTo(details.rectTransform.rect.height));
            Assert.That(GameObject.Find("Action Physical").transform.Find("Hotkey").GetComponent<TMP_Text>().text, Is.EqualTo("3"));
            Assert.That(GameObject.Find("Action Skip").transform.Find("Hotkey").GetComponent<TMP_Text>().text, Is.EqualTo("4"));
            Assert.That(GameObject.Find("Focus selected"), Is.Null);
            Assert.That(text, Does.Contain("4 hex").And.Contain($"{HudIcons.Mark(HudIcon.Cover)} +1").And.Contain($"{HudIcons.Mark(HudIcon.Dice)} 7").And.Contain(HudIcons.Mark(HudIcon.Damage)));
            Assert.That(line.startColor, Is.EqualTo((Color)new Color32(0xBC, 0x8F, 0xD8, 255)));
            Assert.That(enemy.transform.Find("Selection rim").GetComponent<MeshRenderer>().enabled, Is.True);
            Assert.That(flank.State.Overheat, Is.EqualTo(2));
            var overheatPlus = GameObject.Find("Increase overheat").GetComponent<Button>();
            Assert.That(overheatPlus.GetComponentInChildren<HudIconGraphic>().Icon, Is.EqualTo(HudIcon.Plus));
            Assert.That(overheatPlus.GetComponentInChildren<HudIconGraphic>().rectTransform.rect.width,
                Is.LessThan(overheatPlus.GetComponent<RectTransform>().rect.width));
            overheatPlus.onClick.Invoke();
            Assert.That(GameObject.Find("Overheat value").GetComponent<TMP_Text>().text, Is.EqualTo($"{HudIcons.Mark(HudIcon.Overheat)} 1 / 2"));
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
                label => label.text.Contains("(Standard, TN") && label.text.Contains("damage") && label.text.Contains("checks")), Is.True);
            Assert.That(enemy.State.Readout.Armor, Is.LessThanOrEqualTo(enemy.State.Definition.Profile.Armor));
        }

        [UnityTest]
        public IEnumerator ResolutionSettingAppliesWhenStartingANewFixture()
        {
            yield return SceneManager.LoadSceneAsync("Battlefield");
            GameObject.Find("Menu").GetComponent<Button>().onClick.Invoke();
            var setting = GameObject.Find("Resolution method").GetComponent<Button>();
            Assert.That(setting.GetComponentInChildren<TMP_Text>().text, Does.Contain("Standard"));
            setting.onClick.Invoke();
            yield return null;
            setting = GameObject.Find("Resolution method").GetComponent<Button>();
            Assert.That(setting.GetComponentInChildren<TMP_Text>().text, Does.Contain("MAR"));
            Assert.That(System.Array.Exists(Object.FindObjectsByType<TMP_Text>(FindObjectsSortMode.None),
                label => label.text == "Current battle: Standard"), Is.True);
            GameObject.Find("Small").GetComponent<Button>().onClick.Invoke();
            yield return null;
            GameObject.Find("Menu").GetComponent<Button>().onClick.Invoke();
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
            Assert.That(PrototypeHud.AttackDetailWidth(width, 160, 48), Is.EqualTo(242));
            Assert.That(PrototypeHud.AttackDetailWidth(width, 2000, 48), Is.LessThan(width - 100));
            Assert.That(PrototypeHud.AttackDetailHeight(height, 68, 70), Is.EqualTo(68));
            Assert.That(PrototypeHud.AttackDetailHeight(height, 600, 70) + 70, Is.LessThan(height / 2f));
        }

        private static Vector2 ScreenCenter(GameObject overlay)
        {
            var rect = (RectTransform)overlay.transform;
            return RectTransformUtility.WorldToScreenPoint(null, rect.TransformPoint(rect.rect.center));
        }

        private static UnitPiece Find(string name) => GameObject.Find(name).GetComponent<UnitPiece>();
    }
}
