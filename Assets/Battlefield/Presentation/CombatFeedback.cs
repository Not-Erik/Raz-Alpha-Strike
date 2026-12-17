using System.Collections;
using UnityEngine;

namespace AlphaStrike.Battlefield
{
    internal sealed class CombatFeedback : MonoBehaviour
    {
        private ParticleSystem flash, sparks, smoke;

        internal void Initialize(Material ink)
        {
            flash = Emitter("Impact flash", ink);
            sparks = Emitter("Impact sparks", ink);
            smoke = Emitter("Impact smoke", ink);
        }

        internal void Play(AttackResult result, UnitPiece target, UnitPiece attacker, PlaybackSpeed playback)
        {
            if (playback == PlaybackSpeed.Instant) return;
            float rate = playback == PlaybackSpeed.Double ? 2 : playback == PlaybackSpeed.Quadruple ? 4 : 1;
            if (target != null)
            {
                foreach (var roll in result.Rolls)
                {
                    if (roll.Hit) continue;
                    target.Wobble(rate);
                    break;
                }
                if (result.TargetDamage > 0) StartCoroutine(Impact(target, result.TargetDamage, rate));
            }
            if (attacker != null && result.SelfDamage > 0)
                StartCoroutine(Impact(attacker, result.SelfDamage, rate));
        }

        internal void Clear()
        {
            StopAllCoroutines();
            flash.Clear();
            sparks.Clear();
            smoke.Clear();
        }

        private IEnumerator Impact(UnitPiece piece, int damage, float rate)
        {
            float start = Time.unscaledTime;
            float spacing = Mathf.Min(0.055f, 0.22f / Mathf.Max(1, damage - 1)) / rate;
            int emitted = 0;
            while (piece != null && piece.isActiveAndEnabled && emitted < damage)
            {
                float elapsed = Time.unscaledTime - start;
                while (emitted < damage && elapsed >= emitted * spacing)
                {
                    Vector3 position = piece.ImpactPoint(emitted++);
                    Emit(flash, position, Vector3.zero, 0.09f / rate, 0.18f, new Color(1, 0.89f, 0.55f));
                    Emit(smoke, position, Vector3.up * 0.4f * rate, 0.24f / rate, 0.12f, new Color(0.32f, 0.31f, 0.3f, 0.48f));
                    for (int spark = 0; spark < 3; spark++)
                    {
                        float angle = (emitted * 1.97f + spark * 2.094f);
                        Vector3 velocity = new Vector3(Mathf.Cos(angle), 0.7f, Mathf.Sin(angle)) * (1.3f * rate);
                        Emit(sparks, position, velocity, 0.14f / rate, 0.042f, new Color(1, 0.57f, 0.14f));
                    }
                }
                if (emitted < damage) yield return null;
            }
        }

        private ParticleSystem Emitter(string label, Material ink)
        {
            var emitter = new GameObject(label);
            emitter.transform.SetParent(transform, false);
            var system = emitter.AddComponent<ParticleSystem>();
            system.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            var main = system.main;
            main.playOnAwake = false;
            main.loop = true;
            main.useUnscaledTime = true;
            main.maxParticles = 192;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            var emission = system.emission;
            emission.enabled = false;
            var shape = system.shape;
            shape.enabled = false;
            var fade = system.colorOverLifetime;
            fade.enabled = true;
            var gradient = new Gradient();
            gradient.SetKeys(new[] { new GradientColorKey(Color.white, 0), new GradientColorKey(Color.white, 1) },
                new[] { new GradientAlphaKey(1, 0), new GradientAlphaKey(0, 1) });
            fade.color = gradient;
            emitter.GetComponent<ParticleSystemRenderer>().sharedMaterial = ink;
            system.Play();
            return system;
        }

        private static void Emit(ParticleSystem system, Vector3 position, Vector3 velocity,
            float life, float size, Color color)
        {
            system.Emit(new ParticleSystem.EmitParams
            {
                position = position, velocity = velocity, startLifetime = life, startSize = size, startColor = color
            }, 1);
        }
    }
}
