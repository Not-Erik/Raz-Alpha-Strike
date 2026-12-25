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
        private RectTransform mainHome;
        private const float MainWidth = 304, MainHeight = 533;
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
            mainHome.gameObject.SetActive(true);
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
            HudWidgets.Surface(mainPanel, new Color32(25, 26, 29, 222));
            mainHome = HudWidgets.Rect(mainPanel, "Main menu home");
            HudWidgets.Fill(mainHome);
            var name = HudWidgets.Label(mainHome, "Game title", "ALPHA STRIKE", 29);
            HudWidgets.Place(name.rectTransform, 12, 5, MainWidth - 24, 42);
            name.characterSpacing = 3;

            int row = 0;
            continueButton = Command("Continue", "Continue", ContinueLatest);
            continueButton.GetComponentInChildren<HudText>().color = HudWidgets.Amber;
            Command("Open campaign setup", "Campaign", OpenCampaignSetup);
            Command("Custom Battle", "Custom Battle", OpenCustomBattle);
            Command("Scenarios", "Scenarios", () => SetDrawer(Drawer.Scenarios));
            Command("Tutorials", "Tutorials", OpenTutorials);
            Command("Load Game", "Load Game", () => SetDrawer(Drawer.LoadGame));
            Command("Army Builder", "Army Builder", OpenArmyBuilder);
            Command("Strategic Map", "Strategic Map", () => OpenStrategicMap());
            Command("Editors", "Editors", () => SetDrawer(Drawer.Editors));
            Command("Settings", "Settings", () => SetDrawer(Drawer.Settings));
            Command("Credits", "Credits", () => SetDrawer(Drawer.Credits));
            Command("Exit game", "Exit", () => SetDrawer(Drawer.ExitConfirm));
            mainMenuStatus = HudWidgets.Label(mainHome, "Main menu status", "", 14, HudWidgets.Secondary);
            HudWidgets.Place(mainMenuStatus.rectTransform, 12, 485, MainWidth - 24, 44);

            Button Command(string id, string label, Action action)
            {
                var button = HudWidgets.Button(mainHome, id, label, action);
                HudWidgets.Place((RectTransform)button.transform, 12, 51 + row++ * 36, MainWidth - 24, 32);
                FormatMainCaption(button);
                return button;
            }
        }

        private static void FormatMainCaption(Button button)
        {
            var caption = button.GetComponentInChildren<HudText>();
            caption.fontSize = 16;
            caption.alignment = TextAlignmentOptions.MidlineLeft;
            caption.textWrappingMode = TextWrappingModes.NoWrap;
            caption.overflowMode = TextOverflowModes.Ellipsis;
            caption.rectTransform.offsetMin = new Vector2(8, 2);
            caption.rectTransform.offsetMax = new Vector2(-8, -2);
        }

        private void LayoutMainMenu()
        {
            if (!HasMainMenu) return;
            float scale = Mathf.Clamp(Mathf.Min((height - 24) / MainHeight, (width - 24) / MainWidth), .2f, 1f);
            mainPanel.localScale = new Vector3(scale, scale, 1);
            mainPanel.sizeDelta = new Vector2(MainWidth, MainHeight);
            float inset = Mathf.Min(Mathf.Clamp(width * .045f, 12, 64), Mathf.Max(4, width - MainWidth * scale - 8));
            mainPanel.anchoredPosition = new Vector2(-inset, 0);
        }

        private string campaignLoadIssue;
        private Guid? pendingCampaignSlot;
        private System.Threading.Tasks.Task<StrategicAtlas> pendingCampaignAtlas;
        private Queue<(DateTime Time, string Battle, Guid? Campaign)> continueCandidates;
        internal Func<System.Threading.Tasks.Task<StrategicAtlas>> CampaignAtlasForSave { get; set; } = StrategicMapView.StartAtlasLoad;

        private void DrawCampaignSaves()
        {
            drawerTitle.text = "Campaign Saves";
            campaignStore ??= CampaignFileStore.ForPlayer();
            if (campaignLoadIssue != null) Paragraph(campaignLoadIssue);
            if (pendingCampaignSlot.HasValue)
            {
                Paragraph("Checking the saved campaign against the local atlas…");
                return;
            }
            try
            {
                var saves = campaignStore.Entries().ToArray();
                if (saves.Length == 0) Paragraph("No saved campaigns.");
                foreach (var entry in saves)
                    SettingsRow("Load campaign " + entry.Id, entry.Label, () =>
                    {
                        campaignLoadIssue = null;
                        pendingCampaignSlot = entry.Id;
                        pendingCampaignAtlas = CampaignAtlasForSave();
                        DrawDrawer();
                    });
            }
            catch (Exception error) when (ArmyLibrary.FileError(error)) { Paragraph(error.Message); }
        }

        internal void TickMainMenu()
        {
            if (open is not (Drawer.Main or Drawer.CampaignSaves) || pendingCampaignSlot is not Guid id ||
                pendingCampaignAtlas?.IsCompleted != true) return;
            var atlas = pendingCampaignAtlas;
            pendingCampaignSlot = null;
            pendingCampaignAtlas = null;
            try
            {
                if (!atlas.IsCompletedSuccessfully)
                    throw new System.IO.InvalidDataException("Local strategic data unavailable.",
                        atlas.Exception?.GetBaseException());
                var state = campaignStore.Load(id);
                if (!atlas.Result.Systems.TryGetValue(state.LocationSystemId, out var world) || world.Connector)
                    throw new System.IO.InvalidDataException("The campaign’s current system is unavailable in the local atlas.");
                ResumeCampaign(state, atlas);
            }
            catch (Exception error) when (ArmyLibrary.FileError(error))
            {
                if (open == Drawer.Main) TryNextSave();
                else { campaignLoadIssue = error.Message; DrawDrawer(); }
            }
        }

        private (DateTime Time, string Battle, Guid? Campaign)[] RecentSaves()
        {
            var result = new List<(DateTime Time, string Battle, Guid? Campaign)>();
            if (battleSaves != null)
                foreach (var slot in ReadSaves())
                    result.Add((slot.Utc, slot.Name, null));
            campaignStore ??= CampaignFileStore.ForPlayer();
            try
            {
                foreach (var entry in campaignStore.RecentFiles())
                    result.Add((entry.Utc, null, entry.Id));
            }
            catch (Exception error) when (ArmyLibrary.FileError(error)) { }
            return result.OrderByDescending(item => item.Time).ToArray();
        }

        private void ContinueLatest()
        {
            if (continueCandidates != null) return;
            continueCandidates = new Queue<(DateTime Time, string Battle, Guid? Campaign)>(RecentSaves());
            TryNextSave();
        }

        private void TryNextSave()
        {
            while (continueCandidates.TryDequeue(out var candidate))
            {
                try
                {
                    if (candidate.Campaign is Guid id)
                    {
                        pendingCampaignAtlas = CampaignAtlasForSave();
                        pendingCampaignSlot = id;
                        mainMenuStatus.text = "Checking the saved campaign against the local atlas…";
                        continueButton.interactable = false;
                        return;
                    }
                    if (loadBattle(candidate.Battle) != null) continue;
                    SetDrawer(Drawer.None);
                    return;
                }
                catch (Exception error) when (ArmyLibrary.FileError(error)) { }
            }
            continueCandidates = null;
            continueButton.interactable = true;
            mainMenuStatus.text = "No compatible save could be opened. Check Load Game.";
        }
    }
}
