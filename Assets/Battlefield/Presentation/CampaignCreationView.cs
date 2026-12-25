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
        private readonly Button career, faction, location, survival, scope, next, presets;
        private readonly Task<StrategicAtlas> atlas;
        private readonly LocalUnitDatabase catalog;
        private readonly StrategicHistoryPolicy history;
        private readonly Action<CampaignStart> editRoster;
        private readonly Action back;
        private CampaignCreation service;
        private RectTransform popup;
        private readonly System.Random random = PilotRandomizer.CreateRandom();
        private string factionId = CampaignCreation.MercenaryFaction, territoryId, message;
        private CampaignStart resolved;
        private CampaignCareer careerValue;
        private CommanderSurvival survivalValue;
        private bool eraWide, settled;
        private float width, height, touch;

        internal bool IsOpen => root.gameObject.activeSelf;
        internal CampaignCreation Service => service;
        internal Task<StrategicAtlas> Atlas => atlas;

        internal CampaignCreationView(RectTransform parent, LocalUnitDatabase catalog,
            Task<StrategicAtlas> atlas, Action<CampaignStart> editRoster,
            Action back)
        {
            this.catalog = catalog;
            this.atlas = atlas;
            this.editRoster = editRoster;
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

            panel = HudWidgets.Rect(root, "Create a company");
            HudWidgets.Anchor(panel, .5f, .5f);
            HudWidgets.Surface(panel, HudWidgets.Graphite);

            var title = HudWidgets.Rect(panel, "Company title");
            HudWidgets.Surface(title, HudWidgets.Title);
            Put(title, 0, 0, 540, 38);
            Put(HudWidgets.Label(title, "New campaign title", "Create a company", 20).rectTransform, 9, 0, 510, 38);
            company = Field("Company name", "Name your company", 48, "", 60);
            company.textViewport.offsetMax = new Vector2(-36, -2);
            var dice = HudWidgets.Button(company.transform, "Random company name", "", RandomizeName, label: false);
            Put(dice, 344, 0, 32, 32);
            HudIconGraphic.Create((RectTransform)dice.transform, HudIcon.Initiative, 17).raycastTarget = false;
            HudIcons.Hint(dice.targetGraphic, "Generate a company name", hint =>
            {
                if (hint == null) Refresh();
                else status.text = hint;
            });
            month = Field("Starting month", "YYYY-MM", 86, "3061-01", 7, 160);
            presets = HudWidgets.Button(panel, "Campaign era presets", "Era presets", PickEra);
            Put(presets, 317, 86, 215, 32);
            era = HudWidgets.Label(panel, "Selected era", "", 14, HudWidgets.Secondary);
            Put(era.rectTransform, 156, 120, 376, 22);

            career = Choice("Career", 145, () => Pick("Career", Enum.GetNames(typeof(CampaignCareer))
                .Select(value => (value, value)), careerValue.ToString(), key =>
                {
                    var choice = Enum.Parse<CampaignCareer>(key);
                    if (choice == careerValue) return;
                    careerValue = choice;
                    factionId = choice == CampaignCareer.Mercenary ? CampaignCreation.MercenaryFaction : null;
                    territoryId = null;
                    resolved = default;
                }));
            faction = Choice("Starting faction", 183, () => Pick("Starting faction",
                service.Territories(Month, CampaignCareer.Military), factionId, key =>
                {
                    if (key != factionId) resolved = default;
                    factionId = key;
                }));
            location = Choice("Starting location", 221, () => Pick("Starting location",
                service.Territories(Month, CampaignCareer.Mercenary).Prepend(((string)null, "Random")), territoryId, key =>
                {
                    if (key != territoryId) resolved = default;
                    territoryId = key;
                }));
            HudIcons.Hint(location.targetGraphic,
                "Mercenaries need a verified medium or larger hiring hall. Random draws from all eligible worlds.",
                hint =>
                {
                    if (hint == null) Refresh();
                    else if (careerValue == CampaignCareer.Mercenary && location.interactable) status.text = hint;
                });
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
                if (service == null || service.SetupBlock(Settings) != null) return;
                resolved = service.Resolve(Settings, random);
                editRoster(resolved);
            }, HudWidgets.Amber);
            Put(next, 385, 382, 147, 33);
            RandomizeName();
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

        private void RandomizeName()
        {
            string[] names = { "Ash", "Black", "Copper", "Crimson", "Dawn", "Frost", "Iron", "Jade",
                "Night", "Obsidian", "Red", "Silver", "Storm", "Thunder", "Violet", "Winter" };
            string[] units = { "Blades", "Dragoons", "Falcons", "Guard", "Hawks", "Hounds", "Lancers", "Lions",
                "Rangers", "Ravens", "Reavers", "Sabers", "Scouts", "Sentinels", "Spearheads", "Wardens" };
            string name;
            do name = names[random.Next(names.Length)] + " " + units[random.Next(units.Length)];
            while (name == company.text);
            company.text = name;
        }

        private CampaignStart Settings => new(company.text, Month, careerValue, factionId,
            resolved.Territory ?? (careerValue == CampaignCareer.Military ? factionId : territoryId), resolved.System,
            long.TryParse(treasury.text.Trim(), NumberStyles.None, CultureInfo.InvariantCulture, out long amount) ? amount : -1,
            survivalValue, eraWide);

        private void Refresh()
        {
            if (resolved.Month != Month) resolved = default;
            bool military = careerValue == CampaignCareer.Military;
            var options = service?.Territories(Month, careerValue).ToArray();
            if (military && options != null && !options.Any(row => row.Key == factionId)) factionId = null;
            era.text = catalog?.EraForYear(Month / 100) is string eraId ? "Era · " + eraId : "No verified era";
            Caption(career, careerValue.ToString());
            Caption(faction, military ? options?.FirstOrDefault(row => row.Key == factionId).Label ?? "Choose faction" : "Mercenary");
            Caption(location, military ? "Automatic · faction territory" : territoryId == null ? "Random" :
                options?.FirstOrDefault(row => row.Key == territoryId).Label ?? "Unavailable · choose another territory");
            Caption(survival, survivalValue == CommanderSurvival.Protected ? "Protected · death becomes injury" : "Permadeath · death ends campaign");
            Caption(scope, eraWide ? "Era-wide availability" : "Historical faction availability");
            faction.interactable = military && options?.Length > 0;
            location.interactable = !military && options?.Length > 0;
            presets.interactable = service != null;
            string issue = service?.SetupBlock(Settings);
            next.interactable = service != null && issue == null;
            status.text = message ?? (service == null ?
                !settled ? "Loading local strategic data…" : "The private unit catalog is required to create a campaign." :
                issue ?? (resolved.System == null ? "Scale 1 · 100 Combat PV · 4 capacity · Reputation +1" :
                    atlas.Result.Systems[resolved.System].NameAt(CampaignCalendar.FirstDay(Month)) + " · " +
                    catalog.NativeFactionLabel(resolved.Territory) +
                    (service.AdaptedHalls(Month).Contains(resolved.System) ? "\nC hall · gameplay adaptation" : "")));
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
