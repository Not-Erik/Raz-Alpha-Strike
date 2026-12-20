using System;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace AlphaStrike.Battlefield
{
    [Serializable]
    internal sealed class TacticalSettings
    {
        internal const string Key = "AlphaStrike.TacticalSettings.v1";
        public int version = 1;
        public int width = 1920, height = 1080, fps = 60, msaa = 1;
        public FullScreenMode window = FullScreenMode.FullScreenWindow;
        public bool vsync = true, shadows = true, parallax = true, outlines = true, particles = true, muted;
        public float renderScale = 1, master = 1, music = .65f, sfx = .8f, ui = .65f;
        public int menuTrack;
        public bool musicMuted, sfxMuted, uiMuted;
        public float crossfade = 2.5f;
        public float pan = 1, rotation = 1, zoom = 1, pointer = 1;
        public AttackMethod attack;
        public bool ammo = true, pilots = true, support = true, environment = true, fire = true;
        public OptionalBattleRules rules = OptionalBattleRules.All;

        internal static TacticalSettings Read()
        {
            try { return Decode(PlayerPrefs.GetString(Key, "")); }
            catch (ArgumentException) { return new TacticalSettings(); }
        }

        internal static TacticalSettings Decode(string text)
        {
            var value = string.IsNullOrWhiteSpace(text) ? new TacticalSettings() : JsonUtility.FromJson<TacticalSettings>(text);
            if (value == null || value.version != 1) return new TacticalSettings();
            value.Normalize();
            return value;
        }

        internal void Normalize()
        {
            width = Math.Clamp(width, 800, 7680);
            height = Math.Clamp(height, 450, 4320);
            if (window is not (FullScreenMode.FullScreenWindow or FullScreenMode.Windowed))
                window = FullScreenMode.FullScreenWindow;
            fps = fps < 0 ? -1 : Math.Clamp(fps, 30, 360);
            msaa = msaa is 1 or 2 or 4 or 8 ? msaa : 1;
            renderScale = Bounded(renderScale, .65f, 1.25f, 1);
            master = Bounded(master, 0, 1, 1);
            music = Bounded(music, 0, 1, .65f);
            sfx = Bounded(sfx, 0, 1, .8f);
            ui = Bounded(ui, 0, 1, .65f);
            menuTrack = Math.Clamp(menuTrack, 0, 1);
            crossfade = Bounded(crossfade == 0 ? 2.5f : crossfade, .5f, 6, 2.5f);
            pan = Bounded(pan, .25f, 3, 1);
            rotation = Bounded(rotation, .25f, 3, 1);
            zoom = Bounded(zoom, .25f, 3, 1);
            pointer = Bounded(pointer, .25f, 3, 1);
            if (!Enum.IsDefined(typeof(AttackMethod), attack)) attack = AttackMethod.Standard;
            rules &= OptionalBattleRules.All;
        }

        private static float Bounded(float x, float min, float max, float fallback) =>
            float.IsNaN(x) || float.IsInfinity(x) ? fallback : Mathf.Clamp(x, min, max);

        internal void Persist()
        {
            Normalize();
            if (Application.isEditor) return;
            PlayerPrefs.SetString(Key, JsonUtility.ToJson(this));
            PlayerPrefs.Save();
        }

        internal TacticalSettings Copy() => (TacticalSettings)MemberwiseClone();
    }

    internal sealed class DisplayConfirmation
    {
        private (int Width, int Height, FullScreenMode Window)? previous;
        private float until;
        internal bool Pending => previous.HasValue;
        internal void Start(TacticalSettings data, int width, int height, FullScreenMode window, float now)
        {
            previous ??= (data.width, data.height, data.window);
            (data.width, data.height, data.window) = (width, height, window);
            data.Normalize();
            until = now + 15;
        }

        internal bool Expired(float now) => Pending && now >= until;
        internal void Keep() => previous = null;
        internal void Revert(TacticalSettings data)
        {
            if (previous is not { } old) return;
            (data.width, data.height, data.window) = old;
            previous = null;
        }

        internal TacticalSettings Committed(TacticalSettings data)
        {
            if (previous is not { } old) return data;
            var copy = data.Copy();
            (copy.width, copy.height, copy.window) = old;
            return copy;
        }
    }

    public sealed partial class BattlefieldView
    {
        private TacticalSettings settings;
        private readonly DisplayConfirmation displayConfirmation = new();
        private RenderPipelineAsset originalQualityPipeline;
        private float originalShadows;
        private UniversalRenderPipelineAsset settingsPipeline;
        private int originalVsync, originalFps;
        private float originalVolume;
        private (AttackMethod Attack, bool Ammo, bool Spa, bool Bsp, bool Env, bool Fire, OptionalBattleRules Rules) recordedBattlePreferences;

        private void ConfigureTacticalSettings()
        {
            settings = TacticalSettings.Read();
            recordedBattlePreferences = (settings.attack, settings.ammo, settings.pilots, settings.support,
                settings.environment, settings.fire, settings.rules);
            (nextAttackMethod, nextAlternateAmmunition, nextPilotAbilities, nextBspEnabled,
                nextEnvironmentEnabled, nextFireEnabled, nextOptionalRules) = recordedBattlePreferences;
            originalQualityPipeline = QualitySettings.renderPipeline;
            originalShadows = (GraphicsSettings.currentRenderPipeline as UniversalRenderPipelineAsset)?.shadowDistance ?? 0;
            originalVsync = QualitySettings.vSyncCount;
            originalFps = Application.targetFrameRate;
            originalVolume = AudioListener.volume;
            ConfigureTacticalAudio();
            ApplyTacticalSettings(false);
            if (PlayerPrefs.HasKey(TacticalSettings.Key)) ApplyDisplay();
            hud.ConfigureTacticalSettings(() => settings, ChangeSettings, PreviewDisplay, ConfirmDisplay, RestoreSettings,
                () => displayConfirmation.Pending);
        }

        private void ChangeSettings(Action<TacticalSettings> edit)
        {
            edit(settings);
            settings.Normalize();
            ApplyTacticalSettings(true);
            displayConfirmation.Committed(settings).Persist();
        }

        private void RestoreSettings()
        {
            var defaults = new TacticalSettings();
            var display = (settings.width, settings.height, settings.window);
            (defaults.width, defaults.height, defaults.window) = display;
            settings = defaults;
            (nextAttackMethod, nextAlternateAmmunition, nextPilotAbilities, nextBspEnabled,
                nextEnvironmentEnabled, nextFireEnabled, nextOptionalRules) =
                (settings.attack, settings.ammo, settings.pilots, settings.support, settings.environment, settings.fire, settings.rules);
            ApplyTacticalSettings(true);
            PreviewDisplay(1920, 1080, FullScreenMode.FullScreenWindow);
            displayConfirmation.Committed(settings).Persist();
        }

        private void ApplyTacticalSettings(bool refresh)
        {
            QualitySettings.vSyncCount = settings.vsync ? 1 : 0;
            Application.targetFrameRate = settings.fps;
            AudioListener.volume = tacticalAudio?.UsesMixer == true ? 1 : settings.muted ? 0 : settings.master;
            if (GraphicsSettings.currentRenderPipeline is UniversalRenderPipelineAsset pipeline)
            {
                if (settingsPipeline == null && (!Mathf.Approximately(pipeline.renderScale, settings.renderScale) ||
                    pipeline.msaaSampleCount != settings.msaa || !settings.shadows))
                {
                    settingsPipeline = Instantiate(pipeline);
                    settingsPipeline.name = "Tactical display settings";
                    QualitySettings.renderPipeline = settingsPipeline;
                }
                if (settingsPipeline != null)
                {
                    settingsPipeline.msaaSampleCount = settings.msaa;
                    settingsPipeline.renderScale = settings.renderScale;
                    settingsPipeline.shadowDistance = settings.shadows ? originalShadows : 0f;
                }
            }
            if (combatFeedback != null) combatFeedback.ParticlesEnabled = settings.particles;
            if (!refresh) return;
            foreach (var pair in parallaxMaterials) SetParallaxMaps(pair.Value, pair.Key);
            foreach (var unit in units.Visuals) unit.SetOutlineOption(settings.outlines);
            if (!settings.particles) combatFeedback?.Clear();
        }

        private void TickTacticalSettings()
        {
            if (settings == null) return;
            if (displayConfirmation.Expired(Time.unscaledTime)) ConfirmDisplay(false);
            var state = (nextAttackMethod, nextAlternateAmmunition, nextPilotAbilities, nextBspEnabled,
                nextEnvironmentEnabled, nextFireEnabled, nextOptionalRules);
            if (state == recordedBattlePreferences) return;
            recordedBattlePreferences = state;
            (settings.attack, settings.ammo, settings.pilots, settings.support, settings.environment, settings.fire, settings.rules) = state;
            displayConfirmation.Committed(settings).Persist();
        }

        private void PreviewDisplay(int width, int height, FullScreenMode mode)
        {
            displayConfirmation.Start(settings, width, height, mode, Time.unscaledTime);
            ApplyDisplay();
        }

        private void ApplyDisplay()
        {
            if (!Application.isEditor && !Application.isBatchMode)
                Screen.SetResolution(settings.width, settings.height, settings.window);
        }

        private void ConfirmDisplay(bool keep)
        {
            if (!displayConfirmation.Pending) return;
            if (keep)
            {
                displayConfirmation.Keep();
                settings.Persist();
            }
            else
            {
                displayConfirmation.Revert(settings);
                ApplyDisplay();
            }
            hud?.RefreshDisplayConfirmation();
        }

        private void DisposeTacticalSettings()
        {
            if (settings == null) return;
            if (displayConfirmation.Pending)
            {
                displayConfirmation.Revert(settings);
                ApplyDisplay();
            }
            QualitySettings.vSyncCount = originalVsync;
            Application.targetFrameRate = originalFps;
            AudioListener.volume = originalVolume;
            if (settingsPipeline != null)
            {
                QualitySettings.renderPipeline = originalQualityPipeline;
                Destroy(settingsPipeline);
            }
        }
    }
}
