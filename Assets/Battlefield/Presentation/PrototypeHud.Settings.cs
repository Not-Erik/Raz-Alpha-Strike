using System;
using System.Linq;
using UnityEngine;

namespace AlphaStrike.Battlefield
{
    internal sealed partial class PrototypeHud
    {
        private Func<TacticalSettings> playerSettings;
        private Action<Action<TacticalSettings>> updateSettings;
        private Action<int, int, FullScreenMode> previewDisplay;
        private Action<bool> confirmDisplay;
        private Action resetSettings;
        private Func<bool> displayPending;
        internal bool UsesMenuSoundtrack => HasMainMenu || HasOpenArmyBuilder || HasOpenDatabaseEditor ||
            HasOpenStrategicMap || HasOpenCampaignSetup;

        internal void ConfigureTacticalSettings(Func<TacticalSettings> state, Action<Action<TacticalSettings>> change,
            Action<int, int, FullScreenMode> preview, Action<bool> confirm, Action reset, Func<bool> pending) =>
            (playerSettings, updateSettings, previewDisplay, confirmDisplay, resetSettings, displayPending) =
                (state, change, preview, confirm, reset, pending);

        private void DrawBattleMenu()
        {
            drawerTitle.text = "Battle menu";
            if (HasTutorial)
            {
                SettingsRow("Objectives", "Objectives", () => SetDrawer(Drawer.Objectives));
                SettingsRow("Roster", "Roster", () => SetDrawer(Drawer.Roster));
                SettingsRow("Log", "Log", () => SetDrawer(Drawer.Log));
                SettingsRow("Exit lesson", "Exit lesson", ExitTutorial);
                return;
            }
            bool inCampaign = campaignBattleActive?.Invoke() == true;
            if (inCampaign) drawCampaignCheckpoint?.Invoke();
            else if (battleSaves != null)
                SettingsRow("Battle saves", "Battle saves", () => SetDrawer(Drawer.BattleSaves));
            SettingsRow("Objectives", "Objectives", () => SetDrawer(Drawer.Objectives));
            SettingsRow("Roster", "Roster", () => SetDrawer(Drawer.Roster));
            SettingsRow("Log", "Log", () => SetDrawer(Drawer.Log));
            SettingsRow("Battlefield help", "Tutorial help", ShowContextTutorial);
            SettingsRow("Settings", "Battle settings", () => SetDrawer(Drawer.Settings));
            if (!inCampaign)
            {
                DrawAutomationControls();
                SettingsRow("Return to Main Menu", "Return to Main Menu", () => SetDrawer(Drawer.LeaveBattle));
            }
        }

        private void DrawEditors()
        {
            if (openMapEditor != null) AddScenario("Map Editor", openMapEditor);
            if (openScenarioEditor != null)
                AddScenario(resumeScenarioEditor?.Invoke() == true ? "Return to Scenario Editor" : "Scenario Editor", openScenarioEditor);
            if (openDatabaseEditor != null) SettingsRow("Database Editor", "Database Editor", openDatabaseEditor);
        }

        private void DrawSettings()
        {
            if (!HasMainMenu)
            {
                SettingsRow("Gameplay", "Gameplay", () => SetDrawer(Drawer.Gameplay));
                return;
            }
            foreach (var page in new[] { Drawer.Display, Drawer.Visual, Drawer.Audio, Drawer.Camera, Drawer.Gameplay, Drawer.Controls })
                SettingsRow(page.ToString(), page.ToString(), () => SetDrawer(page));
            SettingsRow("Reset tactical settings", "Reset defaults", () => SetDrawer(Drawer.SettingsReset));
        }

        private void DrawDisplaySettings()
        {
            var data = playerSettings();
            if (displayPending())
            {
                Paragraph("Keep this display mode? Previous settings return after 15 seconds.");
                SettingsRow("Keep display changes", "Keep changes", () => confirmDisplay(true));
                SettingsRow("Revert display changes", "Revert", () => confirmDisplay(false));
                return;
            }
            SettingsRow("Display resolution", $"Resolution · {data.width} × {data.height}", () =>
            {
                var sizes = Screen.resolutions.Where(mode => mode.width >= 800 && mode.height >= 450)
                    .Select(mode => (mode.width, mode.height)).Append((1920, 1080)).Append((data.width, data.height))
                    .Distinct().OrderBy(size => size.Item1).ThenBy(size => size.Item2).ToArray();
                var next = sizes[(Array.IndexOf(sizes, (data.width, data.height)) + 1) % sizes.Length];
                previewDisplay(next.Item1, next.Item2, data.window);
                DrawDrawer();
            });
            SettingsRow("Display window mode", data.window == FullScreenMode.Windowed ? "Windowed" : "Borderless fullscreen", () =>
            {
                previewDisplay(data.width, data.height, data.window == FullScreenMode.Windowed ?
                    FullScreenMode.FullScreenWindow : FullScreenMode.Windowed);
                DrawDrawer();
            });
            Switch("VSync", data.vsync, x => x.vsync = !x.vsync);
            SettingsRow("Frame limit", $"FPS limit · {(data.fps < 0 ? "Unlimited" : data.fps.ToString())}", () => Change(x =>
            {
                var limits = new[] { 30, 60, 90, 120, 144, 240, -1 };
                x.fps = limits[(Array.IndexOf(limits, x.fps) + 1) % limits.Length];
            }));
        }

