using System.Collections;
using UnityEngine;

namespace AlphaStrike.Battlefield
{
    internal sealed class CombatFeedback : MonoBehaviour
    {
        private ParticleSystem flash, sparks, smoke, trail;
        internal bool ParticlesEnabled { get; set; } = true;

        internal void Initialize(Material ink)
        {
            flash = Emitter("Impact flash", ink);
            sparks = Emitter("Impact sparks", ink);
            smoke = Emitter("Impact smoke", ink);
            trail = Emitter("Movement dust and exhaust", ink);
        }

        internal void Play(AttackResult result, UnitPiece target, UnitPiece attacker, PlaybackSpeed playback)
        {
            if (playback == PlaybackSpeed.Instant) return;
            float rate = playback == PlaybackSpeed.Double ? 2 : playback == PlaybackSpeed.Quadruple ? 4 : 1;
            if (target != null)
            {
                target.ReactToRolls(result.Hits, result.Rolls.Count, rate);
                if (ParticlesEnabled && result.TargetDamage > 0) StartCoroutine(Impact(target, result.TargetDamage, rate));
            }
            if (ParticlesEnabled && attacker != null && result.SelfDamage > 0)
                StartCoroutine(Impact(attacker, result.SelfDamage, rate));
        }

        internal void ArtilleryBurst(Vector3 position, int radius, PlaybackSpeed playback)
        {
            if (!ParticlesEnabled || playback == PlaybackSpeed.Instant) return;
            float rate = playback == PlaybackSpeed.Double ? 2 : playback == PlaybackSpeed.Quadruple ? 4 : 1;
            Emit(flash, position, Vector3.zero, 0.2f / rate, 0.75f + radius * 0.2f, new Color(1, 0.83f, 0.54f));
            for (int i = 0; i < 8; i++)
            {
                float angle = i * Mathf.PI / 4;
                Vector3 direction = new(Mathf.Cos(angle), 0.6f, Mathf.Sin(angle));
                Emit(smoke, position + direction * 0.18f, direction * (0.85f * rate), 0.7f / rate,
                    0.38f + radius * 0.12f, new Color(0.49f, 0.41f, 0.35f, 0.7f));
            }
        }

        internal void Clear()
        {
            StopAllCoroutines();
            flash.Clear();
            sparks.Clear();
            smoke.Clear();
            trail.Clear();
        }

        private IEnumerator Impact(UnitPiece piece, int damage, float rate)
        {
            float start = Time.unscaledTime;
            float spacing = Mathf.Min(0.12f, 0.72f / Mathf.Max(1, damage - 1)) / rate;
            float scale = piece.EffectScale;
            int emitted = 0;
            while (piece != null && piece.isActiveAndEnabled && emitted < damage)
            {
                float elapsed = Time.unscaledTime - start;
                while (emitted < damage && elapsed >= emitted * spacing)
                {
                    Vector3 position = piece.ImpactPoint(emitted++);
                    Emit(flash, position, Vector3.zero, 0.24f / rate, 0.36f * scale, new Color(1, 0.97f, 0.76f));
                    Emit(smoke, position, Vector3.up * 0.4f * rate, 0.5f / rate, 0.26f * scale, new Color(0.42f, 0.39f, 0.36f, 0.63f));
                    for (int spark = 0; spark < 3; spark++)
                    {
                        float angle = (emitted * 1.97f + spark * 2.094f);
                        Vector3 velocity = new Vector3(Mathf.Cos(angle), 0.7f, Mathf.Sin(angle)) * (1.3f * rate);
                        Emit(sparks, position, velocity, 0.36f / rate, 0.084f * scale, new Color(1, 0.69f, 0.25f));
                    }
                }
                if (emitted < damage) yield return null;
            }
        }

        internal void Trail(UnitPiece unit, MovementMode mode, float rate, bool landing = false)
        {
            if (!ParticlesEnabled) return;
            Vector3 position = unit.transform.position;
            float scale = unit.EffectScale;
            bool airborne = mode == MovementMode.Jump && !landing;
            Color dust = new(0.64f, 0.56f, 0.43f, 0.56f);
            if (airborne)
            {
                Emit(trail, position, Vector3.down * (0.7f * rate), 0.42f / rate, 0.22f * scale, new Color(0.69f, 0.72f, 0.75f, 0.55f));
                Emit(sparks, position + Vector3.up * (0.11f * scale), Vector3.down * rate, 0.13f / rate, 0.13f * scale, new Color(1, 0.72f, 0.38f));
                return;
            }
            int count = landing ? 10 : mode == MovementMode.Sprint ? 4 : 2;
            for (int i = 0; i < count; i++)
            {
                float angle = i * (2 * Mathf.PI / count);
                Vector3 direction = new(Mathf.Cos(angle), 0, Mathf.Sin(angle));
                Vector3 offset = direction * (0.22f * scale) + Vector3.up * 0.075f;
                float spread = landing || mode == MovementMode.Sprint ? 1f : 0.53f;
                Emit(trail, position + offset, (direction * spread + Vector3.up * 0.24f) * rate,
                    0.40f / rate, (landing ? 0.29f : 0.19f) * scale, dust);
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
