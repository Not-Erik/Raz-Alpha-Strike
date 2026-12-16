using System.Collections;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;

namespace AlphaStrike.Battlefield
{
    public sealed class MovementPlaybackTests
    {
        [UnityTest]
        public IEnumerator SprintCommitsBeforePlaybackAndBlocksConflictingInput()
        {
            yield return SceneManager.LoadSceneAsync("Battlefield");
            var view = Object.FindAnyObjectByType<BattlefieldView>();
            var unit = GameObject.Find("Allied Atlas").GetComponent<UnitPiece>();
            view.Animation.Speed = PlaybackSpeed.Normal;
            view.SelectUnit(unit, 1);
            Assert.That(view.Hud.PressAction(3), Is.False);
            Assert.That(view.Hud.PressAction(2), Is.True);
            var original = unit.transform.localPosition;
            var target = unit.State.Position.Neighbor(HexDirection.North);
            Commit(view, target);
            Assert.That(unit.State.Position, Is.EqualTo(target));
            Assert.That(unit.State.Movement, Is.EqualTo(MovementMode.Sprint));
            Assert.That(unit.transform.localPosition, Is.EqualTo(original));
            Assert.That(view.Animation.Duration, Is.EqualTo(0.10f).Within(0.001f));
            Assert.That(view.PressBoard(Vector2.zero, 1, 2), Is.False);
            Assert.That(view.Hud.PressAction(4), Is.False);
            view.Animation.Tick(0.05f);
            Assert.That(unit.transform.localPosition, Is.Not.EqualTo(original));
            Assert.That(view.Animation.Busy, Is.True);
            view.Animation.Tick(0.07f);
            Assert.That(view.Animation.Busy, Is.False);
            Assert.That(unit.transform.localRotation.eulerAngles.y, Is.EqualTo(0).Within(0.01));
        }

        [UnityTest]
        public IEnumerator JumpArcAndInstantFacingKeepTheBaseOnTheUnitRoot()
        {
            yield return SceneManager.LoadSceneAsync("Battlefield");
            var view = Object.FindAnyObjectByType<BattlefieldView>();
            foreach (string name in new[] { "Allied Atlas", "Enemy Atlas" })
            {
                view.SelectUnit(GameObject.Find(name).GetComponent<UnitPiece>(), 1);
                Assert.That(view.Hud.PressAction(4), Is.True);
            }
            var unit = GameObject.Find("Allied Atlas 2").GetComponent<UnitPiece>();
            view.Animation.Speed = PlaybackSpeed.Double;
            view.SelectUnit(unit, 2);
            Assert.That(view.Hud.PressAction(3), Is.True);
            var target = Hex.FromOffset(13, 8);
            view.Movement.Hover(target, Vector2.zero, false);
            Assert.That(GameObject.Find("Preview route").GetComponent<MeshFilter>().sharedMesh.vertexCount, Is.GreaterThan(0));
            var parent = unit.transform.Find("Team base").parent;
            Commit(view, target);
            Assert.That(unit.State.Position, Is.EqualTo(target));
            Assert.That(unit.State.Movement, Is.EqualTo(MovementMode.Jump));
            Assert.That(view.Animation.Duration, Is.EqualTo(0.5f).Within(0.001f));
            view.Animation.Tick(0.12f);
            Assert.That(unit.transform.localPosition.y, Is.GreaterThan(BattlefieldView.ElevationStep * 2));
            Assert.That(parent, Is.SameAs(unit.transform));
            view.Animation.Tick(0.15f);
            Assert.That(view.Animation.Busy, Is.False);
            Assert.That(unit.transform.localPosition.y, Is.EqualTo(BattlefieldView.ElevationStep).Within(0.001f));

            var map = BattlefieldMap.CreateFixture(MapSize.Small);
            var animation = new MovementAnimation { Speed = PlaybackSpeed.Instant };
            unit.transform.localRotation = Quaternion.Euler(0, 30, 0);
            animation.Start(unit, new[] { target }, map, BattlefieldView.ElevationStep, MovementMode.Standstill);
            Assert.That(animation.Duration, Is.EqualTo(0.15f));
            Assert.That(animation.Busy, Is.False);
            Assert.That(Quaternion.Angle(unit.transform.localRotation, Quaternion.Euler(0, (int)unit.State.Facing * 60, 0)),
                Is.LessThan(0.1));
        }

        [UnityTest]
        public IEnumerator GroundPlaybackTurnsAtSuccessiveSegments()
        {
            yield return SceneManager.LoadSceneAsync("Battlefield");
            var view = Object.FindAnyObjectByType<BattlefieldView>();
            var unit = GameObject.Find("Allied Atlas").GetComponent<UnitPiece>();
            view.Animation.Speed = PlaybackSpeed.Normal;
            view.SelectUnit(unit, 2);
            var first = unit.State.Position.Neighbor(HexDirection.North);
            var second = first.Neighbor(HexDirection.NorthEast);
            view.Movement.Press(first, Vector2.zero, 1, false);
            Commit(view, second);
            Assert.That(unit.State.Facing, Is.EqualTo(HexDirection.NorthEast));
            Assert.That(view.Animation.Duration, Is.EqualTo(0.30f).Within(0.001f));
            view.Animation.Tick(0.15f);
            Assert.That(Mathf.Abs(Mathf.DeltaAngle(unit.transform.localEulerAngles.y, 0)), Is.LessThan(0.1f));
            view.Animation.Tick(0.075f);
            Assert.That(Mathf.Abs(Mathf.DeltaAngle(unit.transform.localEulerAngles.y, 60)), Is.LessThan(0.1f));
            view.Animation.Tick(0.12f);
            Assert.That(view.Animation.Busy, Is.False);
        }

        private static void Commit(BattlefieldView view, Hex target)
        {
            Assert.That(view.Movement.Press(target, Vector2.zero, 1, false), Is.False);
            Assert.That(view.Movement.Press(target, Vector2.zero, 1, false), Is.True);
            view.Movement.Release(1, false);
        }
    }
}
