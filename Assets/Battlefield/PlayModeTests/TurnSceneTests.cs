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
    public sealed class TurnSceneTests
    {
        [UnityTest]
        public IEnumerator AutomaticInitiativeAndManualOppositionAdvanceTwoTurns()
        {
            yield return SceneManager.LoadSceneAsync("Battlefield");
            var view = Object.FindAnyObjectByType<BattlefieldView>();
            var allied = GameObject.Find("Allied Atlas").GetComponent<UnitPiece>();
            var alliedWing = GameObject.Find("Allied Atlas 2").GetComponent<UnitPiece>();
            var enemy = GameObject.Find("Enemy Atlas").GetComponent<UnitPiece>();
            var enemyWing = GameObject.Find("Enemy Atlas 5").GetComponent<UnitPiece>();
            var button = Object.FindObjectsByType<Button>(FindObjectsInactive.Include).Single(b => b.name == "Phase action");
            view.SelectUnit(enemy, 1);
            Assert.That(view.Movement.Active, Is.False);
            Assert.That(button.gameObject.activeSelf, Is.True);
            Assert.That(button.interactable, Is.True);
            button.onClick.Invoke();
            Assert.That(allied.State.HasActed, Is.True);
            Assert.That(alliedWing.State.HasActed || enemy.State.HasActed || enemyWing.State.HasActed, Is.False);
            view.SelectUnit(enemy, 2);
            Assert.That(view.CombatShortcut(true), Is.True);
            Assert.That(enemy.State.HasActed && alliedWing.State.HasActed, Is.True);
            Assert.That(enemyWing.State.HasActed, Is.False);
            button.onClick.Invoke();
            Assert.That(enemyWing.State.HasActed, Is.True);
            Assert.That(GameObject.Find("Turn and phase").GetComponent<TMP_Text>().text, Does.Contain("Combat"));
            for (int i = 0; i < 4; i++) Assert.That(view.CombatShortcut(true), Is.True);
            Assert.That(GameObject.Find("Turn and phase").GetComponent<TMP_Text>().text, Does.Contain("Turn 1 / End"));
            button.onClick.Invoke();
            Assert.That(GameObject.Find("Turn and phase").GetComponent<TMP_Text>().text, Does.Contain("Turn 2 / Movement"));
            Assert.That(enemy.State.HasActed || allied.State.HasActed, Is.False);
        }

        [UnityTest]
        public IEnumerator FollowupScenarioExercisesRoadShoreAndEndControls()
        {
            yield return SceneManager.LoadSceneAsync("Battlefield");
            MainMenuTestNavigation.Open();
            Click("Scenarios");
            MainMenuTestNavigation.FilterScenario("Pavement, heat, stealth and UMU");
            Click("Pavement, heat, stealth and UMU");
            yield return null;
            var view = Object.FindAnyObjectByType<BattlefieldView>();
            view.Animation.Speed = PlaybackSpeed.Instant;
            var phase = GameObject.Find("Turn and phase").GetComponent<TMP_Text>();
            var units = Object.FindObjectsByType<UnitPiece>();
            var road = units.Single(piece => piece.State.Definition.Id == "road-test");
            var squad = units.Single(piece => piece.State.Definition.Id == "swim-test");
            var mech = units.Single(piece => piece.State.Definition.Id == "stealth-test");

            if (phase.text.Contains("Enemy")) Assert.That(view.CombatShortcut(true), Is.True);
            view.SelectUnit(road, 1);
            Lock(view, Hex.FromOffset(3, 9));
            Assert.That(view.Movement.Plan.LockedCost, Is.EqualTo(10));
            Assert.That(view.CombatShortcut(false), Is.True);
            if (phase.text.Contains("Enemy")) Assert.That(view.CombatShortcut(true), Is.True);
            view.SelectUnit(squad, 2);
            Lock(view, Hex.FromOffset(8, 4));
            Assert.That(view.CombatShortcut(false), Is.True);
            for (int i = 0; i < 8 && !phase.text.Contains("End"); i++) Assert.That(view.CombatShortcut(true), Is.True);
            Assert.That(phase.text, Does.Contain("End"));
            view.SelectUnit(mech, 3);
            yield return null;
            Click("Toggle stealth");
            Assert.That(mech.State.StealthActive, Is.False);
            Click("Deliberate overheat");
            Assert.That(mech.State.Readout.Heat, Is.EqualTo(HeatStage.One));
            Click("Phase action");
            Assert.That(phase.text, Does.Contain("Turn 2 / Movement"));

            if (phase.text.Contains("Enemy")) Assert.That(view.CombatShortcut(true), Is.True);
            view.SelectUnit(squad, 4);
            yield return null;
            Click("Action Swim");
            Assert.That(view.Movement.Plan.IsSwimming, Is.True);
            var target = Hex.FromOffset(9, 4);
            Assert.That(view.Movement.Plan.ChooseDestinationElevation(target, -2), Is.True);
            Lock(view, target);
            Assert.That(view.Movement.Plan.LockedCost, Is.EqualTo(6));
            Click("Action Elevation");
            Assert.That(view.Movement.Plan.DestinationSwimDepth, Is.EqualTo(1));
            Assert.That(view.Movement.Plan.LockedCost, Is.EqualTo(4));
            Assert.That(view.CombatShortcut(false), Is.True);
            Assert.That(squad.State.SubmergedLevel, Is.EqualTo(-1));
            Assert.That(squad.State.Airborne, Is.False);
        }

        [UnityTest]
        public IEnumerator ComplianceFixtureOffersCommandBeforeInitiativeAndPreviewsMandatoryRetreat()
        {
            yield return SceneManager.LoadSceneAsync("Battlefield");
            MainMenuTestNavigation.Open();
            Click("Scenarios");
            MainMenuTestNavigation.FilterScenario("Terrain, retreat and command");
            Click("Terrain, retreat and command");
            yield return null;

            var phase = GameObject.Find("Turn and phase").GetComponent<TMP_Text>();
            Assert.That(phase.text, Does.Contain("Initiative"));
            Assert.That(GameObject.Find("Reaction title").GetComponent<TMP_Text>().text, Is.EqualTo("Berserkers"));
            Click("Use reaction");
            if (GameObject.Find("Reaction title")?.GetComponent<TMP_Text>().text == "Tactical Genius") Click("Decline reaction");
            Assert.That(phase.text, Does.Contain("Movement"));

            var view = Object.FindAnyObjectByType<BattlefieldView>();
            view.Animation.Speed = PlaybackSpeed.Instant;
            for (int i = 0; i < 3 && phase.text.Contains("Enemy"); i++)
                Assert.That(view.CombatShortcut(true), Is.True);
            var unit = GameObject.Find("Allied Crippled Retreat Test 90").GetComponent<UnitPiece>();
            view.SelectUnit(unit, 1);
            Assert.That(unit.State.Withdrawing, Is.True);
            Assert.That(view.Movement.Plan.WaypointCount, Is.GreaterThan(0));
            Assert.That(view.Movement.Plan.Destination.ToOffset().Row, Is.LessThan(unit.State.Position.ToOffset().Row));
            Assert.That(view.CombatShortcut(false), Is.True);
            Assert.That(unit.State.HasActed, Is.True);
        }

        private static void Lock(BattlefieldView view, Hex hex)
        {
            Assert.That(view.Movement.Plan, Is.Not.Null);
            Assert.That(view.Movement.Plan.IsReachable(hex), Is.True);
            view.Movement.Press(hex, Vector2.zero, 1, false);
            Assert.That(view.Movement.Plan.Destination, Is.EqualTo(hex));
        }

        private static void Click(string name)
        {
            var button = GameObject.Find(name)?.GetComponent<Button>();
            Assert.That(button, Is.Not.Null, name);
            Assert.That(button.interactable, Is.True, name);
            button.onClick.Invoke();
        }
    }
}
