using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Audio;

namespace AlphaStrike.Battlefield
{
    internal sealed class TacticalAudio : MonoBehaviour
    {
        private const int VoiceLimit = 14;
        private readonly Dictionary<string, List<AudioClip>> clips = new(StringComparer.Ordinal);
        private readonly Dictionary<string, float> lastCue = new(StringComparer.Ordinal);
        private readonly AudioSource[] voices = new AudioSource[VoiceLimit];
        private AudioSource motion;
        private UnitPiece moving;
        private System.Random variation = new();
        private bool focused = true;
        private AudioMixer mixer;
        private AudioMixerGroup sfx, ui;
        private TacticalMusic music;
        internal Func<bool> MenuSoundtrack { get; set; }
        internal Func<bool> SuspendSoundtrack { get; set; }
        internal bool UsesMixer => mixer != null;
        private (float Master, float Music, float Sfx, float Ui)? previousVolumes;
        internal static TacticalAudio Current { get; private set; }
        internal Func<TacticalSettings> Settings { get; set; }
        internal Func<bool> Accelerating { get; set; }
        internal GameAudioCatalog Catalog { get; private set; }
        internal bool IsRunning => isActiveAndEnabled && focused && Catalog != null && !AutomatedBattleCommandLine.Active;

        internal static TacticalAudio Create(Transform owner)
        {
            if (Application.isBatchMode || SystemInfo.graphicsDeviceType == GraphicsDeviceType.Null)
                return null;
            var catalog = Resources.Load<GameAudioCatalog>("RazgrizAudioCatalog");
            if (catalog == null) return null;
            var service = new GameObject("Tactical audio").AddComponent<TacticalAudio>();
            service.transform.SetParent(owner, false);
            service.Initialize(catalog);
            Current = service;
            return service;
        }

        internal void Initialize(GameAudioCatalog catalog)
        {
            Catalog = catalog;
            foreach (var entry in catalog.Entries)
            {
                if (entry.clip == null || entry.kind is not (GameAudioCatalog.Kind.OneShot or GameAudioCatalog.Kind.MovementLoop)) continue;
                if (!clips.TryGetValue(entry.eventId, out var takes)) clips.Add(entry.eventId, takes = new List<AudioClip>());
                takes.Add(entry.clip);
            }
        }

        private void Start()
        {
            if (Catalog == null) return;
            mixer = Resources.Load<AudioMixer>("TacticalMix");
            sfx = MixerGroup("SFX");
            ui = MixerGroup("UI");
            var soundtrack = MixerGroup("Music");
            var first = CreateVoice("Music A");
            var second = CreateVoice("Music B");
            first.outputAudioMixerGroup = second.outputAudioMixerGroup = soundtrack;
            music = new TacticalMusic(Catalog, first, second);
        }

        private AudioMixerGroup MixerGroup(string name)
        {
            if (mixer == null) return null;
            foreach (var group in mixer.FindMatchingGroups(name)) if (group.name == name) return group;
            return null;
        }

        internal static void Ui(string cue) => Current?.Play("sfx.ui." + cue);

        internal bool Play(string cue, Vector3? point = null, float level = 1)
        {
            if (!IsRunning || !clips.TryGetValue(cue, out var takes) || point.HasValue && Accelerating?.Invoke() == true) return false;
            float now = Time.unscaledTime;
            float cooldown = cue == "sfx.ui.hover" ? .10f : point.HasValue ? .115f : .07f;
            if (lastCue.TryGetValue(cue, out float previous) && now - previous < cooldown) return false;
            var config = Settings?.Invoke();
            if (config?.muted == true || (point.HasValue ? config?.sfxMuted == true || config?.sfx == 0 :
                config?.uiMuted == true || config?.ui == 0)) return false;

            for (int i = 0; i < voices.Length; i++)
            {
                var voice = voices[i];
                if (voice != null && voice.isPlaying) continue;
                if (voice == null) voices[i] = voice = CreateVoice("One shot " + i);
                Configure(voice, takes[variation.Next(takes.Count)], point, level *
                    (UsesMixer ? 1 : point.HasValue ? config?.sfx ?? 1 : config?.ui ?? 1), point.HasValue ? Jitter(.93f, 1.07f) : 1);
                voice.outputAudioMixerGroup = point.HasValue ? sfx : ui;
                voice.Play();
                lastCue[cue] = now;
                return true;
            }
            return false;
        }

