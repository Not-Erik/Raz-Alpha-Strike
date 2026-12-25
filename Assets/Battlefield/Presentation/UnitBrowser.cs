using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace AlphaStrike.Battlefield
{
    internal sealed class UnitBrowser
    {
        private sealed class Group
        {
            internal readonly CatalogUnit First;
            internal readonly List<CatalogUnit> Variants = new();
            internal Group(CatalogUnit first) => First = first;
        }

        private readonly struct Row
        {
            internal readonly Group Group;
            internal readonly CatalogUnit Unit;
            internal Row(Group group, CatalogUnit unit = default) => (Group, Unit) = (group, unit);
        }

        private readonly struct Option
        {
            internal readonly string Key, Label;
            internal Option(string key, string label) => (Key, Label) = (key, label);
        }

        private sealed class Choice
        {
            internal HudText Label;
            internal Button Button;
            internal Option[] Options;
            internal string Key;
            internal string Caption;
            internal void Update(Option option)
            {
                Key = option.Key;
                Label.text = Caption + "  ·  " + option.Label;
            }
        }

        private readonly LocalUnitDatabase catalog;
        private readonly RectTransform root, header, filterColumn, resultColumn, detailColumn;
        private readonly RectTransform filterContent, detailContent;
        private readonly Button close, locked, reset;
        private readonly HudText title, status, detailTitle, modelCaption, details, lockedLabel;
        private readonly TMP_InputField search, year, movement, sua;
        private readonly UnitRangeFilters ranges;
        private readonly Choice era, faction, technology, unitClass, movementMode, sort;
        private readonly List<RectTransform> filters = new();
        private readonly HashSet<string> expanded = new(StringComparer.Ordinal);
        private readonly Dictionary<string, Group> byGroup = new(StringComparer.Ordinal);
        private readonly List<Group> groups = new();
        private readonly List<CatalogUnit> sorted = new();
        private readonly List<Row> rows = new();
        private readonly UnitCatalogQuery query = new();
        private readonly BrowserList list;
        private readonly ScrollRect filterScroll, detailScroll;
        private readonly RawImage modelImage;
        private readonly CatalogModelPreview model;
        private RectTransform popup;
        private readonly Button pickerConfirm;
        private readonly HudText pickerStatus;
        private Func<CatalogUnit, string> pickerBlock;
        private Action<CatalogUnit> pickerSelect;
        private int? pickerYear;
        private string pickerFaction;
        private bool showLocked, resetting, embedded, filtersOpen, hideIllegal;
        private (bool Historical, int? Year, string Blue, string Red, bool BlueFull, bool RedFull)? battleScope;
        private Button toggleFilters, hideIllegalButton;
        private RectTransform modalParent;
        private Func<string, (string Blue, string Red)> dropBlocks;
        private bool singleForce;
        private float modalWidth, modalHeight;
        private float width, height, scaleTouch;
        private float refreshAt = float.PositiveInfinity;
        private CatalogUnit selection;

        internal bool IsOpen => root.gameObject.activeSelf;
        internal int VariantCount => sorted.Count;
        internal int VisibleRowObjects => list.PoolCount;
        internal CatalogUnit Selection => selection;
        internal event Action<CatalogUnit> SelectionChanged;

        internal UnitBrowser(RectTransform parent, LocalUnitDatabase catalog, Action back)
        {
            this.catalog = catalog;
            root = Panel(parent, "Unit Browser view", HudWidgets.Background);
            HudWidgets.Fill(root);
            header = Panel(root, "Browser title bar", HudWidgets.Title);
            title = HudWidgets.Label(header, "Title", "Unit Browser", 23);
            close = HudWidgets.Button(header, "Close Unit Browser", "Return", back);
            search = Input(root, "Catalog search", "Search units or SUAs");
            search.targetGraphic.color = HudWidgets.Graphite;
            locked = HudWidgets.Button(root, "Show Locked", "Show Locked: off", ToggleLocked);
            lockedLabel = locked.GetComponentInChildren<HudText>();
            reset = HudWidgets.Button(root, "Reset browser filters", "Reset filters", Reset);

            filterColumn = Panel(root, "Catalog filters", HudWidgets.Graphite);
            filterScroll = BrowserList.CreateScroll(filterColumn, "Filter scroll", out filterContent);
            year = AddField("Historical year", "Year", "e.g. 3061");
            era = AddChoice("Era", catalog?.BrowserEras.Select(item => new Option(item.Key, item.Label)));
            faction = AddChoice("Faction", catalog?.BrowserFactions.Select(item => new Option(item.Key, item.Label)));
            technology = AddChoice("Technology", catalog?.BrowserTechnology.Select(value => new Option(value, value)));
            unitClass = AddChoice("Unit type", catalog?.BrowserClasses.Select(value => new Option(value, ClassLabel(value))));
            ranges = new UnitRangeFilters(filterContent, Schedule);
            filters.AddRange(ranges.Rows);
            movementMode = AddChoice("Movement", catalog?.BrowserMovementModes.Select(value => new Option(value, ModeLabel(value))));
            movement = AddField("Minimum movement", "Min MV", "Printed MV");
            sua = AddField("Required SUAs", "Require SUAs", "AMS, ECM");

            resultColumn = Panel(root, "Catalog results", HudWidgets.Graphite);
            status = HudWidgets.Label(resultColumn, "Result count", "", 15, HudWidgets.Secondary);
            sort = AddChoice("Sort", new[] { new Option("name", "Chassis"), new Option("pvAsc", "PV low to high"),
                new Option("pvDesc", "PV high to low"), new Option("old", "Oldest first"), new Option("new", "Newest first"),
                new Option("size", "Size low to high") }, false, resultColumn);
            filters.RemoveAt(filters.Count - 1);
            list = new BrowserList(resultColumn, "Unit list", RowReadout, SelectRow);

            detailColumn = Panel(root, "Catalog details", HudWidgets.Graphite);
            detailTitle = HudWidgets.Label(detailColumn, "Selected unit", "Select a variant", 21);
            detailTitle.richText = false;
            detailTitle.textWrappingMode = TextWrappingModes.NoWrap;
            detailTitle.overflowMode = TextOverflowModes.Ellipsis;
            var imageRect = HudWidgets.Rect(detailColumn, "Unit model");
            modelImage = imageRect.gameObject.AddComponent<RawImage>();
            modelImage.raycastTarget = false;
            model = imageRect.gameObject.AddComponent<CatalogModelPreview>();
            model.Initialize(modelImage);
            modelCaption = HudWidgets.Label(detailColumn, "Model caption", "", 14, HudWidgets.Secondary);
            pickerConfirm = HudWidgets.Button(detailColumn, "Confirm roster selection", "Select", () =>
            {
                if (selection.Id != null && pickerBlock?.Invoke(selection) == null) pickerSelect?.Invoke(selection);
            }, HudWidgets.Amber);
            pickerStatus = HudWidgets.Label(detailColumn, "Roster selection status", "", 14, HudWidgets.Secondary);
            pickerConfirm.gameObject.SetActive(false);
            pickerStatus.gameObject.SetActive(false);
            detailScroll = BrowserList.CreateScroll(detailColumn, "Unit details scroll", out detailContent);
            details = HudWidgets.Label(detailContent, "Unit statistics and history", "", 17);
            details.alignment = TextAlignmentOptions.TopLeft;
            details.textWrappingMode = TextWrappingModes.Normal;
            details.rectTransform.anchorMax = new Vector2(1, 1);
            details.rectTransform.sizeDelta = new Vector2(-8, 0);
            root.gameObject.SetActive(false);
            model.Hide();
        }

        internal void Embed(RectTransform overlay, ArmyDragSurface drag, Func<CatalogUnit, PointerEventData, bool> begin,
            Func<string, (string Blue, string Red)> blocks, Action<string> showHint, bool singleForce = false)
        {
            embedded = true;
            this.singleForce = singleForce;
            dropBlocks = blocks;
            locked.gameObject.SetActive(false);
            list.EnableHints(RowHint, showHint);
            modalParent = overlay;
            HudWidgets.Anchor(root, 0, 1);
            toggleFilters = HudWidgets.Button(root, "Toggle catalog filters", "Filters", () =>
            {
                filtersOpen = !filtersOpen;
                LayoutCompact();
            });
            hideIllegalButton = HudWidgets.Button(root, "Hide illegal units", "Hide illegal units", () =>
            {
                hideIllegal = !hideIllegal;
                UpdateHideIllegal();
                Refresh();
            });
            header.gameObject.SetActive(false);
            detailColumn.gameObject.SetActive(false);
            year.interactable = era.Button.interactable = false;
            filters.Remove((RectTransform)faction.Button.transform);
            faction.Button.gameObject.SetActive(false);
            sort.Button.transform.SetParent(filterContent, false);
            filters.Insert(0, (RectTransform)sort.Button.transform);
            list.EnableDrag(drag, (index, data) => index < rows.Count && rows[index].Group == null && begin(rows[index].Unit, data));
            root.gameObject.SetActive(true);
            Refresh();
        }

        internal void SetBattleScope(bool historical, int? battleYear, ArmyDraft blue, ArmyDraft red)
        {
            var scope = (historical, historical ? battleYear : null, blue.FactionRestricted ? blue.FactionId : null,
                red.FactionRestricted ? red.FactionId : null, blue.Slots.Count >= ArmyDraft.MaxUnits, red.Slots.Count >= ArmyDraft.MaxUnits);
            if (battleScope != scope)
            {
                battleScope = scope;
                ShowBattleScope();
                if (hideIllegal) { Refresh(); return; }
            }
            list.Refresh();
        }

        private void UpdateHideIllegal()
        {
            if (hideIllegalButton == null) return;
            hideIllegalButton.GetComponentInChildren<HudText>().color = hideIllegal ? HudWidgets.Amber : HudWidgets.Ink;
        }

        private void ShowBattleScope()
        {
            if (battleScope is not { } scope) return;
            string yearLabel = scope.Historical ? scope.Year?.ToString(CultureInfo.InvariantCulture) ?? "Invalid year" : "Any";
            year.SetTextWithoutNotify(yearLabel);
            string eraLabel = scope.Year is int selectedYear ? catalog?.EraForYear(selectedYear) : null;
            era.Update(new Option(null, eraLabel ?? "Any"));
        }

        internal void PlaceCompact(float x, float y, float w, float h, float t, float popupWidth, float popupHeight)
        {
            HudWidgets.Place(root, x, y, w, h);
            (width, height, scaleTouch, modalWidth, modalHeight) = (w, h, t, popupWidth, popupHeight);
            LayoutCompact();
        }

        private void LayoutCompact()
        {
            const float pad = 5, tool = 68;
            float w = width - 2 * pad, row = Mathf.Clamp(scaleTouch, 30, 38);
            float hideWidth = Mathf.Clamp(w * .31f, 114, 138), firstButton = width - pad - tool - hideWidth - 5;
            HudWidgets.Place((RectTransform)search.transform, pad, pad, Mathf.Max(1, firstButton - pad - 5), row);
            Place(toggleFilters, firstButton, pad, tool, row);
            Place(hideIllegalButton, width - pad - hideWidth, pad, hideWidth, row);
            toggleFilters.GetComponentInChildren<HudText>().text = filtersOpen ? "Results" : "Filters";
            foreach (var button in new[] { toggleFilters, hideIllegalButton, reset })
                button.GetComponentInChildren<HudText>().fontSize = 13;
            float top = row + 2 * pad, available = Mathf.Max(20, height - top - pad);
            filterColumn.gameObject.SetActive(filtersOpen);
            resultColumn.gameObject.SetActive(!filtersOpen);
            reset.gameObject.SetActive(filtersOpen);
            Place(reset, pad, top, 103, row);
            HudWidgets.Place(filterColumn, pad, top + row + pad, w, Mathf.Max(20, available - row - pad));
            HudWidgets.Fill((RectTransform)filterScroll.transform, 3);
            int columns = w >= 320 ? 2 : 1;
            float cell = (w - 20 - (columns - 1) * 4) / columns;
            for (int i = 0; i < filters.Count; i++)
                HudWidgets.Place(filters[i], i % columns * (cell + 4), i / columns * (row + 4), cell, row);
            filterContent.sizeDelta = new Vector2(0, Mathf.CeilToInt((float)filters.Count / columns) * (row + 4));
            HudWidgets.Place(resultColumn, pad, top, w, available);
            status.textWrappingMode = TextWrappingModes.NoWrap;
            status.overflowMode = TextOverflowModes.Ellipsis;
            HudWidgets.Place(status.rectTransform, 4, 0, w - 10, 24);
            HudWidgets.Place(list.Root, 0, 25, w, Mathf.Max(20, available - 25));
            list.Refresh();
        }

        internal void ConfigurePicker(string caption, int? fixedYear, string fixedFaction,
            Func<CatalogUnit, string> validate, Action<CatalogUnit> choose)
        {
            pickerYear = fixedYear;
            pickerFaction = fixedFaction;
            pickerBlock = validate;
            pickerSelect = choose;
            title.text = caption;
            pickerConfirm.GetComponentInChildren<HudText>(true).text = caption.StartsWith("Replace") ? "Replace selected" : "Add selected";
            pickerConfirm.gameObject.SetActive(true);
            pickerStatus.gameObject.SetActive(true);
            year.interactable = !fixedYear.HasValue;
            era.Button.interactable = !fixedYear.HasValue;
            faction.Button.interactable = !fixedYear.HasValue;
            Reset();
        }

        internal void Open(float viewportWidth, float viewportHeight, float touch)
        {
            root.gameObject.SetActive(true);
            root.SetAsLastSibling();
            Layout(viewportWidth, viewportHeight, touch);
            Refresh();
            if (selection.Id != null) UpdateDetails(true);
        }

        internal void Close()
        {
            ClosePopup();
            if (EventSystem.current != null) EventSystem.current.SetSelectedGameObject(null);
            root.gameObject.SetActive(false);
            model.Hide();
        }

        internal bool DismissPopup()
        {
            if (popup == null) return false;
            ClosePopup();
            return true;
        }

        internal void Tick()
        {
            if (Time.unscaledTime >= refreshAt) Refresh();
        }

        internal void Layout(float viewportWidth, float viewportHeight, float touch)
        {
            width = viewportWidth;
            height = viewportHeight;
            scaleTouch = Mathf.Max(42, touch);
            float pad = 14, barHeight = scaleTouch + 10;
            float w = width - pad * 2;
            HudWidgets.Place(header, pad, pad, w, barHeight);
            HudWidgets.Place(title.rectTransform, 12, 0, w - 130, barHeight);
            Place(close, w - 100, 5, 92, scaleTouch);
            float toolsY = pad + barHeight + 9;
            float lockWidth = Mathf.Min(164, w * .23f), resetWidth = Mathf.Min(130, w * .19f);
            HudWidgets.Place((RectTransform)search.transform, pad, toolsY, w - lockWidth - resetWidth - 16, scaleTouch);
            Place(locked, width - pad - resetWidth - lockWidth - 8, toolsY, lockWidth, scaleTouch);
            Place(reset, width - pad - resetWidth, toolsY, resetWidth, scaleTouch);

            float top = toolsY + scaleTouch + 10, body = Mathf.Max(100, height - top - pad);
            float left = Mathf.Min(260, w * .24f), right = w * .38f, center = w - left - right - 16;
            HudWidgets.Place(filterColumn, pad, top, left, body);
            HudWidgets.Place(resultColumn, pad + left + 8, top, center, body);
            HudWidgets.Place(detailColumn, width - pad - right, top, right, body);

            HudWidgets.Fill((RectTransform)filterScroll.transform, 8);
            float y = 0;
            foreach (var field in filters)
            {
                HudWidgets.Place(field, 0, y, left - 30, scaleTouch);
                y += scaleTouch + 6;
            }
            filterContent.sizeDelta = new Vector2(0, y);
            Place(sort.Button, 7, 7, center - 14, scaleTouch);
            HudWidgets.Place(status.rectTransform, 9, scaleTouch + 10, center - 18, 24);
            HudWidgets.Place(list.Root, 7, scaleTouch + 38, center - 14, Mathf.Max(25, body - scaleTouch - 45));
            list.Refresh();

            HudWidgets.Place(detailTitle.rectTransform, 10, 0, right - 20, 38);
            float modelSize = Mathf.Min(144, Mathf.Min(right - 20, body * .30f));
            HudWidgets.Place(modelImage.rectTransform, 10, 40, modelSize, modelSize);
            HudWidgets.Place(modelCaption.rectTransform, modelSize + 20, 43, right - modelSize - 28, 66);
            float detailTop = selection.Id != null ? modelSize + 48 : 43;
            if (pickerSelect != null)
            {
                Place(pickerConfirm, 10, detailTop, right - 20, scaleTouch);
                HudWidgets.Place(pickerStatus.rectTransform, 10, detailTop + scaleTouch, right - 20, 46);
                detailTop += scaleTouch + 48;
            }
            HudWidgets.Place((RectTransform)detailScroll.transform, 10, detailTop, right - 17, Mathf.Max(20, body - detailTop - 8));
            ResizeDetail();
            if (popup != null) ClosePopup();
        }

        internal void ToggleLocked()
        {
            showLocked = !showLocked;
            lockedLabel.text = showLocked ? "Show Locked: on" : "Show Locked: off";
            lockedLabel.color = showLocked ? HudWidgets.Amber : HudWidgets.Ink;
            Refresh();
        }

        internal void Reset()
        {
            resetting = true;
            ranges.Reset();
            foreach (var field in new[] { search, year, movement, sua }) field.SetTextWithoutNotify("");
            foreach (var choice in new[] { era, faction, technology, unitClass, movementMode, sort })
                choice.Update(choice.Options[0]);
            if (pickerYear is int fixedYear)
            {
                year.SetTextWithoutNotify(fixedYear.ToString(CultureInfo.InvariantCulture));
                faction.Update(faction.Options.FirstOrDefault(option => option.Key == pickerFaction));
            }
            ShowBattleScope();
            showLocked = false;
            hideIllegal = false;
            UpdateHideIllegal();
            lockedLabel.text = "Show Locked: off";
            lockedLabel.color = HudWidgets.Ink;
            expanded.Clear();
            resetting = false;
            Refresh();
        }

        private void Schedule()
        {
            if (!resetting) refreshAt = Time.unscaledTime + .16f;
        }

        internal void Refresh()
        {
            refreshAt = float.PositiveInfinity;
            sorted.Clear();
            byGroup.Clear();
            groups.Clear();
            string problem = null;
            if (catalog == null) problem = "Local catalog unavailable";
            else if (!ReadFilters()) problem = "Check the numeric filters";
            else
            {
                var matches = catalog.Query(query);
                sorted.AddRange(hideIllegal ? matches.Where(unit => CanDrop(unit.Id)) : matches);
                sorted.Sort(Compare);
                foreach (var unit in sorted)
                {
                    if (!byGroup.TryGetValue(unit.ChassisId, out var group))
                    {
                        group = new Group(unit);
                        byGroup.Add(unit.ChassisId, group);
                        groups.Add(group);
                    }
                    group.Variants.Add(unit);
                }
            }

            status.text = problem ?? (embedded && sorted.Count == 0 ? "No variants match the current filters." :
                $"{sorted.Count:N0} variants · {groups.Count:N0} chassis groups");
            if (selection.Id != null && !sorted.Exists(unit => unit.Id == selection.Id)) SetSelection(default);
            else if (selection.Id != null) UpdateDetails(false);
            if (!embedded && problem == "Local catalog unavailable")
            {
                details.text = "Launch with -unit-catalog and the path to your local MekBay schema v3 file. The catalog stays outside the game installation.";
                ResizeDetail();
            }
            RebuildRows(true);
            UpdatePicker();
        }

        private void UpdatePicker()
        {
            if (pickerSelect == null) return;
            string error = selection.Id == null ? "Choose a variant." : pickerBlock?.Invoke(selection);
            pickerConfirm.interactable = error == null;
            pickerStatus.text = error ?? "";
        }

        private bool ReadFilters()
        {
            int? historicalYear = null;
            bool valid = (embedded || ReadNumber(year.text, out historicalYear)) & ReadNumber(movement.text, out int? minMovement) &
                ranges.Read(query);
            query.Search = search.text.Trim();
            if (embedded)
            {
                query.Year = null;
                query.Era = null;
                query.FactionId = null;
            }
            else
            {
                query.Year = pickerYear ?? historicalYear;
                query.Era = pickerYear.HasValue ? null : era.Key;
                query.FactionId = pickerYear.HasValue ? pickerFaction : faction.Key;
                query.ApplyCutoff = pickerSelect == null || pickerYear.HasValue;
            }
            query.TechnologyBase = technology.Key;
            query.UnitClass = unitClass.Key;
            query.MovementMode = movementMode.Key;
            query.MinimumMovement = minMovement;
            query.RequiredSua = sua.text;
            query.PlayableOnly = !embedded && !showLocked;
            return valid;
        }

        private int Compare(CatalogUnit a, CatalogUnit b)
        {
            int metric = sort.Key switch
            {
                "pvAsc" => CompareValue(a.Pv, b.Pv),
                "pvDesc" => CompareValue(a.Pv, b.Pv, true),
                "old" => CompareValue(a.IntroductionYear, b.IntroductionYear),
                "new" => CompareValue(a.IntroductionYear, b.IntroductionYear, true),
                "size" => CompareValue(a.Size, b.Size),
                _ => 0
            };
            if (metric != 0) return metric;
            int group = string.Compare(a.GroupName, b.GroupName, StringComparison.OrdinalIgnoreCase);
            if (group != 0) return group;
            int designation = string.Compare(a.Variant, b.Variant, StringComparison.OrdinalIgnoreCase);
            return designation != 0 ? designation : string.CompareOrdinal(a.Id, b.Id);
        }

        private static int CompareValue(int? a, int? b, bool descending = false) =>
            !a.HasValue ? b.HasValue ? 1 : 0 : !b.HasValue ? -1 :
            descending ? b.Value.CompareTo(a.Value) : a.Value.CompareTo(b.Value);

        private void RebuildRows(bool resetScroll)
        {
            rows.Clear();
            foreach (var group in groups)
            {
                rows.Add(new Row(group));
                if (expanded.Contains(group.First.ChassisId))
                    foreach (var unit in group.Variants) rows.Add(new Row(null, unit));
            }
            list.SetCount(rows.Count, resetScroll);
        }

        private (string Text, Color Ink, bool Selected) RowReadout(int index)
        {
            var row = rows[index];
            if (row.Group != null)
            {
                var group = row.Group;
                string marker = expanded.Contains(group.First.ChassisId) ? "−" : "+";
                return ($"{marker}  {group.First.GroupName ?? group.First.Chassis}   ·   {group.Variants.Count}",
                    HudWidgets.Ink, false);
            }
            bool permitted = embedded ? CanDrop(row.Unit.Id) : catalog.GetEligibility(row.Unit.Id, query.ApplyCutoff).CanDeploy;
            string designation = string.IsNullOrWhiteSpace(row.Unit.Variant) ? row.Unit.Chassis : row.Unit.Variant;
            bool selected = selection.Id == row.Unit.Id;
            return ($"    {designation}   ·   PV {row.Unit.Pv?.ToString() ?? "—"}{(permitted ? "" : "   ·   Locked")}",
                permitted || selected && !embedded ? HudWidgets.Ink : HudWidgets.Secondary, selected);
        }

        private bool CanDrop(string id)
        {
            var blocks = dropBlocks(id);
            return blocks.Blue == null || blocks.Red == null;
        }

        private string RowHint(int index)
        {
            var row = rows[index];
            if (row.Group != null) return null;
            var (blue, red) = dropBlocks(row.Unit.Id);
            if (singleForce || blue == red) return blue;
            return $"BLUFOR · {blue ?? "Available"}\nREDFOR · {red ?? "Available"}";
        }

        internal void SelectRow(int index)
        {
            if ((uint)index >= rows.Count) return;
            var row = rows[index];
            if (row.Group != null)
            {
                string id = row.Group.First.ChassisId;
                if (!expanded.Add(id)) expanded.Remove(id);
                RebuildRows(false);
            }
            else SetSelection(row.Unit);
        }

        private void SetSelection(CatalogUnit unit)
        {
            selection = unit;
            if (!embedded)
            {
                UpdateDetails(true);
                Layout(width, height, scaleTouch);
            }
            list.Refresh();
            UpdatePicker();
            SelectionChanged?.Invoke(selection);
        }

        private void UpdateDetails(bool resetScroll)
        {
            if (embedded) return;
            if (selection.Id == null)
            {
                detailTitle.text = "Select a variant";
                details.text = "";
                modelCaption.text = "";
                model.Hide();
            }
            else
            {
                detailTitle.text = string.IsNullOrWhiteSpace(selection.Variant) ? selection.Chassis :
                    selection.Chassis + " " + selection.Variant;
                details.text = catalog.BrowserCard(selection.Id, query);
                if (resetScroll)
                {
                    bool present = model.Show(selection, catalog.ModelAssetKeyFor(selection.Id));
                    modelCaption.text = present ? "Local model" : "Placeholder model";
                }
            }
            if (resetScroll) detailContent.anchoredPosition = Vector2.zero;
            ResizeDetail();
        }

        private void ResizeDetail()
        {
            float availableWidth = Mathf.Max(24, detailScroll.viewport.rect.width - 8);
            float h = Mathf.Ceil(details.GetPreferredValues(details.text, availableWidth, 0).y) + 10;
            details.rectTransform.sizeDelta = new Vector2(-8, h);
            detailContent.sizeDelta = new Vector2(0, h);
        }

        private TMP_InputField AddField(string name, string caption, string hint)
        {
            var row = Panel(filterContent, name + " row", HudWidgets.Background);
            var label = HudWidgets.Label(row, "Filter label", caption, 15, HudWidgets.Secondary);
            HudWidgets.Fill(label.rectTransform);
            label.rectTransform.anchorMax = new Vector2(.46f, 1);
            label.rectTransform.offsetMin = new Vector2(8, 0);
            var field = Input(row, name, hint);
            var rect = (RectTransform)field.transform;
            HudWidgets.Fill(rect, 2);
            rect.anchorMin = new Vector2(.47f, 0);
            field.targetGraphic.color = HudWidgets.Graphite;
            filters.Add(row);
            return field;
        }

        private TMP_InputField Input(RectTransform parent, string name, string hint) =>
            HudWidgets.Input(parent, name, hint, _ => Schedule());

        private Choice AddChoice(string caption, IEnumerable<Option> options, bool any = true, RectTransform parent = null)
        {
            var choice = new Choice { Caption = caption };
            var values = new List<Option>();
            if (any) values.Add(new Option(null, "Any"));
            if (options != null) values.AddRange(options);
            choice.Options = values.ToArray();
            var button = HudWidgets.Button(parent ?? filterContent, caption + " filter", "", () => ShowChoices(choice));
            choice.Button = button;
            choice.Label = button.GetComponentInChildren<HudText>(true);
            choice.Label.richText = false;
            choice.Label.textWrappingMode = TextWrappingModes.NoWrap;
            choice.Label.overflowMode = TextOverflowModes.Ellipsis;
            choice.Update(choice.Options[0]);
            filters.Add((RectTransform)button.transform);
            return choice;
        }

        private void ShowChoices(Choice choice)
        {
            ClosePopup();
            popup = HudChoicePopup.Open(modalParent ?? root, embedded ? modalWidth : width, embedded ? modalHeight : height, scaleTouch, choice.Caption,
                choice.Options.Select(option => (option.Key, option.Label)), choice.Key, (key, label) =>
                {
                    choice.Update(new Option(key, label));
                    ClosePopup();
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

        internal static bool ReadNumber(string value, out int? result)
        {
            result = null;
            if (string.IsNullOrWhiteSpace(value)) return true;
            if (!int.TryParse(value.Trim(), NumberStyles.None, CultureInfo.InvariantCulture, out int number)) return false;
            result = number;
            return true;
        }

        internal static bool ReadRange(string value, out int? minimum, out int? maximum)
        {
            var parts = value.Replace('–', '-').Split('-');
            bool validMin = ReadNumber(parts[0], out minimum);
            if (parts.Length == 1) { maximum = minimum; return validMin; }
            bool validMax = ReadNumber(parts[1], out maximum);
            return parts.Length == 2 && validMin && validMax &&
                (minimum.HasValue || maximum.HasValue) && (!(minimum > maximum));
        }

        private static RectTransform Panel(Transform parent, string name, Color color)
        {
            var rect = HudWidgets.Rect(parent, name);
            HudWidgets.Surface(rect, color);
            return rect;
        }

        private static void Place(Button button, float x, float y, float w, float h) =>
            HudWidgets.Place((RectTransform)button.transform, x, y, w, h);

        private static string ClassLabel(string value)
        {
            var output = new System.Text.StringBuilder(value.Length + 4);
            for (int i = 0; i < value.Length; i++)
            {
                if (i > 0 && char.IsUpper(value[i]) && char.IsLower(value[i - 1])) output.Append(' ');
                output.Append(value[i]);
            }
            return value == "Vtol" ? "VTOL" : output.ToString();
        }

        private static string ModeLabel(string mode) => mode switch
        {
            "" => "Ground",
            "j" => "Jump",
            "t" => "Tracked",
            "w" => "Wheeled",
            "h" => "Hover",
            "v" => "VTOL",
            "f" => "Foot",
            "m" => "Motorized",
            "s" => "Submersible",
            "a" => "Aerospace",
            "n" => "Naval",
            "g" => "WiGE",
            "r" => "Rail",
            _ => mode + " (printed)"
        };
    }
    internal sealed class UnitRangeFilters
    {
        private readonly (TMP_InputField Min, TMP_InputField Max)[] fields = new (TMP_InputField, TMP_InputField)[5];
        internal readonly List<RectTransform> Rows = new();
        internal bool Empty => fields.All(pair => pair.Min.text.Length == 0 && pair.Max.text.Length == 0);

        internal UnitRangeFilters(Transform parent, Action changed)
        {
            string[] captions = { "PV", "Size", "Short", "Medium", "Long" };
            for (int i = 0; i < captions.Length; i++)
            {
                string caption = captions[i];
                var row = HudWidgets.Rect(parent, caption + " range");
                HudWidgets.Surface(row, HudWidgets.Background);
                Rows.Add(row);
                var label = HudWidgets.Label(row, "Filter label", caption, 14, HudWidgets.Secondary);
                HudWidgets.Fill(label.rectTransform);
                label.rectTransform.anchorMax = new Vector2(.38f, 1);
                label.rectTransform.offsetMin = new Vector2(5, 0);
                fields[i] = (Field("Min", .38f, .69f), Field("Max", .69f, 1));

                TMP_InputField Field(string bound, float left, float right)
                {
                    var input = HudWidgets.Input(row, caption + " " + bound, bound, _ => changed());
                    input.contentType = TMP_InputField.ContentType.IntegerNumber;
                    input.characterLimit = 6;
                    input.textViewport.offsetMin = new Vector2(3, 2);
                    input.textViewport.offsetMax = new Vector2(-3, -2);
                    var placeholder = (TMP_Text)input.placeholder;
                    placeholder.fontSize = 13;
                    placeholder.alignment = TextAlignmentOptions.Center;
                    input.targetGraphic.color = HudWidgets.Graphite;
                    var rect = (RectTransform)input.transform;
                    HudWidgets.Fill(rect, 2);
                    rect.anchorMin = new Vector2(left, 0);
                    rect.anchorMax = new Vector2(right, 1);
                    return input;
                }
            }
        }

        internal void Reset()
        {
            foreach (var pair in fields)
            {
                pair.Min.SetTextWithoutNotify("");
                pair.Max.SetTextWithoutNotify("");
            }
        }

        internal bool Read(UnitCatalogQuery query)
        {
            bool valid = true;
            (query.MinimumPv, query.MaximumPv) = Range(0);
            (query.MinimumSize, query.MaximumSize) = Range(1);
            query.ShortDamage = Range(2);
            query.MediumDamage = Range(3);
            query.LongDamage = Range(4);
            return valid;

            (int?, int?) Range(int index)
            {
                valid &= UnitBrowser.ReadNumber(fields[index].Min.text, out var min);
                valid &= UnitBrowser.ReadNumber(fields[index].Max.text, out var max);
                valid &= !min.HasValue || !max.HasValue || min <= max;
                return (min, max);
            }
        }
    }
}