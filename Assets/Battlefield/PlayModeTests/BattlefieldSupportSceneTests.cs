using System.Collections;
using System.Linq;
using NUnit.Framework;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using UnityEngine.UI;

namespace AlphaStrike.Battlefield
{
    public sealed class BattlefieldSupportSceneTests
    {
        [UnityTest]
        public IEnumerator BspScenarioPurchasesAndReactsWithoutSpendingTheSelectedPilotsAction()
        {
            yield return SceneManager.LoadSceneAsync("Battlefield");
            Click("Menu");
            Click("Settings");
            Click("Gameplay");
            Assert.That(Caption("Battlefield support"), Does.Contain("Current: on"));
            Assert.That(Caption("BSP test budget"), Does.Contain("12 per side"));
            MainMenuTestNavigation.Open();
            Click("Scenarios");
            MainMenuTestNavigation.FilterScenario("BSP and pilot test scenario");
            Click("BSP and pilot test scenario");
            yield return null;
            Assert.That(Caption("BSP balance"), Does.Contain("Allied").And.Contain("12 remaining"));
            var view = Object.FindAnyObjectByType<BattlefieldView>();
            view.Hud.Inspect("Urban terrain · Elevation 2\nCover available", null);
            var terrain = (RectTransform)GameObject.Find("Terrain inspector").transform;
            var support = (RectTransform)GameObject.Find("Battlefield support controls").transform;
            Assert.That(support.parent, Is.SameAs(terrain.parent));
            Assert.That(-support.anchoredPosition.y, Is.GreaterThanOrEqualTo(terrain.rect.height + 4));
            var scroll = GameObject.Find("BSP scroll").GetComponent<ScrollRect>();
            Canvas.ForceUpdateCanvases();
            Assert.That(scroll.content.rect.height, Is.GreaterThan(scroll.viewport.rect.height));
            Assert.That(GameObject.Find("BSP Ready").transform.parent, Is.Not.SameAs(scroll.content));
            scroll.OnScroll(new PointerEventData(EventSystem.current) { scrollDelta = Vector2.down });
            Assert.That(scroll.content.anchoredPosition.y, Is.GreaterThan(0));
            Vector2 overCards = RectTransformUtility.WorldToScreenPoint(null, scroll.viewport.TransformPoint(scroll.viewport.rect.center));
            Assert.That(view.ReadCameraWheel(overCards, -1, view.Hud.Contains(overCards)), Is.Zero);
            scroll.verticalNormalizedPosition = 1;
            Assert.That(Caption("BSP card Light Strike"), Is.EqualTo("Light Strike"));
            Assert.That(GameObject.Find("BSP card Long Tom").GetComponent<HudHint>().Explanation, Does.Contain("Scatters").And.Contain("TN 9"));
            Assert.That(GameObject.Find("BSP Refund Light Strike").GetComponent<Button>().interactable, Is.False);
            Click("BSP Buy Light Strike");
            Assert.That(Caption("BSP balance"), Does.Contain("10 remaining"));
            Assert.That(GameObject.Find("BSP card Light Strike").GetComponentsInChildren<HudText>().Any(t => t.text == "2 BSP  ·  ×1"), Is.True);
            Click("BSP Refund Light Strike");
            Assert.That(Caption("BSP balance"), Does.Contain("12 remaining"));
            Click("BSP Buy Light Strike");
            Click("BSP Buy Light Minefield");
            Click("BSP Ready");
            Assert.That(Caption("BSP setup status"), Does.Contain("Place or refund"));
            Click("BSP Refund Light Minefield");
            Click("BSP Ready");
            Assert.That(Caption("BSP balance"), Does.Contain("Enemy").And.Contain("12 remaining"));
            Click("BSP Buy Light Air Cover");
            Click("BSP Ready");
            yield return null;

            var pieces = Object.FindObjectsByType<UnitPiece>();
            var attacker = pieces.Single(piece => piece.State.Definition.Id == "spa-40");
            var target = pieces.Single(piece => piece.State.Definition.Id == "spa-55");
            Assert.That(attacker.State.HasSpa(PilotAbility.HumanTro), Is.True);
            for (int i = 0; i < pieces.Length && Caption("Turn and phase").Contains("Movement"); i++)
                Assert.That(view.CombatShortcut(true), Is.True);
            yield return null;

            Assert.That(Caption("Turn and phase"), Does.Contain("Combat").And.Contain("Allied"));
            Click("BSP Aim Light Strike");
            var screen = Camera.main.WorldToScreenPoint(target.transform.position + Vector3.up * 0.5f);
            view.PressBoard(screen, 1, 1);
            Assert.That(Caption("Battlefield support preview"), Does.Contain("TN 5").And.Contain("1 damage"));
            Assert.That(view.CombatShortcut(false), Is.True);
            Assert.That(Caption("Battlefield support preview"), Does.Contain("Enemy defense").And.Contain("Light TN 3"));
            Assert.That(view.CombatShortcut(true), Is.False);
            Click("BSP Light cover");
            Assert.That(attacker.State.HumanTroSpent, Is.False);
            Assert.That(Caption("Turn and phase"), Does.Contain("Combat").And.Contain("Allied"));
            Assert.That(GameObject.Find("BSP Light cover"), Is.Null);
        }