        private void DrawVisualSettings()
        {
            var state = playerSettings();
            SettingsRow("Performance preset", "Performance preset", () => Change(x =>
            { x.shadows = x.parallax = x.particles = false; x.renderScale = .8f; x.msaa = 1; }));
            SettingsRow("Balanced preset", "Balanced preset", () => Change(x =>
            { x.shadows = x.parallax = x.particles = true; x.renderScale = 1; x.msaa = 1; }));
            SettingsRow("Quality preset", "Quality preset", () => Change(x =>
            { x.shadows = x.parallax = x.particles = true; x.renderScale = 1; x.msaa = 4; }));
            Switch("Shadows", state.shadows, x => x.shadows = !x.shadows);
            SettingsRow("Antialiasing", state.msaa == 1 ? "Antialiasing · Off" : $"Antialiasing · {state.msaa}× MSAA",
                () => Change(x => x.msaa = x.msaa >= 8 ? 1 : x.msaa * 2));
            Step("Render scale", state.renderScale, .05f, .65f, 1.25f, (x, value) => x.renderScale = value);
            Switch("Parallax", state.parallax, x => x.parallax = !x.parallax);
            Switch("Unit outlines", state.outlines, x => x.outlines = !x.outlines);
            Switch("Particles", state.particles, x => x.particles = !x.particles);
        }

        private void DrawAudioSettings()
        {
            var state = playerSettings();
            Switch("Mute", state.muted, x => x.muted = !x.muted);
            Step("Master volume", state.master, .1f, 0, 1, (x, value) => x.master = value);
            Step("Music volume", state.music, .1f, 0, 1, (x, value) => x.music = value);
            Step("SFX volume", state.sfx, .1f, 0, 1, (x, value) => x.sfx = value);
            Step("Interface volume", state.ui, .1f, 0, 1, (x, value) => x.ui = value);
            Switch("Mute music", state.musicMuted, x => x.musicMuted = !x.musicMuted);
            Switch("Mute SFX", state.sfxMuted, x => x.sfxMuted = !x.sfxMuted);
            Switch("Mute interface", state.uiMuted, x => x.uiMuted = !x.uiMuted);
            SettingsRow("Menu soundtrack", state.menuTrack == 0 ? "I Knew a Guy" : "Smooth Jazz 120 BPM",
                () => Change(x => x.menuTrack = 1 - x.menuTrack));
            Step("Combat crossfade", state.crossfade, .5f, .5f, 6, (x, value) => x.crossfade = value,
                value => $"Crossfade · {value:0.0} s");
        }

        private void DrawCameraSettings()
        {
            var state = playerSettings();
            Step("Pan speed", state.pan, .25f, .25f, 3, (x, value) => x.pan = value);
            Step("Rotation speed", state.rotation, .25f, .25f, 3, (x, value) => x.rotation = value);
            Step("Zoom speed", state.zoom, .25f, .25f, 3, (x, value) => x.zoom = value);
            Step("Pointer sensitivity", state.pointer, .25f, .25f, 3, (x, value) => x.pointer = value);
        }

        private void Step(string label, float value, float step, float min, float max, Action<TacticalSettings, float> apply,
            Func<float, string> format = null)
        {
            var decrement = AddButton(label + " decrease", "−", () => Change(state => apply(state,
                Mathf.Clamp(value - step, min, max))), 0, .18f);
            decrement.interactable = value > min + .0001f;
            var readout = HudWidgets.Label(drawerContent, label, format?.Invoke(value) ?? $"{label} · {value * 100:0}%", 15);
            readout.alignment = TMPro.TextAlignmentOptions.Midline;
            float inner = drawerWidth - 16;
            HudWidgets.Place(readout.rectTransform, inner * .19f, drawerCursor, inner * .62f, DrawerButtonHeight);
            drawerRows.Add(readout.rectTransform);
            var increment = AddButton(label + " increase", "+", () => Change(state => apply(state,
                Mathf.Clamp(value + step, min, max))), .81f, .18f);
            increment.interactable = value < max - .0001f;
            drawerCursor += DrawerButtonHeight + 4;
        }

        private void Switch(string label, bool value, Action<TacticalSettings> apply) =>
            SettingsRow(label, $"{label} · {(value ? "On" : "Off")}", () => Change(apply));

        private void Change(Action<TacticalSettings> apply)
        {
            updateSettings(apply);
            DrawDrawer();
        }

        private void SettingsRow(string name, string title, Action action)
        {
            AddButton(name, title, action);
            drawerCursor += DrawerButtonHeight + 4;
        }

        private Drawer ParentMenu(Drawer page) => page switch
        {
            Drawer.Editors or Drawer.Settings or Drawer.Credits or Drawer.ExitConfirm or Drawer.Scenarios or Drawer.LoadGame or Drawer.Tutorials =>
                HasMainMenu ? Drawer.Main : Drawer.Menu,
            Drawer.TutorialCategory => Drawer.Tutorials,
            Drawer.BattleSaves => HasMainMenu ? Drawer.LoadGame : Drawer.Menu,
            Drawer.CampaignSaves => Drawer.LoadGame,
            Drawer.ScenarioCategory => Drawer.Scenarios,
            Drawer.AiScenarioCategory => Drawer.ScenarioCategory,
            Drawer.LeaveBattle => Drawer.Menu,
            Drawer.Display or Drawer.Visual or Drawer.Audio or Drawer.Camera or Drawer.Gameplay or Drawer.Controls or Drawer.SettingsReset => Drawer.Settings,
            _ => Drawer.None
        };

        internal void RefreshDisplayConfirmation()
        {
            if (open == Drawer.Display) DrawDrawer();
        }
    }
}
