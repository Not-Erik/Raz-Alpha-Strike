using System;
using System.Collections.Generic;
using System.Linq;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace AlphaStrike.Battlefield
{
    internal enum MapEditorCommand { New, Generate, Load, Save, Duplicate, Playtest, Validate, Return, Draw, Erase, Fill,
        Sample, Elevation, Rotate, Select, Undo, Redo, SwitchEditor, Import, Export }

    internal readonly struct EditorOption
    {
        internal readonly string Label, Value;
        internal readonly Func<string, bool> Set;
        internal readonly Action<int> Adjust;
        internal EditorOption(string label, string value, Func<string, bool> set, Action<int> adjust)
        { Label = label; Value = value; Set = set; Adjust = adjust; }
    }

    internal sealed partial class MapEditorView
    {
        private readonly RectTransform parent, root, sidebar, levels, header, tools, context, tabs, familyPanel, variantPanel, selection, menu;
        private readonly HudText title, status, hover, currentName, parameters, dirty;
        private readonly TMP_InputField mapName, search;
        private readonly Button menuButton, validation, undo, redo;
        private readonly HudIconGraphic validationIcon;
        private readonly RawImage currentImage;
        private readonly Button[] fileButtons, toolsButtons, tabButtons;
        private readonly (HudText Label, TMP_InputField Value, Button Minus, Button Plus)[] options =
            new (HudText, TMP_InputField, Button, Button)[4];
        private readonly EditorOption[] bound = new EditorOption[4];
        private readonly MapEditorAssets catalog;
        private readonly MapEditorThumbs thumbs;
        private readonly BrowserList families, variants;
        private readonly List<(string Name, MapEditorAsset Representative)> familyRows = new();
        private readonly List<MapEditorAsset> variantRows = new();
        private readonly Action<MapEditorAsset> selected;
        private readonly Action refreshContext;
        private readonly Action<string> hint;
        private readonly HudText[] labels = new HudText[816];
        private int visibleLabels;
        private RectTransform modal;
        private float width, height, touch, column;
        private EditorAssetTab tab;
        private MapEditorAsset current;
        private string family;
        internal bool Modal => modal != null;
        internal bool MenuOpen => menu.gameObject.activeSelf;
        internal MapEditorAsset Current => current;
        internal EditorAssetTab Tab => tab;

        internal MapEditorView(RectTransform canvas, MapEditorAssets catalog, Action<MapEditorCommand> command,
            Action<MapEditorAsset> selected, Action<string> rename, Action refreshContext, Action<string> hint, bool scenario = false)
        {
            this.catalog = catalog;
            this.selected = selected;
            this.refreshContext = refreshContext;
            this.hint = hint;
            parent = canvas;
            root = HudWidgets.Rect(parent, "Map Editor HUD");
            HudWidgets.Fill(root);
            levels = HudWidgets.Rect(root, "Level overlays");
            HudWidgets.Fill(levels);
            sidebar = Box(root, "Map Editor Sidebar", new Color32(0x22, 0x23, 0x27, 255));
            header = Box(sidebar, "Map Editor header", HudWidgets.Title);
            tools = Box(sidebar, "Map Editor tools", HudWidgets.Graphite);
            context = Box(sidebar, "Map Editor context", HudWidgets.Graphite);
            tabs = Box(sidebar, "Map Editor tabs", HudWidgets.Graphite);
            familyPanel = Box(sidebar, "Asset families panel", HudWidgets.Graphite);
            variantPanel = Box(sidebar, "Asset variants panel", HudWidgets.Graphite);
            selection = Box(sidebar, "Current selection panel", HudWidgets.Graphite);
            title = HudWidgets.Label(header, "Map editor title", scenario ? "Scenario Editor" : "Map Editor", 17);
            mapName = HudWidgets.Input(header, scenario ? "Scenario name" : "Map name", scenario ? "Scenario name" : "Map name");
            mapName.characterLimit = 60;
            CompactInput(mapName);
            mapName.onEndEdit.AddListener(value => rename(value));
            dirty = HudWidgets.Label(header, "Unsaved indicator", "", 19, HudWidgets.Amber);
            menuButton = HudWidgets.Button(header, "Map editor Menu", "☰", () => menu.gameObject.SetActive(!MenuOpen));
            Tip(menuButton, "Map commands");
            validation = HudWidgets.Button(header, "Map editor Validate", "", () => command(MapEditorCommand.Validate), label: false);
            validationIcon = HudIconGraphic.Create(validation.transform, HudIcon.Minus, 21);
            Tip(validation, "Unvalidated · click to validate terrain and connectivity");
            toolsButtons = new[] {
                Tool(scenario ? "Place" : "Draw", "Draw / Place (B)", MapEditorCommand.Draw, scenario ? HudIcon.Target : HudIcon.Woods),
                Tool("Erase", "Erase (E)", MapEditorCommand.Erase, HudIcon.Miss),
                Tool(scenario ? "Details" : "Fill", scenario ? "Edit selected details (F)" : "Fill connected terrain (F)", MapEditorCommand.Fill, HudIcon.Split),
                Tool("Sample", "Sample terrain or a placed object (I)", MapEditorCommand.Sample, HudIcon.Target),
                Tool(scenario ? "Force" : "Elevate", scenario ? "Open Army Builder (H)" : "Elevation or water depth (H)", MapEditorCommand.Elevation, HudIcon.Altitude),
                Tool("Rotate", "Rotate the asset in 60° steps (R)", MapEditorCommand.Rotate, HudIcon.Tmm),
                Tool("Move", "Select / Move facilities and scenery (V)", MapEditorCommand.Select, HudIcon.Movement),
                Tool("Undo", "Undo (Ctrl+Z)", MapEditorCommand.Undo, HudIcon.Guide),
                Tool("Redo", "Redo (Ctrl+Y)", MapEditorCommand.Redo, HudIcon.Skip)
            };
            undo = toolsButtons[7]; redo = toolsButtons[8];
            HudWidgets.Label(context, "Context heading", "Context", 15);
            for (int i = 0; i < options.Length; i++)
            {
                int row = i;
                var label = HudWidgets.Label(context, "Option label", "", 14);
                var value = HudWidgets.Input(context, "Parameter " + i, "");
                CompactInput(value);
                value.onEndEdit.AddListener(text =>
                {
                    if (bound[row].Set?.Invoke(text) != true) value.SetTextWithoutNotify(bound[row].Value ?? "");
                });
                var minus = HudWidgets.Button(context, "Previous parameter " + i, "−", () => bound[row].Adjust?.Invoke(-1));
                var plus = HudWidgets.Button(context, "Next parameter " + i, "+", () => bound[row].Adjust?.Invoke(1));
                options[i] = (label, value, minus, plus);
            }
            tabButtons = Enum.GetValues(typeof(EditorAssetTab)).Cast<EditorAssetTab>().Select(item =>
                HudWidgets.Button(tabs, "Map tab " + item, scenario && item == EditorAssetTab.Terrain ? "Forces" :
                    scenario && item == EditorAssetTab.Objects ? "Markers" : item.ToString(), () => SelectTab(item))).ToArray();
            HudWidgets.Label(familyPanel, "Family heading", "Asset families", 15);
            search = HudWidgets.Input(familyPanel, "Map asset search", "Search names or categories",
                _ => Rebind(true));
            HudWidgets.Label(variantPanel, "Variant heading", "Asset variants", 15);
            thumbs = root.gameObject.AddComponent<MapEditorThumbs>();
            families = new BrowserList(familyPanel, "Map families", i => (familyRows[i].Name, HudWidgets.Ink, familyRows[i].Name == family),
                i => SelectFamily(familyRows[i].Name), i => thumbs.Get(familyRows[i].Representative));
            variants = new BrowserList(variantPanel, "Map variants", i =>
                (variantRows[i].Name, HudWidgets.Ink, current?.Id == variantRows[i].Id),
                i => SelectVariant(variantRows[i]), i => thumbs.Get(variantRows[i]));
            families.EnableHints(i => familyRows[i].Name, hint);
            variants.EnableHints(i => $"{variantRows[i].Name} · {variantRows[i].Detail}", hint);
            thumbs.Changed = UpdateThumbs;
            HudWidgets.Label(selection, "Selection heading", "Current selection", 15);
            currentName = HudWidgets.Label(selection, "Selected asset name", "", 16);
            currentName.textWrappingMode = TextWrappingModes.Normal;
            currentName.overflowMode = TextOverflowModes.Ellipsis;
            parameters = HudWidgets.Label(selection, "Selected asset parameters", "", 13, HudWidgets.Secondary);
            parameters.textWrappingMode = TextWrappingModes.Normal;
            hover = HudWidgets.Label(selection, "Map editor hex info", "", 13, HudWidgets.Secondary);
            status = HudWidgets.Label(selection, "Map editor status", "", 13);
            status.textWrappingMode = TextWrappingModes.Normal;
            status.overflowMode = TextOverflowModes.Ellipsis;
            currentImage = HudWidgets.Rect(selection, "Current asset thumbnail").gameObject.AddComponent<RawImage>();
            currentImage.raycastTarget = false;

            menu = Box(sidebar, "Map editor commands", HudWidgets.Title);
            var commands = new[] { MapEditorCommand.New, MapEditorCommand.Generate, MapEditorCommand.Load, MapEditorCommand.Save,
                MapEditorCommand.Duplicate, MapEditorCommand.Validate, MapEditorCommand.Playtest, MapEditorCommand.SwitchEditor };
            fileButtons = (scenario ? commands.Take(4).Concat(new[] { MapEditorCommand.Import, MapEditorCommand.Export }).Concat(commands.Skip(4)) : commands)
                .Append(MapEditorCommand.Return)
                .Select(item => HudWidgets.Button(menu, "Map editor " + item,
                    item == MapEditorCommand.SwitchEditor ? scenario ? "Terrain editor" : "Scenario editor" :
                    scenario && item == MapEditorCommand.Generate ? "Choose map" : item.ToString(), () =>
                { CloseMenu(); command(item); })).ToArray();
            CloseMenu();
            family = catalog.FamilyFor(tab);
            current = catalog.SelectFamily(tab, family);
            Rebind(true);
            root.gameObject.SetActive(false);

            Button Tool(string label, string tip, MapEditorCommand action, HudIcon icon)
            {
                var button = HudWidgets.Button(tools, "Map editor " + label, "", () => command(action), label: false);
                var mark = HudIconGraphic.Create(button.transform, icon, 17);
                mark.rectTransform.anchoredPosition = new Vector2(0, 7);
                var caption = HudWidgets.Label(button.transform, "Tool label", label, 12);
                caption.alignment = TextAlignmentOptions.Midline;
                HudWidgets.Fill(caption.rectTransform);
                caption.rectTransform.offsetMax = new Vector2(0, -20);
                Tip(button, tip);
                return button;
            }
        }

        internal void ReloadAssets() => SelectTab(tab);

        internal void SelectAsset(string id)
        {
            var asset = catalog.Find(id);
            if (asset == null) return;
            tab = asset.Tab;
            search.SetTextWithoutNotify("");
            family = asset.Family;
            SelectVariant(asset);
        }

        private void SelectTab(EditorAssetTab value)
        {
            tab = value;
            search.SetTextWithoutNotify("");
            family = catalog.FamilyFor(tab);
            if (!catalog.For(tab).Any(asset => asset.Family == family)) family = catalog.For(tab).FirstOrDefault()?.Family;
            current = catalog.SelectFamily(tab, family);
            if (current != null) selected(current);
            Rebind(true);
            refreshContext();
        }

        private void SelectFamily(string value)
        {
            family = value;
            current = catalog.SelectFamily(tab, value);
            if (current != null) selected(current);
            Rebind(true);
            refreshContext();
        }

        private void SelectVariant(MapEditorAsset asset)
        {
            current = asset;
            catalog.Remember(asset);
            selected(asset);
            Rebind(false);
            refreshContext();
        }

        private void Rebind(bool reset)
        {
            string query = search.text.Trim();
            familyRows.Clear();
            familyRows.AddRange(catalog.For(tab).Where(asset => asset.Matches(query)).GroupBy(asset => asset.Family)
                .OrderBy(group => group.Key, StringComparer.OrdinalIgnoreCase)
                .Select(group => (group.Key, group.First())));
            if (!familyRows.Any(item => item.Name == family) && familyRows.Count > 0) family = familyRows[0].Name;
            variantRows.Clear();
            variantRows.AddRange(catalog.For(tab).Where(asset => asset.Family == family && asset.Matches(query)));
            families.SetCount(familyRows.Count, reset);
            variants.SetCount(variantRows.Count, reset);
            for (int i = 0; i < tabButtons.Length; i++)
                tabButtons[i].targetGraphic.color = i == (int)tab ? HudWidgets.Title : HudWidgets.Background;
            currentName.text = current?.Name ?? "No asset selected";
            UpdateThumbs();
        }

        private void UpdateThumbs()
        {
            families.RefreshPreviews();
            variants.RefreshPreviews();
            currentImage.texture = thumbs.Get(current);
        }

        private void Tip(Button button, string explanation)
        {
            var help = button.gameObject.AddComponent<HudHint>();
            help.Explanation = explanation; help.Show = hint;
        }

        internal void CloseMenu() => menu.gameObject.SetActive(false);

        internal void Visible(bool value)
        {
            root.gameObject.SetActive(value);
            if (value) root.SetAsLastSibling();
            else { CloseMenu(); Dismiss(); }
        }

        internal void Layout(float w, float h, float t)
        {
            width = w; height = h; touch = Mathf.Clamp(t, 31, 42);
            column = Mathf.Clamp(w * .255f, 302, 430);
            HudWidgets.Place(sidebar, 0, 0, column, h);
            float inner = column - 12;
            float toolHeight = 83, contextHeight = 111, selectHeight = 126;
            float listHeight = Mathf.Max(104, h - 58 - toolHeight - contextHeight - selectHeight - 39 - 6 * 6);
            float familyHeight = Mathf.Floor(listHeight * .49f);
            float y = 0;
            HudWidgets.Place(header, 0, y, column, 58); y += 64;
            HudWidgets.Place(tools, 6, y, inner, toolHeight); y += toolHeight + 6;
            HudWidgets.Place(context, 6, y, inner, contextHeight); y += contextHeight + 6;
            HudWidgets.Place(tabs, 6, y, inner, 39); y += 45;
            HudWidgets.Place(familyPanel, 6, y, inner, familyHeight); y += familyHeight + 6;
            float variantHeight = Mathf.Max(36, h - y - selectHeight - 12);
            HudWidgets.Place(variantPanel, 6, y, inner, variantHeight);
            HudWidgets.Place(selection, 6, h - selectHeight - 6, inner, selectHeight);
            Place(title.rectTransform, 53, 2, inner - 116, 20);
            Put(menuButton, 7, 12, 38, 34);
            Place((RectTransform)mapName.transform, 53, 24, column - 143, 27);
            Place(dirty.rectTransform, column - 85, 21, 23, 30);
            Put(validation, column - 48, 12, 39, 34);
            for (int i = 0; i < toolsButtons.Length; i++)
            {
                float step = (inner - 10) / 5;
                Put(toolsButtons[i], 5 + step * (i % 5), 4 + (i / 5) * 39, step - 3, 36);
            }
            Place(context.Find("Context heading") as RectTransform, 8, 0, inner - 16, 22);
            for (int i = 0; i < options.Length; i++)
            {
                int row = i / 2;
                float cx = 7 + (i % 2) * (inner - 9) / 2;
                float span = (inner - 21) / 2;
                float cy = 21 + 43 * row;
                var option = options[i];
                Place(option.Label.rectTransform, cx, cy, span, 15);
                Put(option.Minus, cx, cy + 16, 23, 24);
                Put(option.Plus, cx + span - 23, cy + 16, 23, 24);
                Place((RectTransform)option.Value.transform, cx + 25, cy + 16, span - 50, 24);
            }
            for (int i = 0; i < tabButtons.Length; i++) Put(tabButtons[i], 4 + i * (inner - 6) / 3, 4, (inner - 12) / 3, 31);
            Place(familyPanel.Find("Family heading") as RectTransform, 8, 0, inner - 16, 22);
            Place((RectTransform)search.transform, 6, 22, inner - 12, 27);
            Place(families.Root, 5, 53, inner - 10, Mathf.Max(3, familyHeight - 59));
            Place(variantPanel.Find("Variant heading") as RectTransform, 8, 0, inner - 16, 22);
            Place(variants.Root, 5, 23, inner - 10, Mathf.Max(3, variantHeight - 28));
            Place(selection.Find("Selection heading") as RectTransform, 8, 0, inner - 16, 22);
            Place(currentImage.rectTransform, 7, 23, 66, 66);
            Place(currentName.rectTransform, 82, 20, inner - 89, 41);
            Place(parameters.rectTransform, 82, 61, inner - 89, 31);
            Place(hover.rectTransform, 7, 88, inner - 14, 17);
            Place(status.rectTransform, 7, 105, inner - 14, 20);
            int returnRow = (fileButtons.Length - 1) / 2;
            Place(menu, 6, 57, inner, (returnRow + 1) * 31 + 6);
            float buttonWidth = (inner - 14) / 2;
            for (int i = 0; i < fileButtons.Length - 1; i++)
                Put(fileButtons[i], 5 + (i % 2) * (buttonWidth + 4), 3 + (i / 2) * 31, buttonWidth, 29);
            Put(fileButtons[^1], 5, 3 + returnRow * 31, inner - 10, 29);
            families.Refresh();
            variants.Refresh();
        }

        private static void CompactInput(TMP_InputField input)
        {
            input.textViewport.offsetMin = new Vector2(7, 2);
            input.textViewport.offsetMax = new Vector2(-7, -2);
        }

        private static void Place(RectTransform rect, float x, float y, float w, float h) => HudWidgets.Place(rect, x, y, w, h);
        private static void Put(Button b, float x, float y, float w, float h) => Place((RectTransform)b.transform, x, y, w, h);

        internal bool Contains(Vector2 position) => Modal || RectTransformUtility.RectangleContainsScreenPoint(sidebar, position);

        internal void Refresh(MapEditHistory history, MapEditorCommand tool, string optionSummary, EditorOption[] values)
            => Refresh(history.Document.name, history.Dirty, history.CanUndo, history.CanRedo, tool, optionSummary, values);

        internal void Refresh(string name, bool changed, bool canUndo, bool canRedo,
            MapEditorCommand tool, string optionSummary, EditorOption[] values)
        {
            if (!mapName.isFocused && mapName.text != name) mapName.SetTextWithoutNotify(name);
            dirty.text = changed ? "●" : "";
            undo.interactable = canUndo;
            redo.interactable = canRedo;
            for (int i = 0; i < toolsButtons.Length; i++)
                toolsButtons[i].targetGraphic.color = i == (int)tool - (int)MapEditorCommand.Draw ? HudWidgets.Title : HudWidgets.Background;
            for (int i = 0; i < options.Length; i++)
            {
                bool visible = i < values.Length;
                var row = options[i];
                row.Label.gameObject.SetActive(visible);
                row.Value.gameObject.SetActive(visible);
                row.Minus.gameObject.SetActive(visible);
                row.Plus.gameObject.SetActive(visible);
                var currentOption = visible ? values[i] : default;
                bound[i] = currentOption;
                if (!visible) continue;
                row.Label.text = currentOption.Label;
                row.Value.interactable = currentOption.Set != null;
                row.Minus.interactable = row.Plus.interactable = currentOption.Adjust != null;
                if (!row.Value.isFocused) row.Value.SetTextWithoutNotify(currentOption.Value);
            }
            parameters.text = string.IsNullOrEmpty(optionSummary) ? current?.Detail ?? "" : optionSummary;
        }

        internal void Validation(bool? valid, string message = null)
        {
            validationIcon.Icon = valid == true ? HudIcon.Confirm : valid == false ? HudIcon.Miss : HudIcon.Minus;
            validationIcon.color = valid == true ? new Color(.55f, .82f, .57f) : valid == false ? HudWidgets.Damage : HudWidgets.Secondary;
            validation.GetComponent<HudHint>().Explanation = message ?? "Unvalidated · click to validate";
        }

        internal void Status(string value) => status.text = value ?? "";
        internal void Hover(string value) => hover.text = value;
    }
}