        [UnityTest]
        public IEnumerator DetailedLogDefaultsOnAndRetainsTheMenuPreferenceAcrossBattles()
        {
            const string key = "AlphaStrike.DetailedCombatLog";
            bool hadValue = PlayerPrefs.HasKey(key);
            int saved = PlayerPrefs.GetInt(key);
            try
            {
                PlayerPrefs.DeleteKey(key);
                yield return SceneManager.LoadSceneAsync("Battlefield");
                var view = Object.FindAnyObjectByType<BattlefieldView>();
                view.Hud.RecordBattleEvent("Recorded attack", null, "Intermediate calculation");
                view.Hud.RecordBattleEvent(null, null, "Detailed-only result");
                Click("Toggle combat log");
                var dock = GameObject.Find("Recent combat log");
                var rect = (RectTransform)dock.transform;
                var size = rect.sizeDelta;
                var recent = dock.GetComponentInChildren<TMP_Text>();
                Assert.That(recent.fontSize, Is.EqualTo(12.75f));
                Assert.That(recent.text, Does.Contain("Detailed-only result"));
                Click("Menu");
                Click("Settings");
                Click("Gameplay");
                Assert.That(Caption("Detailed combat log"), Does.Contain("on"));
                Click("Detailed combat log");
                Assert.That(Caption("Detailed combat log"), Does.Contain("off"));
                Assert.That(PlayerPrefs.GetInt(key), Is.Zero);
                Assert.That(rect.sizeDelta, Is.EqualTo(size));
                Assert.That(recent.fontSize, Is.EqualTo(12.75f));
                Assert.That(recent.text, Does.Contain("Recorded attack").And.Not.Contain("Detailed-only result"));
                Click("Menu");
                Click("Log");
                var entries = Object.FindObjectsByType<TMP_Text>().Where(text => text.name == "Entry").ToArray();
                Assert.That(entries.Any(text => text.text == "Recorded attack" && text.fontSize == 12.75f), Is.True);
                Assert.That(entries.Any(text => text.text.Contains("Intermediate calculation")), Is.False);

                yield return SceneManager.LoadSceneAsync("Battlefield");
                Click("Menu");
                Click("Settings");
                Click("Gameplay");
                Assert.That(Caption("Detailed combat log"), Does.Contain("off"));
                Click("Detailed combat log");
                Assert.That(PlayerPrefs.GetInt(key), Is.EqualTo(1));
            }
            finally
            {
                if (hadValue) PlayerPrefs.SetInt(key, saved);
                else PlayerPrefs.DeleteKey(key);
                PlayerPrefs.Save();
            }
        }

