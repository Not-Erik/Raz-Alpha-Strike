using TMPro;
using System.Collections;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using UnityEngine.UI;

namespace AlphaStrike.Battlefield
{
    public sealed class MovementPlayModeTests
    {
        [UnityTest]
        public IEnumerator MovementInteractionCommitsOnlyOnCapturedRelease()
        {
            yield return SceneManager.LoadSceneAsync("Battlefield");
            var view = Object.FindAnyObjectByType<BattlefieldView>();
            view.Animation.Speed = PlaybackSpeed.Instant;
            var piece = GameObject.Find("Allied Atlas").GetComponent<UnitPiece>();
            var start = piece.State.Position;
            var next = start.Neighbor(HexDirection.North);
            var oldPosition = piece.transform.position;
            view.SelectUnit(piece, Time.unscaledTime);
            var movement = view.Movement;
            Assert.That(movement.Active, Is.True);
            Assert.That(piece.State.Definition.GroundMove, Is.EqualTo(12));
            var reach = GameObject.Find("Reachable tiles").GetComponent<MeshFilter>().sharedMesh;
            // Each reachable hex contributes 7 fill, 24 edge and 12 center-mark vertices.
            Assert.That(reach.vertexCount, Is.EqualTo(95 * 43));
            Assert.That(reach.colors32[0].a, Is.EqualTo(38));
            movement.Hover(next, Vector2.zero, false);
            Assert.That(GameObject.Find("Preview route").GetComponent<MeshFilter>().sharedMesh.vertexCount, Is.GreaterThan(0));
            var ghost = GameObject.Find("Destination preview");
            Assert.That(ghost, Is.Not.Null);
            Assert.That(ghost.GetComponentInChildren<MeshRenderer>().sharedMaterial.GetColor("_BaseColor").a, Is.EqualTo(0.5f));
            Assert.That(ghost.GetComponentInChildren<Collider>(), Is.Null);

            Vector2 press = Camera.main.WorldToScreenPoint(ghost.transform.position);
            Assert.That(movement.Press(next, press, 1, false), Is.False);
            movement.Release(1, false);
            Assert.That(piece.State.Position, Is.EqualTo(start));
            Assert.That(GameObject.Find("Locked route").GetComponent<MeshFilter>().sharedMesh.vertexCount, Is.GreaterThan(0));
            Assert.That(movement.Press(next, press, 1, false), Is.True);
            Assert.That(GameObject.Find("Movement actions"), Is.Null);
            view.ReadRightGesture(press, Vector2.zero, true, true, false, false, true, 1, out _);
            view.ReadRightGesture(press, Vector2.zero, false, false, true, false, true, 1.1f, out _);
            movement.Release(1, false);
            Assert.That(piece.State.Position, Is.EqualTo(start));
            Assert.That(piece.transform.position, Is.EqualTo(oldPosition));
            Assert.That(movement.Press(next, press, 1, false), Is.True);
            movement.Hover(null, press + Vector2.right * 3, false);
            Assert.That(Mathf.DeltaAngle(0, ghost.transform.eulerAngles.y), Is.EqualTo(0).Within(0.001));
            var plane = ghost.transform.position;
            var east = Camera.main.WorldToScreenPoint(plane + Vector3.right + Vector3.forward * 0.5f);
            movement.Hover(null, east, false);
            movement.Release(2, false);
            Assert.That(piece.State.Position, Is.EqualTo(start));
            movement.Release(1, false);
            Assert.That(piece.State.Position, Is.EqualTo(next));
            Assert.That(piece.State.Facing, Is.EqualTo(HexDirection.NorthEast));
            Assert.That(piece.transform.position, Is.Not.EqualTo(oldPosition));
            Assert.That(movement.Active, Is.True);
            Assert.That(GameObject.Find("Pilot name").GetComponent<TMP_Text>().text, Is.EqualTo("Kestrel"));
        }

