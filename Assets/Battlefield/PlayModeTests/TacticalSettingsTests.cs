using System.Collections;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.Audio;
using System.Linq;
using UnityEngine.TestTools;
using UnityEngine.UI;

namespace AlphaStrike.Battlefield
{
    internal static class MainMenuTestNavigation
    {
        internal static void Open() => Object.FindAnyObjectByType<BattlefieldView>().Hud.OpenMainMenu();
    }

    public sealed class TacticalSettingsTests
    {
        [Test]
        public void SettingsRoundTripAndNormalizeDisplayAndRenderingValues()
        {
            var value = new TacticalSettings { width = 2560, height = 1440, window = FullScreenMode.Windowed,
                master = -.5f, sfx = .42f, renderScale = .85f, msaa = 6, pointer = 50, attack = AttackMethod.DualFactor };
            var restored = TacticalSettings.Decode(JsonUtility.ToJson(value));
            Assert.That(restored.width, Is.EqualTo(2560));
            Assert.That(restored.height, Is.EqualTo(1440));
            Assert.That(restored.window, Is.EqualTo(FullScreenMode.Windowed));
            Assert.That(restored.master, Is.Zero);
            Assert.That(restored.sfx, Is.EqualTo(.42f));
            Assert.That(restored.renderScale, Is.EqualTo(.85f));
            Assert.That(restored.msaa, Is.EqualTo(1));
            Assert.That(restored.pointer, Is.EqualTo(3));
            Assert.That(restored.attack, Is.EqualTo(AttackMethod.DualFactor));
        }

        [Test]
        public void TacticalMixerExposesIndependentChannelsAndAudioSettingsRoundTrip()
        {
            var mixer = Resources.Load<AudioMixer>("TacticalMix");
            Assert.That(mixer, Is.Not.Null);
            foreach (string channel in new[] { "Master", "Music", "SFX", "UI" })
            {
                Assert.That(mixer.FindMatchingGroups(channel).Any(group => group.name == channel), Is.True, channel);
                Assert.That(mixer.GetFloat("Volume" + channel, out _), Is.True, channel);
            }
            var restored = TacticalSettings.Decode(JsonUtility.ToJson(new TacticalSettings
            { musicMuted = true, sfxMuted = false, uiMuted = true, menuTrack = 1, crossfade = 4.5f }));
            Assert.That((restored.musicMuted, restored.sfxMuted, restored.uiMuted, restored.menuTrack, restored.crossfade),
                Is.EqualTo((true, false, true, 1, 4.5f)));
            Assert.That(TacticalMusic.Decibels(0), Is.EqualTo(-80));
            Assert.That(TacticalMusic.Decibels(.5f), Is.EqualTo(-6.02f).Within(.01f));
        }

        [Test]
        public void CombatMusicCyclesEachTrackWithoutImmediateRepeats()
        {
            var order = new CombatPlaylist(5, new System.Random(41));
            int previous = -1;
            for (int cycle = 0; cycle < 10; cycle++)
            {
                var next = Enumerable.Range(0, 5).Select(_ => order.Next()).ToArray();
                Assert.That(next, Is.EquivalentTo(new[] { 0, 1, 2, 3, 4 }));
                Assert.That(next[0], Is.Not.EqualTo(previous));
                previous = next[4];
            }
        }

        [Test]
        public void DisplayPreviewKeepsLastCommittedDimensionsUntilConfirmed()
        {
            var data = new TacticalSettings();
            var preview = new DisplayConfirmation();
            preview.Start(data, 1600, 900, FullScreenMode.Windowed, 32);
            Assert.That(preview.Committed(data).width, Is.EqualTo(1920));
            Assert.That(preview.Expired(46.99f), Is.False);
            Assert.That(preview.Expired(47), Is.True);
            preview.Revert(data);
            Assert.That(data.width, Is.EqualTo(1920));
            Assert.That(data.window, Is.EqualTo(FullScreenMode.FullScreenWindow));
            preview.Start(data, 1600, 900, FullScreenMode.Windowed, 60);
            preview.Keep();
            Assert.That(preview.Pending, Is.False);
            Assert.That(preview.Committed(data).width, Is.EqualTo(1600));
        }

        [UnityTest]
        public IEnumerator SettingsValuesUseReadableTextAndDisableOnlyStepsAtLimits()
        {
            yield return SceneManager.LoadSceneAsync("Battlefield");
            MainMenuTestNavigation.Open();
            foreach (string name in new[] { "Settings", "Audio" })
                GameObject.Find(name).GetComponent<Button>().onClick.Invoke();
            var readout = GameObject.Find("Music volume").GetComponent<HudText>();
            Assert.That(readout, Is.Not.Null);
            Assert.That(readout.GetComponent<Button>(), Is.Null);
            Assert.That(readout.fontWeight, Is.EqualTo(TMPro.FontWeight.Regular));
            Assert.That(readout.color, Is.EqualTo(HudWidgets.Ink));
            for (int i = 0; i < 11; i++)
            {
                var down = GameObject.Find("Music volume decrease").GetComponent<Button>();
                if (down.interactable) down.onClick.Invoke();
            }
            Assert.That(GameObject.Find("Music volume decrease").GetComponent<Button>().interactable, Is.False);
            Assert.That(GameObject.Find("Music volume increase").GetComponent<Button>().interactable, Is.True);
        }

