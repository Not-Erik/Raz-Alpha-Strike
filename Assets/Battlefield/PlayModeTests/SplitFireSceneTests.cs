using System.Collections;
using System.Linq;
using NUnit.Framework;
using TMPro;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using UnityEngine.UI;

namespace AlphaStrike.Battlefield
{
    public sealed class SplitFireSceneTests
    {
        [UnityTest]
        public IEnumerator MarFixtureEditsTwoTargetsAndDeclaresOnce()
        {
            yield return SceneManager.LoadSceneAsync("Battlefield");
            MainMenuTestNavigation.Open();
            Click("Scenarios");
            MainMenuTestNavigation.FilterScenario("MAR split-fire scenario");
            Click("MAR split-fire scenario");
            yield return null;
            var view = Object.FindAnyObjectByType<BattlefieldView>();
            view.Animation.Speed = PlaybackSpeed.Instant;
            var phase = GameObject.Find("Turn and phase").GetComponent<TMP_Text>();
            for (int i = 0; i < 4 && phase.text.Contains("Movement"); i++)
                Assert.That(view.CombatShortcut(true), Is.True);
            var attacker = Find("MAR-TST-1");
            if (phase.text.Contains("Enemy"))
                for (int i = 0; i < 3 && phase.text.Contains("Enemy"); i++)
                    Assert.That(view.CombatShortcut(true), Is.True);
            view.SelectUnit(attacker, 1);
            yield return null;
            Click("Toggle special actions");
            Click("Multi-target");
            Assert.That(view.CombatShortcut(false), Is.False);
            Pick(view, "MAR-NEAR");
            Assert.That(view.CombatShortcut(false), Is.False, "The second target is required.");
            Pick(view, "MAR-MID");
            Assert.That(CountLabel("Primary allocated damage"), Does.EndWith("2"));
            Assert.That(CountLabel("Secondary allocated damage"), Does.EndWith("1"));
            Click("Primary allocate less");
            Click("Secondary allocate more");
            Assert.That(CountLabel("Primary allocated damage"), Does.EndWith("1"));
            Assert.That(CountLabel("Secondary allocated damage"), Does.EndWith("2"));
            Pick(view, "MAR-LONG");
            Assert.That(CountLabel("Attack target"), Is.EqualTo("MAR-MID"), "A third target cannot replace a declared target.");
            Assert.That(view.HandleTab(), Is.True);
            Assert.That(CountLabel("Attack target"), Is.EqualTo("MAR-NEAR"));
            Assert.That(Rim("MAR-NEAR"), Is.True);
            Assert.That(Rim("MAR-MID"), Is.True);
            Click("Secondary remove target");
            Assert.That(Rim("MAR-MID"), Is.False);
            Assert.That(view.CombatShortcut(false), Is.False);
            Click("Multi-target");
            Assert.That(GameObject.Find("Split-fire declaration"), Is.Null);
            Assert.That(CountLabel("Attack target"), Is.EqualTo("MAR-NEAR"), "Disabling returns to single-targeting.");
            Click("Multi-target");
            Pick(view, "MAR-MID");
            Assert.That(view.Hud.PressAction(1), Is.True);
            Assert.That(GameObject.Find("Split-fire declaration"), Is.Null);
            Assert.That(view.CombatShortcut(false), Is.False, "A second confirm cannot spend the prior activation.");
            Click("Menu");
            Click("Log");
            var entries = Object.FindObjectsByType<TMP_Text>(FindObjectsSortMode.None);
            Assert.That(entries.Any(label => label.text.Contains("splits fire") && label.text.Contains("MAR-NEAR") &&
                label.text.Contains("MAR-MID")), Is.True);
        }