        [UnityTest]
        public IEnumerator PreviewAndNoDragReleaseUseTheLastWaypointSegment()
        {
            yield return SceneManager.LoadSceneAsync("Battlefield");
            var view = Object.FindAnyObjectByType<BattlefieldView>();
            view.Animation.Speed = PlaybackSpeed.Instant;
            var piece = GameObject.Find("Allied Atlas").GetComponent<UnitPiece>();
            view.SelectUnit(piece, Time.unscaledTime);
            var movement = view.Movement;
            var first = piece.State.Position.Neighbor(HexDirection.South);
            var last = first.Neighbor(HexDirection.SouthWest);
            movement.Hover(first, Vector2.zero, false);
            var ghost = GameObject.Find("Destination preview");
            Assert.That(Mathf.DeltaAngle(180, ghost.transform.eulerAngles.y), Is.EqualTo(0).Within(0.01));
            movement.Press(first, Vector2.zero, 1, false);
            movement.Hover(last, Vector2.zero, false);
            Assert.That(Mathf.DeltaAngle(240, ghost.transform.eulerAngles.y), Is.EqualTo(0).Within(0.01));
            movement.Press(last, Vector2.zero, 1, false);
            Assert.That(movement.Press(last, Vector2.zero, 1, false), Is.True);
            movement.Release(1, false);
            Assert.That(piece.State.Position, Is.EqualTo(last));
            Assert.That(piece.State.Facing, Is.EqualTo(HexDirection.SouthWest));
        }

        [UnityTest]
        public IEnumerator EscapeDiscardsRouteAndSelectionCanResume()
        {
            yield return SceneManager.LoadSceneAsync("Battlefield");
            var view = Object.FindAnyObjectByType<BattlefieldView>();
            view.Animation.Speed = PlaybackSpeed.Instant;
            var piece = GameObject.Find("Allied Atlas").GetComponent<UnitPiece>();
            var start = piece.State.Position;
            view.SelectUnit(piece, Time.unscaledTime);
            var movement = view.Movement;
            var next = start.Neighbor(HexDirection.North);
            movement.Press(next, Vector2.zero, 1, false);
            Assert.That(movement.Press(next, Vector2.zero, 1, false), Is.True);
            view.CancelInput();
            movement.Release(1, false);
            Assert.That(movement.Active, Is.False);
            Assert.That(piece.State.Position, Is.EqualTo(start));
            Assert.That(piece.State.HasActed, Is.False);
            view.SelectUnit(piece, Time.unscaledTime + 1);
            Assert.That(movement.Active, Is.True);
        }

        [UnityTest]
        public IEnumerator UiAndLostPointerCannotConfirmMovement()
        {
            yield return SceneManager.LoadSceneAsync("Battlefield");
            var view = Object.FindAnyObjectByType<BattlefieldView>();
            view.Animation.Speed = PlaybackSpeed.Instant;
            var piece = GameObject.Find("Allied Atlas").GetComponent<UnitPiece>();
            var start = piece.State.Position;
            var next = start.Neighbor(HexDirection.North);
            view.SelectUnit(piece, Time.unscaledTime);
            var movement = view.Movement;

            Assert.That(movement.Press(next, Vector2.zero, 1, true), Is.False);
            movement.Release(1, false);
            Assert.That(GameObject.Find("Locked route").GetComponent<MeshFilter>().sharedMesh.vertexCount, Is.Zero);
            movement.Press(next, Vector2.zero, 1, false);
            Assert.That(movement.Press(next, Vector2.zero, 1, false), Is.True);
            movement.Release(1, true);
            Assert.That(movement.IsHolding(1), Is.False);
            Assert.That(piece.State.Position, Is.EqualTo(start));

            Assert.That(movement.Press(next, Vector2.zero, 1, false), Is.True);
            view.ReadRightGesture(Vector2.zero, Vector2.zero, true, true, false, false, true, 1, out _);
            view.SendMessage("OnApplicationFocus", false);
            Assert.That(view.ReadRightGesture(Vector2.zero, Vector2.zero, false, false, true, false, true, 1.1f, out _), Is.False);
            movement.Release(1, false);
            Assert.That(piece.State.Position, Is.EqualTo(start));
            Assert.That(piece.State.HasActed, Is.False);
            view.SendMessage("OnApplicationFocus", true);
            Assert.That(movement.Press(next, Vector2.zero, 1, false), Is.True);
            movement.Release(1, false);
            Assert.That(piece.State.Position, Is.EqualTo(next));
        }
    }
}
