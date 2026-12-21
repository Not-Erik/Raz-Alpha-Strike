using System;
using System.Collections.Generic;
using System.Linq;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace AlphaStrike.Battlefield
{
    internal sealed partial class PrototypeHud
    {
        private RectTransform mainMenu, mainPanel;
        private HudText mainMenuStatus;
        private Button continueButton;
        private CanvasGroup mainCommands;
        private Action leaveBattleForMain;
        internal bool HasMainMenu => mainMenu != null && mainMenu.gameObject.activeSelf;

        internal void ConfigureMainMenu(Action leaveBattle) => leaveBattleForMain = leaveBattle;

        internal void OpenMainMenu() => SetDrawer(Drawer.Main);

        private void ShowMainMenu()
        {
            if (Application.isPlaying && !Application.isEditor &&
                !Environment.GetCommandLineArgs().Contains("--benchmark-strategic-map"))
                StrategicAtlasCache.Preload();
            if (mainMenu == null) CreateMainMenu();
            mainMenu.gameObject.SetActive(true);
            mainCommands.interactable = mainCommands.blocksRaycasts = true;
            mainMenuStatus.text = "";
            continueButton.interactable = RecentSaves().Length != 0;
            LayoutMainMenu();
        }

        private void CreateMainMenu()
        {
            mainMenu = HudWidgets.Rect(canvasRect, "Main Menu");
            HudWidgets.Fill(mainMenu);
            mainMenu.SetSiblingIndex(drawer.GetSiblingIndex());
            HudWidgets.Surface(mainMenu, new Color32(24, 25, 27, 255));

            if (Resources.Load<Texture2D>("MainMenuArtwork") is Texture2D artwork)
            {
                var art = HudWidgets.Rect(mainMenu, "Main menu illustration");
                var graphic = art.gameObject.AddComponent<RawImage>();
                graphic.texture = artwork;
                graphic.raycastTarget = false;
                var aspect = art.gameObject.AddComponent<AspectRatioFitter>();
                aspect.aspectMode = AspectRatioFitter.AspectMode.FitInParent;
                aspect.aspectRatio = artwork.width / (float)artwork.height;
            }

            mainPanel = HudWidgets.Rect(mainMenu, "Main menu commands");
            HudWidgets.Anchor(mainPanel, 1, .5f);
            HudWidgets.Surface(mainPanel, new Color32(29, 30, 33, 236));
            mainCommands = mainPanel.gameObject.AddComponent<CanvasGroup>();
            var title = HudWidgets.Rect(mainPanel, "Main menu title bar");
            HudWidgets.Place(title, 0, 0, 354, 72);
            HudWidgets.Surface(title, HudWidgets.Title);
            var name = HudWidgets.Label(title, "Game title", "ALPHA STRIKE", 42);
            HudWidgets.Place(name.rectTransform, 16, 0, 322, 72);
            name.characterSpacing = 4;

            Section("OPERATIONS", 84);
            continueButton = Command("Continue", "Continue", ContinueLatest, 16, 108, 322);
            continueButton.GetComponentInChildren<HudText>().color = HudWidgets.Amber;
            Command("Open campaign setup", "Campaign", OpenCampaignSetup, 16, 148);
            Command("Battle saves", "Battle saves", () => SetDrawer(Drawer.BattleSaves), 181, 148);
            Command("Skirmish", "Skirmish", () => openTacticalBuilder(TacticalMode.Skirmish), 16, 188);
            Command("Sandbox", "Sandbox", () => openTacticalBuilder(TacticalMode.Sandbox), 181, 188);
            Command("Scenarios", "Scenarios", () => SetDrawer(Drawer.Scenarios), 16, 228);
            Command("Strategic Map", "Strategic Map", () => OpenStrategicMap(), 181, 228);

            Section("TOOLS", 278);
            Command("Army Builder", "Army Builder", OpenArmyBuilder, 16, 302);
            Command("Unit Browser", "Unit Browser", OpenUnitBrowser, 181, 302);
            Command("Editors", "Editors", () => SetDrawer(Drawer.Editors), 16, 342);
            Command("Settings", "Settings", () => SetDrawer(Drawer.Settings), 181, 342);
            Command("Credits", "Credits", () => SetDrawer(Drawer.Credits), 16, 382);
            Command("Exit game", "Exit", () => SetDrawer(Drawer.ExitConfirm), 181, 382);
            mainMenuStatus = HudWidgets.Label(mainPanel, "Main menu status", "", 14, HudWidgets.Secondary);
            HudWidgets.Place(mainMenuStatus.rectTransform, 16, 423, 322, 41);

            void Section(string label, int y)
            {
                var section = HudWidgets.Label(mainPanel, label, label, 12, HudWidgets.Secondary);
                section.characterSpacing = 4;
                HudWidgets.Place(section.rectTransform, 16, y, 322, 20);
            }

            Button Command(string id, string label, Action action, int x, int y, int w = 157)
            {
                var button = HudWidgets.Button(mainPanel, id, label, action);
                HudWidgets.Place((RectTransform)button.transform, x, y, w, 35);
                var caption = button.GetComponentInChildren<HudText>();
                caption.alignment = TextAlignmentOptions.MidlineLeft;
                HudWidgets.Fill(caption.rectTransform, 9);
                return button;
            }
        }

        private void LayoutMainMenu()
        {
            if (!HasMainMenu) return;
            float scale = Mathf.Min(1, (height - 28) / 478, (width - 28) / 354);
            mainPanel.localScale = new Vector3(scale, scale, 1);
            mainPanel.sizeDelta = new Vector2(354, 478);
            float inset = Mathf.Min(Mathf.Clamp(width * .045f, 12, 64), width - 354 * scale - 12);
            mainPanel.anchoredPosition = new Vector2(-inset, 0);
        }

        private (DateTime Time, Func<string> Open)[] RecentSaves()
        {
            var result = new List<(DateTime Time, Func<string> Open)>();
            if (battleSaves != null)
                foreach (var slot in ReadSaves())
                    result.Add((slot.Utc, () => loadBattle(slot.Name)));
            campaignStore ??= CampaignFileStore.ForPlayer();
            try
            {
                foreach (var entry in campaignStore.RecentFiles())
                    result.Add((entry.Utc, () =>
                    {
                        var state = campaignStore.Load(entry.Id);
                        ResumeCampaign(state, StrategicMapView.StartAtlasLoad());
                        return null;
                    }));
            }
            catch (Exception error) when (ArmyLibrary.FileError(error)) { }
            return result.OrderByDescending(item => item.Time).ToArray();
        }

        private void ContinueLatest()
        {
            foreach (var candidate in RecentSaves())
            {
                try
                {
                    if (candidate.Open() != null) continue;
                    SetDrawer(Drawer.None);
                    return;
                }
                catch (Exception error) when (ArmyLibrary.FileError(error)) { }
            }
            mainMenuStatus.text = "No compatible save could be opened. Check Battle saves or Campaign.";
        }
    }
}
