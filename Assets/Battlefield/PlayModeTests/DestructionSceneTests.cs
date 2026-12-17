using System.Collections;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

namespace AlphaStrike.Battlefield
{
    public sealed class DestructionSceneTests
    {
        [UnityTest]
        public IEnumerator OutcomePanelShowsVictoryDefeatAndDraw()
        {
            yield return SceneManager.LoadSceneAsync("Battlefield");
            var hud = Object.FindAnyObjectByType<BattlefieldView>().Hud;
            foreach (var outcome in new[] { (BattleConclusion.AlliedVictory, "Victory"),
                (BattleConclusion.EnemyVictory, "Defeat"), (BattleConclusion.Draw, "Draw") })
            {
                hud.ShowBattleEnd(outcome.Item1);
                Assert.That(GameObject.Find("Battle outcome").GetComponent<Text>().text, Is.EqualTo(outcome.Item2));
                GameObject.Find("Return to battlefield").GetComponent<Button>().onClick.Invoke();
                Assert.That(GameObject.Find("Battle result"), Is.Null);
            }
        }

        [UnityTest]
        public IEnumerator DestructionHidesPiecesImmediatelyAndCleansUpParticles()
        {
            var root = new GameObject("Destruction fixture");
            var mesh = HexGeometry.CreateMesh();
            var pieces = new BattlefieldUnits(mesh, Shader.Find("Universal Render Pipeline/Lit"));
            var ink = new Material(Resources.Load<Shader>("MovementInk"));
            pieces.Reset(root.transform, BattlefieldMap.CreateFixture(MapSize.Small), 1, 0, 2, 0);
            var animated = pieces.Visuals[0];
            var instant = pieces.Visuals[1];
            pieces.RemoveDestroyed(animated.State, PlaybackSpeed.Quadruple, ink);
            Assert.That(animated.gameObject.activeSelf, Is.False);
            Assert.That(root.GetComponentsInChildren<ParticleSystem>().Length, Is.EqualTo(4));
            pieces.RemoveDestroyed(instant.State, PlaybackSpeed.Instant, ink);
            Assert.That(instant.gameObject.activeSelf, Is.False);
            Assert.That(root.GetComponentsInChildren<ParticleSystem>().Length, Is.EqualTo(4));
            yield return new WaitForSeconds(0.3f);
            Assert.That(animated == null && instant == null, Is.True);
            Assert.That(root.GetComponentsInChildren<ParticleSystem>(), Is.Empty);
            pieces.Dispose();
            Object.Destroy(ink);
            Object.Destroy(mesh);
            Object.Destroy(root);
        }
    }
}