        [UnityTest]
        public IEnumerator MixedReviewExposesBattleOptionsAndSupportSetup()
        {
            yield return SceneManager.LoadSceneAsync("Battlefield");
            Click("Menu");
            Click("Settings");
            Click("Gameplay");
            foreach (string option in new[] { "Resolution method", "Alternate ammunition", "Special pilot abilities",
                "Battlefield support", "Expanded ground ranges", "Detailed combat log" })
                Assert.That(GameObject.Find(option)?.GetComponent<HudHint>()?.Explanation, Is.Not.Empty, option);
            MainMenuTestNavigation.Open();
            Click("Scenarios");
            MainMenuTestNavigation.FilterScenario("Mixed HUD review scenario");
            Click("Mixed HUD review scenario");
            yield return null;
            Assert.That(GameObject.Find("BSP Buy Light Strike"), Is.Not.Null);
            Click("BSP Ready");
            Click("BSP Ready");
            yield return null;
            var pieces = Object.FindObjectsByType<UnitPiece>();
            Assert.That(pieces.Select(piece => piece.State.Definition.Profile.Kind).Distinct().Count(), Is.GreaterThanOrEqualTo(5));
            Assert.That(GameObject.Find("Selected unit"), Is.Not.Null);
            Assert.That(GameObject.Find("Multi-target"), Is.Null, "Standard remains the default in review.");

            var view = Object.FindAnyObjectByType<BattlefieldView>();
            var amphibious = Find("UI-AMP");
            if (CountLabel("Turn and phase").Contains("Enemy")) Assert.That(view.CombatShortcut(true), Is.True);
            view.SelectUnit(amphibious, 1);
            var plan = view.Movement.Plan;
            Assert.That(plan, Is.Not.Null);
            Assert.That(plan.LockWaypoint(Hex.FromOffset(6, 5)), Is.True);
            Assert.That(plan.LockedCost, Is.EqualTo(4));
            Assert.That(plan.LockDestination(), Is.True);
            Assert.That(plan.Confirm(amphibious.State.Facing), Is.True);
            Assert.That(amphibious.State.Position, Is.EqualTo(Hex.FromOffset(6, 5)));
        }

        [UnityTest]
        public IEnumerator ReactionFixturePausesCombatAndInterceptsFromTheHud()
        {
            yield return SceneManager.LoadSceneAsync("Battlefield");
            MainMenuTestNavigation.Open();
            Click("Scenarios");
            MainMenuTestNavigation.FilterScenario("Combat reactions");
            Click("Combat reactions");
            yield return null;
            var view = Object.FindAnyObjectByType<BattlefieldView>();
            view.Animation.Speed = PlaybackSpeed.Instant;
            for (int i = 0; i < 8 && (CountLabel("Turn and phase").Contains("Movement") ||
                CountLabel("Turn and phase").Contains("Enemy")); i++)
                Assert.That(view.CombatShortcut(true), Is.True);
            view.SelectUnit(Find("LRM-RX"), 1);
            Assert.That(view.Hud.PressAction(1), Is.True);
            Pick(view, "PNT-RX");
            Assert.That(view.CombatShortcut(false), Is.True);
            Click("Phase action");
            yield return null;
            Assert.That(CountLabel("Reaction title"), Is.EqualTo("Point defense"));
            Assert.That(view.CombatShortcut(false), Is.False);
            Click("Spend two PNT");
            yield return null;
            Assert.That(GameObject.Find("Combat reaction"), Is.Null);
        }

        private static UnitPiece Find(string variant) => Object.FindObjectsByType<UnitPiece>(FindObjectsSortMode.None)
            .Single(piece => piece.State.Definition.Profile.Variant == variant);
        private static string CountLabel(string name) => GameObject.Find(name).GetComponent<TMP_Text>().text;
        private static bool Rim(string variant) => Find(variant).transform.Find("Selection rim").GetComponent<MeshRenderer>().enabled;
        private static void Click(string name)
        {
            var button = GameObject.Find(name)?.GetComponent<Button>();
            Assert.That(button, Is.Not.Null, name);
            Assert.That(button.interactable, Is.True, name);
            button.onClick.Invoke();
        }

        private static void Pick(BattlefieldView view, string variant)
        {
            var piece = Find(variant);
            view.PressBoard(Camera.main.WorldToScreenPoint(piece.transform.position + Vector3.up * 0.35f), 1, 2);
        }
    }
}
