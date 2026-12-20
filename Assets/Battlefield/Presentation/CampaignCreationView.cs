using System;
using System.Globalization;
using System.Linq;
using System.Threading.Tasks;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace AlphaStrike.Battlefield
{
    internal sealed class CampaignCreationView
    {
        private readonly RectTransform root, panel;
        private readonly HudText status, era;
        private readonly TMP_InputField company, month, treasury;
        private readonly Button career, faction, system, survival, scope, next, presets, load;
        private readonly Task<StrategicAtlas> atlas;
        private readonly LocalUnitDatabase catalog;
        private readonly StrategicHistoryPolicy history;
        private readonly CampaignFileStore store;
        private readonly Action<CampaignStart> editRoster;
        private readonly Action<CampaignState, Task<StrategicAtlas>> resume;
        private readonly Action back;
        private CampaignCreation service;
        private RectTransform popup;
        private string factionId, systemId, message;
        private CampaignCareer careerValue;
        private CommanderSurvival survivalValue;
        private bool eraWide, settled;
        private float width, height, touch;

        internal bool IsOpen => root.gameObject.activeSelf;
        internal CampaignCreation Service => service;
        internal Task<StrategicAtlas> Atlas => atlas;

        internal CampaignCreationView(RectTransform parent, LocalUnitDatabase catalog, CampaignFileStore store,
            Task<StrategicAtlas> atlas, Action<CampaignStart> editRoster, Action<CampaignState, Task<StrategicAtlas>> resume,
            Action back)
        {
            this.catalog = catalog;
            this.store = store;
            this.atlas = atlas;
            this.editRoster = editRoster;
            this.resume = resume;
            this.back = back;
            history = new() { LatestCampaignStart = StrategicLocalSettings.Load().LatestCampaignStart };
            root = HudWidgets.Rect(parent, "Campaign creation");
            HudWidgets.Fill(root);
            HudWidgets.Surface(root, HudWidgets.Background);

            var header = HudWidgets.Rect(root, "Campaign setup header");
            header.anchorMin = new Vector2(0, 1);
            header.anchorMax = Vector2.one;
            header.pivot = new Vector2(0, 1);
            header.sizeDelta = new Vector2(0, 43);
            HudWidgets.Surface(header, HudWidgets.Title);
            Put(HudWidgets.Label(header, "Campaign header", "Campaign", 22).rectTransform, 12, 0, 205, 43);
            var close = HudWidgets.Button(header, "Exit campaign setup", "Return", back);
            HudWidgets.Anchor((RectTransform)close.transform, 1, 1);
            Put(close, -9, 5, 92, 33);
            load = HudWidgets.Button(header, "Open saved campaigns", "Load campaign", LoadCampaign);
            HudWidgets.Anchor((RectTransform)load.transform, 1, 1);
            Put(load, -106, 5, 133, 33);

            panel = HudWidgets.Rect(root, "Create a company");
            HudWidgets.Anchor(panel, .5f, .5f);
            HudWidgets.Surface(panel, HudWidgets.Graphite);

            var title = HudWidgets.Rect(panel, "Company title");
            HudWidgets.Surface(title, HudWidgets.Title);
            Put(title, 0, 0, 540, 38);
            Put(HudWidgets.Label(title, "New campaign title", "Create a company", 20).rectTransform, 9, 0, 510, 38);
            company = Field("Company name", "Name your company", 48, "", 60);
            month = Field("Starting month", "YYYY-MM", 86, "3061-01", 7, 160);
            presets = HudWidgets.Button(panel, "Campaign era presets", "Era presets", PickEra);
            Put(presets, 317, 86, 215, 32);
            era = HudWidgets.Label(panel, "Selected era", "", 14, HudWidgets.Secondary);
            Put(era.rectTransform, 156, 120, 376, 22);

            career = Choice("Career", 145, () => Pick("Career", Enum.GetNames(typeof(CampaignCareer))
                .Select(value => (value, value)), careerValue.ToString(), key => careerValue = Enum.Parse<CampaignCareer>(key)));
            faction = Choice("Starting faction", 183, () => Pick("Starting faction", service.Factions(Month, careerValue),
                factionId, key => { factionId = key; systemId = null; }));
            system = Choice("Starting system", 221, PickSystem);
            treasury = Field("Treasury (C-Bills)", "Whole C-Bills", 259, CampaignCreation.DefaultTreasury.ToString(CultureInfo.InvariantCulture), 19);
            survival = Choice("Commander survival", 297, () => Pick("Commander survival",
                new[] { ("Protected", "Protected · death becomes injury"), ("Permadeath", "Permadeath · death ends campaign") },
                survivalValue.ToString(), key => survivalValue = Enum.Parse<CommanderSurvival>(key)));
            scope = Choice("Starting units", 335, () => { eraWide = !eraWide; Refresh(); });

            status = HudWidgets.Label(panel, "Campaign setup status", "", 14, HudWidgets.Secondary);
            status.richText = false;
            status.textWrappingMode = TextWrappingModes.Normal;
            Put(status.rectTransform, 9, 374, 364, 43);
            next = HudWidgets.Button(panel, "Choose campaign force", "Starting force", () =>
            {
                if (service.Block(Settings) == null) editRoster(Settings);
            }, HudWidgets.Amber);
            Put(next, 385, 382, 147, 33);
            Refresh();
        }

        internal void Layout(float w, float h, float t)
        {
            (width, height, touch) = (w, h, Mathf.Clamp(t, 32, 42));
            float scale = Mathf.Min(1, (w - 20) / 540, (h - 55) / 425);
            panel.sizeDelta = new Vector2(540, 425);
            panel.anchoredPosition = new Vector2(0, -19);
            panel.localScale = Vector3.one * scale;
            ClosePopup();
        }

        internal void Resize(float w, float h, float t)
        {
            if (w != width || h != height || Mathf.Clamp(t, 32, 42) != touch) Layout(w, h, t);
        }

        internal void Show(bool visible)
        {
            root.gameObject.SetActive(visible);
            if (visible) { root.SetAsLastSibling(); Refresh(); }
        }

        internal void Dispose()
        {
            root.gameObject.SetActive(false);
            UnityEngine.Object.Destroy(root.gameObject);
        }

        internal void Tick(bool input)
        {
            if (!settled && atlas.IsCompleted)
            {
                settled = true;
                if (atlas.IsCompletedSuccessfully && catalog != null)
                    service = new CampaignCreation(catalog, atlas.Result, history);
                if (atlas.IsFaulted) message = atlas.Exception?.GetBaseException().Message;
                Refresh();
            }
            if (input && !EditorHistoryInput.Typing && UnityEngine.InputSystem.Keyboard.current?.escapeKey.wasPressedThisFrame == true)
            {
                if (popup != null) ClosePopup();
                else back();
            }
        }

        private int Month => DateTime.TryParseExact(month.text.Trim(), "yyyy-MM", CultureInfo.InvariantCulture,
            DateTimeStyles.None, out var date) ? date.Year * 100 + date.Month : 0;

        private CampaignStart Settings => new(company.text, Month, careerValue, factionId, systemId,
            long.TryParse(treasury.text.Trim(), NumberStyles.None, CultureInfo.InvariantCulture, out long amount) ? amount : -1,
            survivalValue, eraWide);

        private void Refresh()
        {
            var options = service?.Factions(Month, careerValue).ToArray();
            if (options != null && !options.Any(row => row.Key == factionId))
            {
                factionId = careerValue == CampaignCareer.Mercenary && options.Any(row => row.Key == CampaignCreation.MercenaryFaction)
                    ? CampaignCreation.MercenaryFaction : null;
                systemId = null;
            }
            var worlds = service?.Systems(Month, careerValue, factionId);
            var selected = worlds?.FirstOrDefault(world => world.Id == systemId);
            if (selected == null) systemId = null;
            era.text = catalog?.EraForYear(Month / 100) is string eraId ? "Era · " + eraId : "No verified era";
            Caption(career, careerValue.ToString());
            Caption(faction, options?.FirstOrDefault(row => row.Key == factionId).Label ?? "Choose faction");
            Caption(system, selected?.NameAt(CampaignCalendar.FirstDay(Month)) ?? "Choose system");
            Caption(survival, survivalValue == CommanderSurvival.Protected ? "Protected · death becomes injury" : "Permadeath · death ends campaign");
            Caption(scope, eraWide ? "Era-wide availability" : "Historical faction availability");
            faction.interactable = options?.Length > 0;
            system.interactable = worlds?.Count > 0;
            presets.interactable = service != null;
            load.interactable = atlas.IsCompletedSuccessfully;
            string issue = service?.Block(Settings);
            next.interactable = service != null && issue == null;
            status.text = message ?? (service == null ?
                !settled ? "Loading local strategic data…" : "The private unit catalog is required to create a campaign." :
                options?.Length == 0 && service.DateBlock(Month) == null ? "No verified starting factions for this date and career." :
                issue ?? "Scale 1 · 100 Combat PV · 4 capacity · Reputation +1");
        }

        private void PickEra()
        {
            var dates = StrategicMapView.LoadHistoricalPresets()
                .Where(preset => service.DateBlock(preset.Date / 100) == null)
                .GroupBy(preset => preset.Date / 100).Select(group => group.First());
            Pick("Starting era", dates.Select(preset => (preset.Date.ToString(CultureInfo.InvariantCulture),
                $"{preset.Date / 10000} · {preset.Label}")), null, key =>
                {
                    month.SetTextWithoutNotify(StrategicDate.Label(int.Parse(key, CultureInfo.InvariantCulture))[..7]);
                });
        }

        private void PickSystem()
        {
            int date = CampaignCalendar.FirstDay(Month);
            Pick("Starting system", service.Systems(Month, careerValue, factionId).Select(world =>
            {
                var name = world.NameAt(date);
                var aliases = world.Names.Where(alias => !alias.Equals(name, StringComparison.OrdinalIgnoreCase));
                var label = string.Join(" / ", aliases.Prepend(name));
                return (world.Id, label);
            }), systemId, key => systemId = key);
        }

        private void LoadCampaign()
        {
            try
            {
                var entries = store.Entries().ToArray();
                if (entries.Length == 0) { message = "No local campaigns saved."; Refresh(); return; }
                Pick("Saved campaign", entries.Select(entry => (entry.Id.ToString(), entry.Label)), null, key =>
                {
                    var state = store.Load(Guid.Parse(key));
                    if (!atlas.Result.Systems.TryGetValue(state.LocationSystemId, out var world) || world.Connector)
                        throw new System.IO.InvalidDataException("The saved campaign’s current system is unavailable in the local atlas.");
                    resume(state, atlas);
                });
            }
            catch (Exception error) when (ArmyLibrary.FileError(error)) { message = error.Message; Refresh(); }
        }

        private void Pick(string title, System.Collections.Generic.IEnumerable<(string Key, string Label)> entries,
            string current, Action<string> choose)
        {
            ClosePopup();
            popup = HudChoicePopup.Open(root, width, height, touch, title, entries, current, (key, _) =>
            {
                ClosePopup();
                message = null;
                try { choose(key); }
                catch (Exception error) when (ArmyLibrary.FileError(error)) { message = error.Message; }
                Refresh();
            }, ClosePopup);
        }

        private void ClosePopup()
        {
            if (popup == null) return;
            popup.gameObject.SetActive(false);
            UnityEngine.Object.Destroy(popup.gameObject);
            popup = null;
        }

        private TMP_InputField Field(string caption, string hint, float y, string text, int max, float w = 376)
        {
            Label(caption, y);
            var field = HudWidgets.Input(panel, caption, hint);
            Put(field, 156, y, w, 32);
            field.characterLimit = max;
            field.SetTextWithoutNotify(text);
            field.onValueChanged.AddListener(_ => { message = null; Refresh(); });
            return field;
        }

        private Button Choice(string caption, float y, Action action)
        {
            Label(caption, y);
            var button = HudWidgets.Button(panel, caption, "", action);
            Put(button, 156, y, 376, 32);
            return button;
        }

        private void Label(string value, float y) =>
            Put(HudWidgets.Label(panel, value + " label", value, 14, HudWidgets.Secondary).rectTransform, 10, y, 142, 32);

        private static void Caption(Button button, string value) => button.GetComponentInChildren<HudText>().text = value;
        private static void Put(Component item, float x, float y, float w, float h) =>
            HudWidgets.Place((RectTransform)item.transform, x, y, w, h);
    }
}
