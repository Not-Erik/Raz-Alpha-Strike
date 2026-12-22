using TMPro;
using System.Collections;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using UnityEngine.UI;

namespace AlphaStrike.Battlefield
{
    public sealed class ActingSelectionTests
    {
        [UnityTest]
        public IEnumerator ActingSelectionAndKeyboardConfirmationNeverReuseStalePlans()
        {
            yield return SceneManager.LoadSceneAsync("Battlefield");
            var view = Object.FindAnyObjectByType<BattlefieldView>();
            view.Animation.Speed = PlaybackSpeed.Instant;
            var allied = GameObject.Find("Allied Atlas").GetComponent<UnitPiece>();
            Assert.That(Pilot(), Is.EqualTo("Vale"));
            Assert.That(view.CycleActingUnit(), Is.True);
            Assert.That(Pilot(), Is.EqualTo("Reed"));
            Assert.That(view.CombatShortcut(false), Is.False);

            Vector2 alliedScreen = Camera.main.WorldToScreenPoint(allied.transform.position + Vector3.up * 0.52f);
            view.PressBoard(alliedScreen, 1, 5);
            Assert.That(Pilot(), Is.EqualTo("Vale"));
            var destination = allied.State.Position.Neighbor(HexDirection.North);
            view.Movement.Hover(destination, Vector2.zero, false);
            Assert.That(view.CombatShortcut(false), Is.False, "Hover cannot commit a route.");
            view.Movement.Press(destination, Vector2.zero, 1, false);
            Assert.That(view.CycleActingUnit(), Is.True);
            Assert.That(view.CombatShortcut(false), Is.False, "Switching discards the previous route.");
            Assert.That(view.CycleActingUnit(), Is.True);
            view.Movement.Press(destination, Vector2.zero, 1, false);
            Assert.That(view.CombatShortcut(false), Is.True);
            Assert.That(allied.State.Position, Is.EqualTo(destination));
            Assert.That(allied.State.Facing, Is.EqualTo(HexDirection.North));
            Assert.That(Pilot(), Is.EqualTo("Kestrel"));

            Assert.That(view.CombatShortcut(true), Is.True);
            Assert.That(Pilot(), Is.EqualTo("Reed"));
            Assert.That(view.CycleActingUnit(), Is.True);
            Assert.That(Pilot(), Is.EqualTo("Reed"), "Spent Allied Atlas is not cycled.");
            Assert.That(view.CombatShortcut(true), Is.True);
            Assert.That(Pilot(), Is.EqualTo("Quinn"));
            Assert.That(view.CombatShortcut(true), Is.True);
            Assert.That(Pilot(), Is.EqualTo("Vale"), "Combat starts with the initiative loser.");

            Assert.That(view.CycleTarget(), Is.True);
            Assert.That(view.CycleActingUnit(), Is.True);
            Assert.That(Pilot(), Is.EqualTo("Reed"));
            Assert.That(view.CombatShortcut(false), Is.False, "Switching attackers clears the target.");
            Assert.That(view.CycleActingUnit(), Is.True);
            Assert.That(view.CycleTarget(), Is.True);
            Assert.That(view.CombatShortcut(false), Is.True);
            Assert.That(Pilot(), Is.EqualTo("Reed"));
            Assert.That(view.CycleActingUnit(), Is.True);
            Assert.That(Pilot(), Is.EqualTo("Reed"), "Declared attacker is no longer cycled.");
        }

