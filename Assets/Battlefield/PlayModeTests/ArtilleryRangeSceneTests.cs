using TMPro;
using System.Collections;
using System.Linq;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using UnityEngine.UI;

namespace AlphaStrike.Battlefield
{
    public sealed class ArtilleryRangeSceneTests
    {
        [UnityTest]
        public IEnumerator DeepWaterHasAnUpwardSurfaceAndAnExposedShallowSidewall()
        {
            yield return SceneManager.LoadSceneAsync("Battlefield");
            Click("Menu");
            Click("Mixed ground scenario");
            yield return null;
            Physics.SyncTransforms();

            var deep = GameObject.Find("Hex 8,5").GetComponent<MeshCollider>();
            var shallow = GameObject.Find("Hex 7,5").GetComponent<MeshCollider>();
            Assert.That(deep.transform.localScale.y, Is.GreaterThan(0));
            var center = deep.transform.position;
            Assert.That(deep.Raycast(new Ray(center + Vector3.up * 4, Vector3.down), out var top, 5), Is.True);
            Assert.That(top.point.y, Is.EqualTo(-2 * BattlefieldView.ElevationStep).Within(0.001f));
            Assert.That(top.normal.y, Is.GreaterThan(0.99f));

            Vector3 toShallow = shallow.transform.position - center;
            toShallow.y = 0;
            var sideStart = center + Vector3.up * (BattlefieldView.ElevationStep / 2);
            Assert.That(shallow.Raycast(new Ray(sideStart, toShallow.normalized), out var side, toShallow.magnitude), Is.True);
            Assert.That(Mathf.Abs(side.normal.y), Is.LessThan(0.01f));
            Assert.That(Vector3.Dot(side.normal, toShallow.normalized), Is.LessThan(-0.9f));
        }

        [UnityTest]
        public IEnumerator NamedGunsShowConventionalAndDelayedHomingPreviewAndLog()
        {
            yield return SceneManager.LoadSceneAsync("Battlefield");
            Click("Menu");
            Click("Mixed ground scenario");
            yield return null;
            var view = Object.FindAnyObjectByType<BattlefieldView>();
            var pieces = Object.FindObjectsByType<UnitPiece>();
            var longTom = pieces.Single(piece => piece.State.Definition.Id == "art-long-tom");
            var arrow = pieces.Single(piece => piece.State.Definition.Id == "art-arrow");
            var near = pieces.Single(piece => piece.State.Position.Equals(Hex.FromOffset(16, 12)));
            var far = pieces.Single(piece => piece.State.Position.Equals(Hex.FromOffset(27, 12)));
            var phase = GameObject.Find("Turn and phase").GetComponent<TMP_Text>();
            for (int i = 0; i < pieces.Length && phase.text.Contains("Movement"); i++)
                Assert.That(view.CombatShortcut(true), Is.True);

            view.SelectUnit(longTom, 1);
            yield return null;
            Click("Toggle special actions");
            Canvas.ForceUpdateCanvases();
            var primary = GameObject.Find("Battle actions").GetComponent<RectTransform>();
            var specials = GameObject.Find("Special combat actions").GetComponent<RectTransform>();
            Assert.That(specials.anchoredPosition.y, Is.GreaterThanOrEqualTo(primary.anchoredPosition.y + primary.rect.height));
            Assert.That(specials.anchoredPosition.x, Is.EqualTo(primary.anchoredPosition.x));
            Assert.That(GameObject.Find("Aim Arrow IV homing"), Is.Null);
            Click("Aim artillery");
            ClickTarget(view, near, 2);
            yield return null;
            Assert.That(Readout(), Does.Contain("ART-LT").And.Contain("This turn").And.Contain("3/1"));
            Assert.That(GameObject.Find("Artillery impact preview").GetComponent<MeshFilter>().sharedMesh.vertexCount, Is.GreaterThan(0));
            Assert.That(view.CombatShortcut(false), Is.True);

            view.SelectUnit(arrow, 3);
            yield return null;
            if (GameObject.Find("Aim Arrow IV homing") == null) Click("Toggle special actions");
            Assert.That(GameObject.Find("Aim Arrow IV homing"), Is.Not.Null);
            Click("Toggle special actions");
            Assert.That(GameObject.Find("Aim Arrow IV homing"), Is.Null);
            Click("Toggle special actions");
            Click("Aim Arrow IV homing");
            ClickTarget(view, far, 4);
            yield return null;
            Assert.That(Readout(), Does.Contain("requires TAG").And.Contain("Impact turn 2"));
            Assert.That(view.CombatShortcut(false), Is.True);
            Click("Toggle combat log");
            var log = GameObject.Find("Recent combat log").GetComponentInChildren<TMP_Text>();
            Assert.That(log.text, Does.Contain("ART-AIS homing").And.Contain("impact turn 2"));
            var logPoint = RectTransformUtility.WorldToScreenPoint(null, log.rectTransform.TransformPoint(log.rectTransform.rect.center));
            for (int i = 0; i < 5 && !log.text.Contains("ART-LT"); i++) view.Hud.ScrollRecentLog(logPoint, 120);
            Assert.That(log.text, Does.Contain("ART-LT"));
        }

        [UnityTest]
        public IEnumerator AirSupportScenarioUsesAirborneArrowAndKeepsTheGroundFixtureAvailable()
        {
            yield return SceneManager.LoadSceneAsync("Battlefield");
            Click("Menu");
            Click("Mixed air support scenario");
            yield return null;
            var pieces = Object.FindObjectsByType<UnitPiece>();
            var craft = pieces.Single(piece => piece.State.Definition.Id == "vtol-artillery-test");
            Assert.That(craft.State.Altitude, Is.EqualTo(3));
            Assert.That(craft.State.Definition.Artillery.Single().Code, Is.EqualTo("ART-AIS"));
            Assert.That(ElectronicRules.ProbeRadius(craft.State), Is.EqualTo(6));
            Assert.That(ElectronicRules.CoverageRadius(craft.State), Is.EqualTo(6));
            Assert.That(pieces.Any(piece => piece.State.Definition.Id == "art-observer"), Is.True);
            Assert.That(pieces.Any(piece => piece.State.Definition.Id == "vtol-transport-test"), Is.True);
            Object.FindAnyObjectByType<BattlefieldView>().SelectUnit(craft, 2);
            Canvas.ForceUpdateCanvases();
            var identity = GameObject.Find("Unit identity");
            var title = identity.GetComponentInChildren<TMP_Text>();
            Assert.That(title.textInfo.lineCount, Is.EqualTo(1));
            Assert.That(title.preferredWidth, Is.LessThanOrEqualTo(title.rectTransform.rect.width + 0.01f));
            Assert.That(identity.GetComponent<HudHint>().Explanation, Does.Contain(craft.State.Definition.DisplayName));

            Click("Menu");
            Click("Mixed ground scenario");
            yield return null;
            Assert.That(Object.FindObjectsByType<UnitPiece>().Any(piece => piece.State.Definition.Id == "vtol-support-test"), Is.True);
            Assert.That(Object.FindObjectsByType<UnitPiece>().Any(piece => piece.State.Definition.Id == "vtol-artillery-test"), Is.False);
        }

        private static void ClickTarget(BattlefieldView view, UnitPiece target, float time)
        {
            var point = Camera.main.WorldToScreenPoint(target.FocusPoint);
            view.PressBoard(point, 1, time);
        }

        private static string Readout() => GameObject.Find("Electronic readout").GetComponent<TMP_Text>().text;
        private static void Click(string name) => GameObject.Find(name).GetComponent<Button>().onClick.Invoke();
    }
}
