using TMPro;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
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
                Assert.That(GameObject.Find("Battle outcome").GetComponent<TMP_Text>().text, Is.EqualTo(outcome.Item2));
                GameObject.Find("Return to battlefield").GetComponent<Button>().onClick.Invoke();
                Assert.That(GameObject.Find("Battle result"), Is.Null);
            }
        }

        [UnityTest]
        public IEnumerator MissFeedbackTiltsOnlyTheModelAndRestoresIt()
        {
            yield return SceneManager.LoadSceneAsync("Battlefield");
            var piece = GameObject.Find("Allied Atlas").GetComponent<UnitPiece>();
            var model = piece.transform.Find("Model pivot");
            var basePiece = piece.transform.Find("Team base");
            var facing = piece.transform.rotation;
            var basePosition = basePiece.position;
            var feedback = Object.FindAnyObjectByType<CombatFeedback>();
            var coldLight = piece.transform.Find("Heat light").GetComponent<Light>();
            Assert.That(coldLight.enabled, Is.False);
            Assert.That(coldLight.intensity, Is.Zero);
            Assert.That(Resources.Load<Material>("UnitBodyHeat").IsKeywordEnabled("_EMISSION"), Is.True,
                "URP must retain the unit emission shader variant after asset validation.");
            var flash = GameObject.Find("Impact flash").GetComponent<ParticleSystem>();
            feedback.Play(Resolve(5), piece, null, PlaybackSpeed.Instant);
            feedback.AllocatedImpact(piece, 2, PlaybackSpeed.Instant);
            Assert.That(flash.particleCount, Is.Zero);
            feedback.Play(Resolve(5), piece, null, PlaybackSpeed.Normal);
            feedback.AllocatedImpact(piece, 2, PlaybackSpeed.Normal);
            yield return null;
            Assert.That(flash.particleCount, Is.GreaterThan(0));
            Assert.That(model.localRotation, Is.EqualTo(Quaternion.identity), "A successful roll must not start evasion.");
            feedback.Clear();
            feedback.Play(Resolve(1), piece, null, PlaybackSpeed.Normal);
            Assert.That(flash.particleCount, Is.Zero);
            var deadline = Time.unscaledTime + 0.2f;
            while (Quaternion.Angle(model.localRotation, Quaternion.identity) < 0.1f && Time.unscaledTime < deadline)
                yield return null;
            Assert.That(Quaternion.Angle(model.localRotation, Quaternion.identity), Is.GreaterThan(0.1f));
            Assert.That(piece.transform.rotation, Is.EqualTo(facing));
            Assert.That(basePiece.position, Is.EqualTo(basePosition));
            yield return new WaitForSecondsRealtime(0.35f);
            Assert.That(model.localRotation, Is.EqualTo(Quaternion.identity));
        }

        [UnityTest]
        public IEnumerator WeaponTrailUsesBoundedPoolAndTheActualShotResult()
        {
            yield return SceneManager.LoadSceneAsync("Battlefield");
            var feedback = Object.FindAnyObjectByType<CombatFeedback>();
            var pieces = Object.FindObjectsByType<UnitPiece>();
            var shot = Resolve(5);
            feedback.Play(shot, pieces[0], pieces[1], PlaybackSpeed.Instant);
            Assert.That(GameObject.Find("Weapon trail"), Is.Null);
            for (int i = 0; i < 30; i++) feedback.Play(shot, pieces[0], pieces[1], PlaybackSpeed.Normal);
            var trails = feedback.GetComponentsInChildren<LineRenderer>();
            Assert.That(trails.Count(line => line.name == "Weapon trail"), Is.EqualTo(12));
            Assert.That(trails.Any(line => line.enabled && line.name == "Weapon trail"), Is.True);
            feedback.Clear();
            Assert.That(trails.Where(line => line.name == "Weapon trail").All(line => !line.enabled), Is.True);
            Assert.That(CombatFeedback.TerrainTrailColor("water"), Is.Not.EqualTo(CombatFeedback.TerrainTrailColor("mud")));
        }

        private static AttackResult Resolve(int combatDie)
        {
            var roster = new UnitRoster(BattlefieldMap.Create(MapSize.Small, _ => new Tile("clear", 0)));
            var definition = new UnitDefinition("fixture", "Fixture", 12,
                new UnitProfile("fixture", UnitKind.BattleMech, true, 0, 5, 2, 1, "2", "2", "2", 0, 4, 4));
            var origin = new Hex(4, 4);
            roster.TryPlace(definition, Team.Allied, origin, HexDirection.North, out var attacker);
            roster.TryPlace(definition, Team.Enemy, origin.Neighbor(HexDirection.North), HexDirection.South, out var target);
            var initiative = new Queue<int>(new[] { 1, 1, 6, 6 });
            var turn = new BattleTurn(roster, initiative.Dequeue, combatDie: () => combatDie);
            AttackResult result = null;
            turn.AttackResolved += resolved => result = resolved;
            turn.RollInitiative();
            turn.Hold(attacker);
            turn.Hold(target);
            Assert.That(turn.DeclareAttack(attacker, target), Is.True);
            turn.FinishCombatSide(Team.Allied);
            Assert.That(result, Is.Not.Null);
            Assert.That(result.Hits, Is.EqualTo(combatDie == 5 ? 1 : 0));
            return result;
        }

        [UnityTest]
        public IEnumerator ShutdownGlowKeepsTheBaseColorAndPreventsEvasion()
        {
            var roster = new UnitRoster(BattlefieldMap.Create(MapSize.Small, _ => new Tile("clear", 0)));
            var profile = new UnitProfile("shutdown", UnitKind.BattleMech, true, 0, 4, 2, 1, "2", "2", "2", 0, 4, 4);
            var definition = new UnitDefinition("fixture", "Fixture", 12, profile);
            roster.TryPlace(definition, Team.Allied, new Hex(3, 3), HexDirection.North, out var state,
                new UnitReadout(profile, 4, 4, HeatStage.Shutdown));
            var mesh = HexGeometry.CreateMesh();
            var material = new Material(Shader.Find("Universal Render Pipeline/Lit"));
            material.EnableKeyword("_EMISSION");
            material.SetColor("_BaseColor", Color.blue);
            var piece = new GameObject("Shutdown fixture").AddComponent<UnitPiece>();
            piece.Initialize(state, null, mesh, material, material, material);
            piece.HeatPlayback = PlaybackSpeed.Instant;
            piece.ReactToRolls(0, 1, 1);
            yield return null;
            var model = piece.transform.Find("Model pivot");
            Assert.That(model.localRotation, Is.EqualTo(Quaternion.identity));
            var properties = new MaterialPropertyBlock();
            model.GetComponentInChildren<MeshRenderer>().GetPropertyBlock(properties);
            var light = piece.transform.Find("Heat light").GetComponent<Light>();
            Assert.That(light.enabled, Is.True);
            Assert.That(light.type, Is.EqualTo(LightType.Point));
            Assert.That(light.shadows, Is.EqualTo(LightShadows.None));
            Assert.That(light.intensity, Is.GreaterThan(0));
            Assert.That(light.color, Is.EqualTo(TacticalUnitCard.HeatColor(HeatStage.Shutdown)));
            var emission = properties.GetColor("_EmissionColor");
            Assert.That(emission.r, Is.GreaterThan(emission.g));
            var teamTint = piece.transform.Find("Team base").GetComponent<MeshRenderer>().sharedMaterials[1].GetColor("_Tint");
            Assert.That((Color32)teamTint, Is.EqualTo(new Color32(0x30, 0x5B, 0x91, 255)));
            Object.Destroy(piece.gameObject);
            Object.Destroy(material);
            Object.Destroy(mesh);
        }

        [UnityTest]
        public IEnumerator BeveledBaseKeepsItsFootprintAndOnlyTheForwardFaceGlows()
        {
            yield return SceneManager.LoadSceneAsync("Battlefield");
            var piece = Object.FindObjectsByType<UnitPiece>().First(unit => !unit.IsMovementGhost);
            var pedestal = piece.transform.Find("Team base");
            var mesh = pedestal.GetComponent<MeshFilter>().sharedMesh;
            var vertices = mesh.vertices;
            var shell = mesh.GetTriangles(0).Select(index => vertices[index]).ToArray();
            var front = mesh.GetTriangles(1).Select(index => vertices[index]).ToArray();
            float Radius(Vector3 v) => new Vector2(v.x, v.z).magnitude * pedestal.localScale.x;
            Assert.That(shell.Where(v => v.y == 0).Max(Radius), Is.EqualTo(.8f).Within(.001f));
            Assert.That(shell.Where(v => v.y == 1).Max(Radius), Is.LessThan(.8f));
            Assert.That(pedestal.localScale.y, Is.EqualTo(.15f).Within(.001f));
            Assert.That(front.Length, Is.EqualTo(6));
            Assert.That(front.All(point => point.z > 0), Is.True);
            var facing = front.Aggregate(Vector3.zero, (sum, value) => sum + value);
            facing.y = 0;
            piece.Face(HexDirection.SouthEast);
            Assert.That(Vector3.Dot(pedestal.TransformDirection(facing.normalized), piece.transform.forward), Is.GreaterThan(.999f));
            Assert.That(pedestal.GetComponentInChildren<Light>(), Is.Null);
        }

        [UnityTest]
        public IEnumerator MovementFeedbackStopsAtLandingAndInstantSkipsIt()
        {
            yield return SceneManager.LoadSceneAsync("Battlefield");
            var feedback = Object.FindAnyObjectByType<CombatFeedback>();
            var dust = GameObject.Find("Movement dust and exhaust").GetComponent<ParticleSystem>();
            var piece = GameObject.Find("Allied Atlas").GetComponent<UnitPiece>();
            var map = BattlefieldMap.CreateFixture(MapSize.Small);
            var start = piece.State.Position;
            var path = new[] { start, start.Neighbor(HexDirection.North) };
            var animation = new MovementAnimation { Feedback = feedback, Speed = PlaybackSpeed.Instant };
            animation.Start(piece, path, map, BattlefieldView.ElevationStep, MovementMode.Jump);
            Assert.That(dust.particleCount, Is.Zero);
            animation.Speed = PlaybackSpeed.Normal;
            animation.Start(piece, path, map, BattlefieldView.ElevationStep, MovementMode.Jump);
            animation.Tick(0.1f);
            int airborne = dust.particleCount;
            Assert.That(airborne, Is.GreaterThan(0));
            animation.Tick(1);
            int landed = dust.particleCount;
            Assert.That(landed, Is.GreaterThan(airborne));
            animation.Tick(1);
            Assert.That(dust.particleCount, Is.EqualTo(landed));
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
            Assert.That(animated.transform.Find("Heat light").gameObject.activeInHierarchy, Is.False);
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
