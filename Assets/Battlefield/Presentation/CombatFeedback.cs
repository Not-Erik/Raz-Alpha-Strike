using System.Collections;
using UnityEngine;

namespace AlphaStrike.Battlefield
{
    internal sealed class CombatFeedback : MonoBehaviour
    {
        private ParticleSystem flash, sparks, smoke, trail;
        private Material strokeMaterial;
        private readonly ShotStroke[] shots = new ShotStroke[12];
        private int shotCursor;
        private readonly struct ShotStroke
        {
            internal readonly LineRenderer Line;
            internal readonly Vector3 Origin, End;
            internal readonly Color Color;
            internal readonly float Start, Duration, Rise;
            internal readonly bool Static;
            internal ShotStroke(LineRenderer line, Vector3 origin, Vector3 end, Color color, float start, float duration, float rise, bool stationary)
                => (Line, Origin, End, Color, Start, Duration, Rise, Static) = (line, origin, end, color, start, duration, rise, stationary);
        }
        internal bool ParticlesEnabled { get; set; } = true;

        internal void Initialize(Material ink)
        {
            strokeMaterial = ink;
            flash = Emitter("Impact flash", ink);
            sparks = Emitter("Impact sparks", ink);
            smoke = Emitter("Impact smoke", ink);
            trail = Emitter("Movement dust and exhaust", ink);
        }

        internal void Play(AttackResult result, UnitPiece target, UnitPiece attacker, PlaybackSpeed playback, Vector3? structure = null)
        {
            if (playback == PlaybackSpeed.Instant) return;
            float rate = playback == PlaybackSpeed.Double ? 2 : playback == PlaybackSpeed.Quadruple ? 4 : 1;
            target?.ReactToRolls(result.Hits, result.Rolls.Count, rate);
            if (!ParticlesEnabled || attacker == null) return;
            Vector3? destination = target != null ? target.ImpactPoint(2) : structure;
            if (destination is not { } end) return;
            if (target != null && result.Hits == 0 && result.TargetDamage == 0 && result.TargetHeat == 0)
            {
                Vector3 lateral = Vector3.Cross(end - attacker.FocusPoint, Vector3.up).normalized;
                end += lateral * (.95f * target.EffectScale) + Vector3.up * .22f;
            }
            WeaponShot(attacker, end, TacticalAudio.AttackCue(result.Declaration), rate);
        }

        internal void AllocatedImpact(UnitPiece piece, int points, PlaybackSpeed playback)
        {
            if (ParticlesEnabled && piece != null && points > 0 && playback != PlaybackSpeed.Instant)
                StartCoroutine(Impact(piece, Mathf.Min(12, points), playback == PlaybackSpeed.Double ? 2 : playback == PlaybackSpeed.Quadruple ? 4 : 1));
        }

        internal void ArtilleryLaunch(UnitPiece attacker, Vector3 destination, bool missile, PlaybackSpeed playback)
        {
            if (!ParticlesEnabled || attacker == null || playback == PlaybackSpeed.Instant) return;
            float rate = playback == PlaybackSpeed.Double ? 2 : playback == PlaybackSpeed.Quadruple ? 4 : 1;
            var aim = Vector3.Lerp(attacker.FocusPoint, destination, .30f) + Vector3.up * 3.2f;
            WeaponShot(attacker, aim, missile ? "artillery.missile" : "artillery.cannon", rate);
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
            foreach (var shot in shots) if (shot.Line != null) shot.Line.enabled = false;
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

        internal void Trail(UnitPiece unit, MovementMode mode, float rate, bool landing = false, string terrain = null)
        {
            if (!ParticlesEnabled) return;
            Vector3 position = unit.transform.position;
            float scale = unit.EffectScale;
            bool airborne = mode == MovementMode.Jump && !landing;
            if (!airborne && unit.State.Definition.Profile?.IsVtol == true && unit.State.Airborne) return;
            Color dust = TerrainTrailColor(terrain);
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

        private void WeaponShot(UnitPiece attacker, Vector3 destination, string cue, float rate)
        {
            var origin = attacker.ImpactPoint(1);
            if ((destination - origin).sqrMagnitude < .02f) return;
            int index = shotCursor++ % shots.Length;
            var line = shots[index].Line;
            if (line == null)
            {
                var beam = new GameObject("Weapon trail");
                beam.transform.SetParent(transform, false);
                line = beam.AddComponent<LineRenderer>();
                line.useWorldSpace = true;
                line.sharedMaterial = strokeMaterial;
                line.positionCount = 3;
                line.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                line.receiveShadows = false;
            }
            bool laser = cue.EndsWith(".laser", System.StringComparison.Ordinal);
            bool rocket = cue.EndsWith(".missile", System.StringComparison.Ordinal);
            bool melee = cue.EndsWith(".melee", System.StringComparison.Ordinal);
            Color color = laser ? new Color(.48f, .91f, 1) : rocket ? new Color(1, .7f, .32f) :
                melee ? new Color(1, .92f, .73f) : new Color(1, .86f, .50f);
            float duration = (laser ? .13f : melee ? .10f :
                Mathf.Clamp(Vector3.Distance(origin, destination) * (rocket ? .018f : .010f), .10f, .34f)) / rate;
            float rise = rocket ? Mathf.Min(2.6f, Vector3.Distance(origin, destination) * .17f) : 0;
            shots[index] = new ShotStroke(line, origin, destination, color, Time.unscaledTime, duration, rise, laser || melee);
            line.widthMultiplier = laser ? .10f : rocket ? .11f : .078f;
            line.enabled = true;
            UpdateShot(shots[index], 0);
            Emit(flash, origin, Vector3.zero, .09f / rate, .31f * attacker.EffectScale, color);
        }

        private void LateUpdate()
        {
            for (int i = 0; i < shots.Length; i++)
            {
                var shot = shots[i];
                if (shot.Line == null || !shot.Line.enabled) continue;
                float progress = (Time.unscaledTime - shot.Start) / shot.Duration;
                if (!ParticlesEnabled || progress >= 1) shot.Line.enabled = false;
                else UpdateShot(shot, progress);
            }
        }

        private static void UpdateShot(ShotStroke shot, float progress)
        {
            float from = shot.Static ? 0 : Mathf.Clamp01(progress - .20f);
            float to = shot.Static ? 1 : Mathf.Min(1, progress + .07f);
            shot.Line.SetPosition(0, ShotPoint(shot, from));
            shot.Line.SetPosition(1, ShotPoint(shot, (from + to) * .5f));
            shot.Line.SetPosition(2, ShotPoint(shot, to));
            var color = shot.Color;
            color.a = shot.Static ? 1 - .80f * progress : 1;
            shot.Line.startColor = new Color(color.r, color.g, color.b, shot.Static ? color.a : .25f);
            shot.Line.endColor = color;
        }

        private static Vector3 ShotPoint(ShotStroke shot, float t) =>
            Vector3.Lerp(shot.Origin, shot.End, t) + Vector3.up * (4 * t * (1 - t) * shot.Rise);

        internal static Color TerrainTrailColor(string terrain) => terrain switch
        {
            "water" => new Color(.65f, .82f, .89f, .52f),
            "snow" or "ice" or "thin-ice" => new Color(.88f, .92f, .94f, .53f),
            "mud" or "swamp" => new Color(.45f, .36f, .27f, .58f),
            "paved" or "rubble" or "ultra-rubble" => new Color(.54f, .54f, .52f, .48f),
            _ => new Color(.64f, .56f, .43f, .56f)
        };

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