        [UnityTest]
        public IEnumerator SpaceUsesAimedFacingAndMouseReleaseCannotCommitAgain()
        {
            yield return SceneManager.LoadSceneAsync("Battlefield");
            var view = Object.FindAnyObjectByType<BattlefieldView>();
            view.Animation.Speed = PlaybackSpeed.Instant;
            var unit = GameObject.Find("Allied Atlas").GetComponent<UnitPiece>();
            var target = unit.State.Position.Neighbor(HexDirection.North);
            var center = view.transform.Find("Terrain/Hex 6,8").position;
            Vector2 press = Camera.main.WorldToScreenPoint(center);
            Vector2 aim = Camera.main.WorldToScreenPoint(center + new Vector3(1.5f, 0, -0.866f));
            Assert.That(view.Movement.Press(target, press, 1, false), Is.False);
            Assert.That(view.Movement.Press(target, press, 1, false), Is.True);
            view.Movement.Hover(null, aim, false);
            Assert.That(view.CombatShortcut(true), Is.False, "Skip cannot interrupt the facing gesture.");
            Assert.That(view.CombatShortcut(false), Is.True);
            Assert.That(unit.State.Facing, Is.EqualTo(HexDirection.SouthEast));
            Assert.That(unit.State.Position, Is.EqualTo(target));
            view.ReleaseBoard(aim, 1);
            Assert.That(Pilot(), Is.EqualTo("Kestrel"));
            Assert.That(view.Movement.Active, Is.True);
        }

        [UnityTest]
        public IEnumerator PhysicalShortcutsKeepMovementIntentSeparateFromCombatDeclaration()
        {
            yield return SceneManager.LoadSceneAsync("Battlefield");
            var view = Object.FindAnyObjectByType<BattlefieldView>();
            view.Animation.Speed = PlaybackSpeed.Normal;
            var ally = GameObject.Find("Allied Atlas").GetComponent<UnitPiece>();
            var enemy = GameObject.Find("Enemy Atlas").GetComponent<UnitPiece>();
            Assert.That(view.PhysicalShortcut(), Is.True);
            Assert.That(view.Movement.AttackIntent, Is.EqualTo(PhysicalAttackIntent.Charge));
            Assert.That(view.Hud.PressAction(6), Is.True);
            Assert.That(view.Movement.Mode, Is.EqualTo(MovementMode.Jump));
            Assert.That(view.PhysicalShortcut(), Is.True);
            Assert.That(view.Movement.AttackIntent, Is.EqualTo(PhysicalAttackIntent.None));
            Assert.That(view.Movement.Mode, Is.EqualTo(MovementMode.Jump));
            Assert.That(view.Hud.PressAction(6), Is.True);
            Assert.That(view.Hud.PressAction(1), Is.True);
            Assert.That(view.Movement.AttackIntent, Is.EqualTo(PhysicalAttackIntent.None));
            Assert.That(view.Hud.PressAction(5), Is.True);
            var chargeDestinations = new System.Collections.Generic.List<Hex>();
            view.Movement.Plan.CollectAttackDestinations(chargeDestinations);
            Assert.That(chargeDestinations, Is.Empty, "Enemy has not moved.");
            Assert.That(view.Hud.PressAction(1), Is.True);
            var destination = ally.State.Position.Neighbor(HexDirection.North);
            view.Movement.Hover(destination, Vector2.zero, false);
            AssertTeamTint(ally, 0.5f);
            view.Movement.Press(destination, Vector2.zero, 1, false);
            Assert.That(view.CombatShortcut(false), Is.True);
            Assert.That(ally.State.MovementAttackIntent, Is.EqualTo(PhysicalAttackIntent.None));
            Assert.That(view.Animation.Busy, Is.True);
            Assert.That(view.PhysicalShortcut(), Is.False);
            yield return new WaitUntil(() => !view.Animation.Busy);
            yield return null;

            destination = Hex.FromOffset(10, 10);
            view.Movement.Hover(destination, Vector2.zero, false);
            AssertTeamTint(enemy, 0.5f);
            view.Movement.Press(destination, Vector2.zero, 1, false);
            Assert.That(view.CombatShortcut(false), Is.True);
            Assert.That(view.Animation.Busy, Is.True);
            Assert.That(BasePaint(enemy.gameObject).r, Is.GreaterThan(BasePaint(enemy.gameObject).b));
            yield return new WaitUntil(() => !view.Animation.Busy);
            yield return null;
            Assert.That(view.CombatShortcut(true), Is.True);
            Assert.That(view.CombatShortcut(true), Is.True);
            Assert.That(view.PhysicalShortcut(), Is.False, "No adjacent enemy in arc.");
            Assert.That(view.CycleTarget(), Is.True);
            Assert.That(view.CombatShortcut(false), Is.True);
        }