        [UnityTest]
        public IEnumerator MainMenuOpensEditorsAndDisplayConfirmation()
        {
            yield return SceneManager.LoadSceneAsync("Battlefield");
            MainMenuTestNavigation.Open();
            Click("Editors");
            Assert.That(GameObject.Find("Map Editor"), Is.Not.Null);
            Assert.That(GameObject.Find("Scenario Editor"), Is.Not.Null);
            Assert.That(GameObject.Find("Database Editor"), Is.Not.Null);
            Click("Close drawer");
            Click("Settings");
            Click("Display");
            Click("Display window mode");
            Assert.That(GameObject.Find("Keep display changes"), Is.Not.Null);
            Click("Revert display changes");
            Assert.That(GameObject.Find("Display window mode"), Is.Not.Null);
            Click("Close drawer");
            Click("Close drawer");
            Click("Scenarios");
            Click("Small");
            Assert.That(GameObject.Find("Main Menu"), Is.Null);
            Click("Menu");
            Assert.That(GameObject.Find("Scenarios"), Is.Null);
            Assert.That(GameObject.Find("Objectives"), Is.Not.Null);
            Click("Return to Main Menu");
            Click("Close drawer");
            Assert.That(GameObject.Find("Objectives"), Is.Not.Null);
            Click("Return to Main Menu");
            Click("Confirm return to main menu");
            Assert.That(GameObject.Find("Main Menu"), Is.Not.Null);

            static void Click(string name)
            {
                var control = GameObject.Find(name);
                Assert.That(control, Is.Not.Null, name);
                control.GetComponent<Button>().onClick.Invoke();
            }
        }

#if UNITY_EDITOR
        [UnityTest, Explicit("Captures the redesigned menus at 1920×1080.")]
        public IEnumerator CaptureRefinedMenusAt1080p()
        {
            yield return SceneManager.LoadSceneAsync("Battlefield");
            var camera = Camera.main;
            using var capture = new MechRegionTests.Capture(camera, 1920, 1080);
            if (!capture.Available) Assert.Ignore("Menu capture requires a graphics device.");
            var canvas = GameObject.Find("Battlefield HUD").GetComponent<Canvas>();
            var scaler = canvas.GetComponent<CanvasScaler>();
            float originalScale = scaler.scaleFactor;
            var original = canvas.renderMode;
            int cameraMask = camera.cullingMask;
            canvas.renderMode = RenderMode.ScreenSpaceCamera;
            canvas.worldCamera = camera;
            canvas.planeDistance = camera.nearClipPlane + .1f;
            camera.cullingMask |= 1 << canvas.gameObject.layer;
            string folder = System.IO.Path.GetFullPath(System.IO.Path.Combine(Application.dataPath, "..", "..", "Reports"));
            System.IO.Directory.CreateDirectory(folder);
            try
            {
                MainMenuTestNavigation.Open();
                yield return null;
                Save("Main_Menu");
                Click("Settings");
                Save("Settings_Menu");
                Click("Close drawer");
                Click("Editors");
                Save("Editors_Menu");
                Click("Map Editor");
                yield return null;
                Click("Map editor Menu");
                Save("Map_Editor_Menu");
                Click("Map editor Return");
                Click("Scenario Editor");
                yield return null;
                Click("Map editor Menu");
                Save("Scenario_Editor_Menu");
                Click("Map editor Return");
                Click("Close drawer");
                Click("Battle saves");
                Save("Battle_Saves");
                Click("Close drawer");
                Click("Scenarios");
                Save("Scenarios_Menu");
                Click("Small");
                Click("Menu");
                Save("Tactical_Menu");
            }
            finally
            {
                canvas.renderMode = original;
                canvas.scaleFactor = scaler.scaleFactor = originalScale;
                camera.cullingMask = cameraMask;
            }

            void Save(string name)
            {
                canvas.scaleFactor = scaler.scaleFactor = 1.2f;
                capture.Save(System.IO.Path.Combine(folder, "AlphaStrike_UI_" + name + ".png"));
            }

            static void Click(string name)
            {
                var button = GameObject.Find(name)?.GetComponent<Button>();
                Assert.That(button, Is.Not.Null, name);
                button.onClick.Invoke();
            }
        }
#endif
    }
}