        private static void Click(string name) => GameObject.Find(name).GetComponent<Button>().onClick.Invoke();
        private static string Caption(string name)
        {
            var control = GameObject.Find(name);
            Assert.That(control, Is.Not.Null, name);
            return control.GetComponentInChildren<TMP_Text>().text;
        }

#if UNITY_EDITOR
        [UnityTest, Explicit("Captures 1080p BSP cards and miniature bases.")]
        public IEnumerator CaptureBspAndMiniatureBasesAt1080p()
        {
            yield return SceneManager.LoadSceneAsync("Battlefield");
            var camera = Camera.main;
            using var capture = new MechRegionTests.Capture(camera, 1920, 1080);
            if (!capture.Available) Assert.Ignore("Capture requires a graphics device.");
            string folder = System.IO.Path.GetFullPath(System.IO.Path.Combine(Application.dataPath, "..", "..", "Reports"));
            System.IO.Directory.CreateDirectory(folder);
            var canvas = GameObject.Find("Battlefield HUD").GetComponent<Canvas>();
            var scaler = canvas.GetComponent<CanvasScaler>();
            float originalScale = scaler.scaleFactor;
            var originalMode = canvas.renderMode;
            int cameraMask = camera.cullingMask;
            canvas.renderMode = RenderMode.ScreenSpaceCamera;
            canvas.worldCamera = camera;
            canvas.planeDistance = camera.nearClipPlane + .1f;
            camera.cullingMask |= 1 << canvas.gameObject.layer;
            try
            {
                MainMenuTestNavigation.Open();
                Click("Scenarios");
                MainMenuTestNavigation.FilterScenario("BSP and pilot test scenario");
                Click("BSP and pilot test scenario");
                yield return null;
                Object.FindAnyObjectByType<BattlefieldView>().Hud.Inspect("Urban terrain · Elevation 2\nCover available", null);
                Click("BSP Buy Light Strike");
                Save("BSP_Cards");
                var scroll = GameObject.Find("BSP scroll").GetComponent<ScrollRect>();
                scroll.verticalNormalizedPosition = 0;
                yield return null;
                Save("BSP_Scrolled");
                Click("BSP Ready");
                Click("BSP Ready");
                yield return null;

                var pieces = Object.FindObjectsByType<UnitPiece>().Where(piece => !piece.IsMovementGhost).ToArray();
                var blue = pieces.First(piece => piece.State.Team == Team.Allied);
                var red = pieces.First(piece => piece.State.Team == Team.Enemy);
                foreach (var other in pieces)
                    if (other != blue && other != red) other.gameObject.SetActive(false);
                Vector3 center = GameObject.Find("Hex 13,8").transform.position;
                blue.transform.position = center + Vector3.left;
                red.transform.position = center + Vector3.right;
                blue.Face((HexDirection)0);
                red.Face((HexDirection)1);
                canvas.enabled = false;
                camera.transform.position = center + new Vector3(1.5f, 3.4f, 5);
                camera.transform.LookAt(center + Vector3.up * .55f);
                camera.orthographicSize = 1.8f;
                Save("Bases_Tactical");

                canvas.enabled = true;
                var overlay = HudWidgets.Rect(canvas.transform, "Base preview evidence");
                HudWidgets.Fill(overlay);
                HudWidgets.Surface(overlay, HudWidgets.Background);
                foreach (var (team, x) in new[] { (Team.Allied, -234), (Team.Enemy, 234) })
                {
                    var box = HudWidgets.Rect(overlay, "Miniature preview");
                    HudWidgets.Anchor(box, .5f, .5f);
                    box.anchoredPosition = new Vector2(x, 0);
                    box.sizeDelta = Vector2.one * 436;
                    var preview = box.gameObject.AddComponent<CatalogModelPreview>();
                    preview.Initialize(box.gameObject.AddComponent<RawImage>(), orbit: true);
                    preview.SetTeam(team);
                    preview.Show("BattleMech", "Units/atlas/LOD0");
                    preview.OnDrag(new PointerEventData(EventSystem.current)
                        { delta = new Vector2(-60, 0), button = PointerEventData.InputButton.Left });
                }
                yield return null;
                yield return null;
                Save("Bases_Previews");
            }
            finally
            {
                canvas.enabled = true;
                canvas.renderMode = originalMode;
                canvas.scaleFactor = scaler.scaleFactor = originalScale;
                camera.cullingMask = cameraMask;
            }

            void Save(string suffix)
            {
                canvas.scaleFactor = scaler.scaleFactor = 1.2f;
                capture.Save(System.IO.Path.Combine(folder, "AlphaStrike_TacticalVisuals_" + suffix + ".png"));
            }
        }
#endif
    }
}