        [UnityTest]
        public IEnumerator DfaDestinationAnimatesThenOneEnemyClickDeclares()
        {
            yield return SceneManager.LoadSceneAsync("Battlefield");
            var view = Object.FindAnyObjectByType<BattlefieldView>();
            var allied = GameObject.Find("Allied Atlas").GetComponent<UnitPiece>();
            var enemy = GameObject.Find("Enemy Atlas").GetComponent<UnitPiece>();
            var start = enemy.State.Position;
            Assert.That(view.CombatShortcut(true), Is.True);
            Assert.That(view.Hud.PressAction(6), Is.True);
            var destinations = new System.Collections.Generic.List<Hex>();
            view.Movement.Plan.CollectAttackDestinations(destinations);
            int approach = destinations.FindIndex(hex => view.Movement.Plan.PreviewAttack(allied.State, hex, out _));
            Assert.That(approach, Is.GreaterThanOrEqualTo(0));
            var endpoint = destinations[approach];
            Assert.That(view.Movement.PressContact(allied.State.Position), Is.False, "Occupied target hex.");
            var destination = Camera.main.WorldToScreenPoint(MovementOverlay.Position(
                BattlefieldMap.CreateFixture(MapSize.Small), endpoint, BattlefieldView.ElevationStep) + Vector3.up * 0.03f);
            view.PressBoard(destination, 1, 5);
            Assert.That(view.Movement.ContactPending, Is.True);
            Assert.That(view.Animation.Busy, Is.True);
            Assert.That(enemy.State.Position, Is.EqualTo(start));
            Assert.That(enemy.State.HasActed, Is.False);
            view.Animation.Tick(3);
            Assert.That(view.Movement.PreviewContact(allied.State), Is.True);
            Assert.That(view.CombatShortcut(false), Is.False, "Space must not confirm.");
            Assert.That(view.CombatShortcut(true), Is.False, "Skip must not spend a staged approach.");
            view.Movement.HoverContact(allied.State, allied.State.Position);
            Assert.That(view.Movement.ContactPreview.HasValue, Is.True);
            Assert.That(GameObject.Find("Attack preview"), Is.Null);
            var click = Camera.main.WorldToScreenPoint(allied.transform.position + Vector3.up * 0.4f);
            view.PressBoard(click, 1, 6);
            Assert.That(enemy.State.HasActed, Is.True);
            Assert.That(enemy.State.Position, Is.EqualTo(endpoint));
            Assert.That(enemy.State.MovementAttackIntent, Is.EqualTo(PhysicalAttackIntent.Dfa));
            Assert.That(view.Movement.ContactPending, Is.False);
        }

        private static Color BasePaint(GameObject unit)
        {
            var face = unit.transform.Find("Team base").GetComponent<Renderer>().sharedMaterials[1];
            var color = face.GetColor("_Tint");
            color.a = face.GetFloat("_Opacity");
            return color;
        }

        private static void AssertTeamTint(UnitPiece piece, float alpha)
        {
            var visible = BasePaint(piece.gameObject);
            Color expected = piece.State.Team == Team.Allied ? new Color32(0x30, 0x5B, 0x91, 255) :
                new Color32(0x80, 0x2E, 0x35, 255);
            Assert.That(visible.r, Is.EqualTo(expected.r).Within(0.001f));
            Assert.That(visible.g, Is.EqualTo(expected.g).Within(0.001f));
            Assert.That(visible.b, Is.EqualTo(expected.b).Within(0.001f));
            var ghost = BasePaint(GameObject.Find("Destination preview"));
            Assert.That(ghost.r, Is.EqualTo(visible.r).Within(0.001f));
            Assert.That(ghost.g, Is.EqualTo(visible.g).Within(0.001f));
            Assert.That(ghost.b, Is.EqualTo(visible.b).Within(0.001f));
            Assert.That(ghost.a, Is.EqualTo(alpha).Within(0.001f));
        }

        private static string Pilot() => GameObject.Find("Pilot name").GetComponent<TMP_Text>().text;
    }
}
