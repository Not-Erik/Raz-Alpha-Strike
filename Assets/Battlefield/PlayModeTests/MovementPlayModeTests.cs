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
        public IEnumerator MovementInteractionUpdatesBoardOnlyOnFinalClick()
        {
            yield return SceneManager.LoadSceneAsync("Battlefield");
            var view = Object.FindAnyObjectByType<BattlefieldView>();
            var piece = GameObject.Find("Allied Atlas").GetComponent<UnitPiece>();
            var start = piece.State.Position;
            var next = start.Neighbor(HexDirection.North);
            var oldPosition = piece.transform.position;
            view.SelectUnit(piece, Time.unscaledTime);
            var movement = view.Movement;
            Assert.That(movement.Active, Is.True);
            Assert.That(GameObject.Find("Reachable tiles").GetComponent<MeshFilter>().sharedMesh.vertexCount, Is.GreaterThan(0));
            movement.Hover(next, Vector2.zero, false);
            Assert.That(GameObject.Find("Preview route").GetComponent<MeshFilter>().sharedMesh.vertexCount, Is.GreaterThan(0));
            var ghost = GameObject.Find("Destination preview");
            Assert.That(ghost, Is.Not.Null);
            Assert.That(ghost.GetComponentInChildren<MeshRenderer>().sharedMaterial.GetColor("_BaseColor").a, Is.EqualTo(0.5f));
            Assert.That(ghost.GetComponentInChildren<Collider>(), Is.Null);

            movement.Click(next);
            Assert.That(GameObject.Find("Locked route").GetComponent<MeshFilter>().sharedMesh.vertexCount, Is.GreaterThan(0));
            movement.Click(next);
            var undo = GameObject.Find("Undo").GetComponent<Button>();
            Assert.That(undo.GetComponentInChildren<Text>().rectTransform.rect.height, Is.GreaterThan(0));
            undo.onClick.Invoke();
            Assert.That(piece.State.Position, Is.EqualTo(start));
            Assert.That(piece.transform.position, Is.EqualTo(oldPosition));
            movement.Click(next);
            var plane = ghost.transform.position;
            var east = Camera.main.WorldToScreenPoint(plane + Vector3.right + Vector3.forward * 0.5f);
            movement.Hover(null, east, false);
            movement.Click(null);
            Assert.That(piece.State.Position, Is.EqualTo(next));
            Assert.That(piece.State.Facing, Is.EqualTo(HexDirection.NorthEast));
            Assert.That(piece.transform.position, Is.Not.EqualTo(oldPosition));
            Assert.That(movement.Active, Is.False);
        }

        [UnityTest]
        public IEnumerator CancelButtonDiscardsRouteAndSelectionCanResume()
        {
            yield return SceneManager.LoadSceneAsync("Battlefield");
            var view = Object.FindAnyObjectByType<BattlefieldView>();
            var piece = GameObject.Find("Allied Atlas").GetComponent<UnitPiece>();
            var start = piece.State.Position;
            view.SelectUnit(piece, Time.unscaledTime);
            var movement = view.Movement;
            movement.Click(start.Neighbor(HexDirection.North));
            GameObject.Find("Cancel").GetComponent<Button>().onClick.Invoke();
            Assert.That(movement.Active, Is.False);
            Assert.That(piece.State.Position, Is.EqualTo(start));
            Assert.That(piece.State.HasActed, Is.False);
            view.SelectUnit(piece, Time.unscaledTime + 1);
            Assert.That(movement.Active, Is.True);
        }
    }
}