        internal void StartMotion(UnitPiece piece, MovementMode mode)
        {
            if (!IsRunning || Accelerating?.Invoke() == true || piece == null) return;
            if (mode == MovementMode.Jump) { Play("sfx.movement.jump", piece.FocusPoint); return; }
            var config = Settings?.Invoke();
            if (config?.muted == true || config?.sfxMuted == true || config?.sfx == 0) return;
            var profile = piece.State.Definition.Profile;
            if (profile == null || !clips.TryGetValue(MovementCue(profile.Motive, mode), out var takes)) return;
            moving = piece;
            motion ??= CreateVoice("Movement loop");
            float sizePitch = Mathf.Clamp(1.13f - profile.Size * .10f, .72f, 1.13f);
            motion.outputAudioMixerGroup = sfx;
            Configure(motion, takes[variation.Next(takes.Count)], piece.FocusPoint, .54f * (UsesMixer ? 1 : config?.sfx ?? 1),
                sizePitch * (mode == MovementMode.Sprint ? 1.18f : 1));
            motion.loop = true;
            motion.Play();
        }

        internal void StopMotion()
        {
            moving = null;
            if (motion != null) motion.Stop();
        }

        internal void StopEffects()
        {
            StopMotion();
            foreach (var voice in voices) if (voice != null) voice.Stop();
            lastCue.Clear();
        }

        private void LateUpdate()
        {
            var config = Settings?.Invoke();
            if (config != null)
            {
                Mix(config);
                music?.Tick(config, MenuSoundtrack?.Invoke() ?? true, !focused || SuspendSoundtrack?.Invoke() == true,
                    Time.unscaledDeltaTime, UsesMixer);
            }
            if (motion != null && motion.isPlaying)
            {
                if (moving == null || Accelerating?.Invoke() == true || config?.muted == true || config?.sfxMuted == true) StopMotion();
                else motion.transform.position = moving.FocusPoint;
            }
        }

        private void Mix(TacticalSettings config)
        {
            if (!UsesMixer) return;
            var volumes = (config.muted ? 0 : config.master, config.musicMuted ? 0 : config.music,
                config.sfxMuted ? 0 : config.sfx, config.uiMuted ? 0 : config.ui);
            if (previousVolumes.HasValue && previousVolumes.Value == volumes) return;
            mixer.SetFloat("VolumeMaster", TacticalMusic.Decibels(volumes.Item1));
            mixer.SetFloat("VolumeMusic", TacticalMusic.Decibels(volumes.Item2));
            mixer.SetFloat("VolumeSFX", TacticalMusic.Decibels(volumes.Item3));
            mixer.SetFloat("VolumeUI", TacticalMusic.Decibels(volumes.Item4));
            AudioListener.volume = 1;
            previousVolumes = volumes;
        }

        private void OnApplicationFocus(bool active)
        {
            focused = active;
            if (!active) StopEffects();
        }

        private void OnDestroy()
        {
            if (Current == this) Current = null;
        }

        private AudioSource CreateVoice(string label)
        {
            var source = new GameObject(label).AddComponent<AudioSource>();
            source.transform.SetParent(transform, false);
            source.playOnAwake = false;
            source.dopplerLevel = 0;
            source.rolloffMode = AudioRolloffMode.Logarithmic;
            source.minDistance = 8;
            source.maxDistance = 70;
            return source;
        }

        private void Configure(AudioSource voice, AudioClip clip, Vector3? point, float level, float pitch)
        {
            voice.spatialBlend = point.HasValue ? .8f : 0;
            if (point.HasValue) voice.transform.position = point.Value;
            voice.loop = false;
            voice.clip = clip;
            voice.volume = Mathf.Clamp01(level * (point.HasValue ? Jitter(.78f, .92f) : .72f));
            voice.pitch = pitch;
        }

        private float Jitter(float minimum, float maximum) => Mathf.Lerp(minimum, maximum, (float)variation.NextDouble());

        internal static string MovementCue(GroundMotive motive, MovementMode mode) => "sfx.movement." + (mode == MovementMode.Swim ? "naval" : motive switch
        {
            GroundMotive.Tracked => "tracks",
            GroundMotive.Wheeled or GroundMotive.Motorized => "wheels",
            GroundMotive.Hover => "hover",
            GroundMotive.Vtol => "vtol",
            GroundMotive.Foot => "human_legs",
            _ => "mech_legs"
        });

        internal static string AttackCue(AttackDeclaration attack) => "sfx.combat.fire." + (attack.Physical.HasValue ? "melee" :
            attack.Weapon.Mode switch
            {
                WeaponMode.Autocannon or WeaponMode.Precision or WeaponMode.ArmorPiercing or WeaponMode.AcFlak or
                    WeaponMode.AcFlechette or WeaponMode.AcTracer or WeaponMode.Tracer => "cannon",
                WeaponMode.Direct or WeaponMode.Rear or WeaponMode.Turret => "laser",
                _ => "missile"
            });
    }
}
