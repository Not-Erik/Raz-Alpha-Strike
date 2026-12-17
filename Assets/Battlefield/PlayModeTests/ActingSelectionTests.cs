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
            Assert.That(view.Movement.SelectContact(enemy.State), Is.False, "Enemy has not moved.");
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
        public IEnumerator DfaSecondClickQueuesAReachableMovedEnemyOnce()
        {
            yield return SceneManager.LoadSceneAsync("Battlefield");
            var view = Object.FindAnyObjectByType<BattlefieldView>();
            view.Animation.Speed = PlaybackSpeed.Instant;
            var allied = GameObject.Find("Allied Atlas").GetComponent<UnitPiece>();
            var enemy = GameObject.Find("Enemy Atlas").GetComponent<UnitPiece>();
            Assert.That(view.CombatShortcut(true), Is.True, "Allied completes movement.");
            Assert.That(view.Hud.PressAction(6), Is.True);
            yield return null;
            var charge = GameObject.Find("Action Charge").transform.Find("Icon").GetComponent<RawImage>();
            var dfa = GameObject.Find("Action Dfa").transform.Find("Icon").GetComponent<RawImage>();
            Assert.That(charge.texture.name, Is.EqualTo("charge"));
            Assert.That(dfa.texture, Is.SameAs(charge.texture));
            Assert.That(dfa.rectTransform.localEulerAngles.z, Is.EqualTo(270).Within(0.01f));
            Assert.That(view.Movement.Plan.PreviewAttack(allied.State, out var preview), Is.True);
            view.Movement.HoverContact(allied.State, allied.State.Position);
            Assert.That(view.CombatShortcut(false), Is.False, "Hover cannot confirm contact.");
            Assert.That(view.Movement.ContactPreview.HasValue, Is.True);
            Assert.That(GameObject.Find("Action hint"), Is.Null);
            view.Hud.ShowPhysicalShot(allied.State.Definition.Profile.Variant, view.Movement.ContactPreview.Value, false);
            view.Hud.ShowFloatingAttack(new Vector3(Screen.width - 55, 45, 1), "83.3% · 4 DMG");
            var detail = (RectTransform)GameObject.Find("Attack preview").transform;
            var floating = (RectTransform)GameObject.Find("Floating attack preview").transform;
            var floatingCenter = RectTransformUtility.WorldToScreenPoint(null, floating.TransformPoint(floating.rect.center));
            Assert.That(RectTransformUtility.RectangleContainsScreenPoint(detail, floatingCenter), Is.False);
            view.Hud.ShowFloatingAttack(default, null);
            Vector2 click = Camera.main.WorldToScreenPoint(allied.transform.position + Vector3.up * 0.4f);
            view.PressBoard(click, 1, 5);
            Assert.That(view.Movement.ContactTarget, Is.EqualTo(allied.State));
            Assert.That(view.CombatShortcut(false), Is.False, "Target alone cannot confirm.");
            Assert.That(view.Movement.PressContact(allied.State.Position), Is.False, "Occupied target hex.");
            Assert.That(view.Movement.PressContact(preview.Destination), Is.True);
            var unmovedAlly = GameObject.Find("Allied Atlas 2").GetComponent<UnitPiece>();
            Assert.That(view.Movement.SelectContact(unmovedAlly.State), Is.False);
            Assert.That(view.Movement.Plan.AttackTarget, Is.EqualTo(allied.State), "An ineligible switch preserves the locked approach.");
            Assert.That(view.Hud.PressAction(6), Is.True, "Deselect before confirmation.");
            Assert.That(view.Movement.ContactTarget, Is.Null);
            Assert.That(view.Movement.Plan.Destination, Is.EqualTo(preview.Destination));
            Assert.That(view.Hud.PressAction(6), Is.True);
            Assert.That(view.Movement.SelectContact(allied.State), Is.True);
            Assert.That(view.Movement.PressContact(preview.Destination), Is.True);
            Assert.That(enemy.State.HasActed, Is.False);
            view.Movement.Undo();
            Assert.That(view.Movement.ContactTarget, Is.EqualTo(allied.State));
            Assert.That(view.Movement.Plan.AttackTarget, Is.Null);
            Assert.That(view.Movement.PressContact(preview.Destination), Is.True);
            Assert.That(view.Movement.PressContact(preview.Destination), Is.True);
            Assert.That(enemy.State.HasActed, Is.True);
            Assert.That(view.CombatShortcut(false), Is.False, "The next activation cannot repeat the declaration.");
            Assert.That(enemy.State.Position, Is.EqualTo(preview.Destination));
            Assert.That(enemy.State.Facing, Is.EqualTo(preview.Facing));
            Assert.That(enemy.State.MovementAttackIntent, Is.EqualTo(PhysicalAttackIntent.Dfa));
            Assert.That(allied.State.Readout.Armor, Is.EqualTo(4));
            Assert.That(view.CombatShortcut(true), Is.True);
            Assert.That(view.CombatShortcut(true), Is.True);
            Assert.That(view.PhysicalShortcut(), Is.True);
            Vector2 meleeClick = Camera.main.WorldToScreenPoint(enemy.transform.position + Vector3.up * 0.4f);
            view.PressBoard(meleeClick, 1, 6);
            Assert.That(Pilot(), Is.EqualTo("Vale"), "First click selects the Melee target.");
            view.PressBoard(meleeClick, 1, 6.1f);
            Assert.That(Pilot(), Is.EqualTo("Reed"), "Second click declares and advances selection.");
            Assert.That(view.CombatShortcut(false), Is.False);
        }

        [UnityTest]
        public IEnumerator DfaCanSwitchBetweenTwoMovedTargetsAfterAnApproachIsLocked()
        {
            yield return SceneManager.LoadSceneAsync("Battlefield");
            var view = Object.FindAnyObjectByType<BattlefieldView>();
            view.Animation.Speed = PlaybackSpeed.Instant;
            var first = GameObject.Find("Allied Atlas").GetComponent<UnitPiece>();
            var second = GameObject.Find("Allied Atlas 2").GetComponent<UnitPiece>();
            var attacker = GameObject.Find("Enemy Atlas 5").GetComponent<UnitPiece>();
            Assert.That(view.Hud.PressAction(3), Is.True);
            var landing = Hex.FromOffset(10, 7);
            Assert.That(view.Movement.Plan.IsReachable(landing), Is.True);
            view.Movement.Press(landing, default, 1, false);
            Assert.That(view.CombatShortcut(false), Is.True);
            Assert.That(view.CombatShortcut(true), Is.True, "First enemy holds.");
            Assert.That(view.CombatShortcut(true), Is.True, "Second ally holds.");
            Assert.That(view.Movement.Plan.Unit, Is.EqualTo(attacker.State));
            Assert.That(view.Hud.PressAction(6), Is.True);
            Assert.That(view.Movement.SelectContact(first.State), Is.True);
            Assert.That(view.Movement.Plan.PreviewAttack(first.State, out var firstApproach), Is.True);
            Assert.That(view.Movement.PressContact(firstApproach.Destination), Is.True);

            Assert.That(view.HandleTab(), Is.True);
            Assert.That(view.Movement.ContactTarget, Is.EqualTo(second.State));
            Assert.That(view.Movement.Plan.AttackTarget, Is.Null);
            Assert.That(view.Movement.Plan.PreviewAttack(second.State, out var secondApproach), Is.True);
            Assert.That(view.Movement.PressContact(secondApproach.Destination), Is.True);

            var click = Camera.main.WorldToScreenPoint(first.transform.position + Vector3.up * 0.4f);
            view.PressBoard(click, 1, 5);
            Assert.That(view.Movement.ContactTarget, Is.EqualTo(first.State));
            Assert.That(view.Movement.Plan.AttackTarget, Is.Null);
            Assert.That(attacker.State.HasActed, Is.False);
        }

        private static Color BasePaint(GameObject unit) =>
            unit.transform.Find("Team base").GetComponent<Renderer>().sharedMaterial.GetColor("_BaseColor");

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

        private static string Pilot() => GameObject.Find("Pilot name").GetComponent<Text>().text;
    }
}
