using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace AlphaStrike.Battlefield
{
    internal sealed partial class StrategicMapView
    {
        private static readonly int DefaultDate = 30611231;
        private readonly RectTransform root, viewport, world, sidebar, header;
        private readonly HudText status, readout;
        private readonly TMP_InputField search, date;
        private readonly Button[] matches = new Button[5];
        private readonly StrategicMapGeometry points;
        private readonly Action back;
        private readonly Task<StrategicAtlas> loading;
        private readonly Dictionary<(int Q, int R), List<StrategicMapGeometry.Cell>> chunks = new();
        private readonly Dictionary<(int Q, int R), StrategicMapGeometry> visible = new();
        private readonly Stack<StrategicMapGeometry> pool = new();
        private readonly List<(int Q, int R)> retire = new();
        private readonly List<StrategicMapGeometry.Segment> lines = new();
        private readonly List<StrategicMapGeometry.Marker> markers = new();
        private readonly List<HudText> labels = new();
        private readonly List<Rect> usedLabelBounds = new(110);
        private StrategicAtlas atlas;
        private StrategicSnapshot snapshot;
        private StrategicSystem selected;
        private Vector2 focus, goal;
        private float zoom = 1, desiredZoom = 1;
        private Vector2 size;
        private int labelIndex, currentDate = DefaultDate;
        private bool settled, borders = true, factionNames = true, systemNames = true, capitals = true, grid, connectors;
        internal bool IsOpen => root != null;

        internal StrategicMapView(Transform parent, Action returnToMenu)
        {
            back = returnToMenu;
            var assumptions = StrategicLocalSettings.Load();
            historyPolicy = new() { LatestCampaignStart = assumptions.LatestCampaignStart };
            daysPerJump = assumptions.DaysPerJump;
            root = HudWidgets.Rect(parent, "Strategic Map");
            HudWidgets.Fill(root);
            HudWidgets.Surface(root, new Color32(17, 20, 25, 255));
            root.SetAsLastSibling();
            header = Area(root, "Strategic header", 0, 1, 0, 41, 0, true);
            HudWidgets.Surface(header, HudWidgets.Title);
            var heading = RowLabel(header, "Strategic Map · Historical atlas", 20, 0, 38);
            heading.raycastTarget = false;
            var exit = (RectTransform)HudWidgets.Button(header, "Return from Strategic Map", "Return", Close).transform;
            HudWidgets.Anchor(exit, 1, 1);
            HudWidgets.Place(exit, -5, 4, 96, 32);
            CreateMapControls();
            viewport = Area(root, "Strategic map viewport", 0, .77f, 43, 0, 4);
            HudWidgets.Surface(viewport, new Color32(17, 20, 25, 255));
            viewport.gameObject.AddComponent<RectMask2D>();
            viewport.gameObject.AddComponent<StrategicViewportInput>().View = this;
            world = HudWidgets.Rect(viewport, "Territory chunks");
            HudWidgets.Anchor(world, .5f, .5f);
            points = HudWidgets.Rect(viewport, "System and route markers").gameObject.AddComponent<StrategicMapGeometry>();
            HudWidgets.Anchor(points.rectTransform, .5f, .5f);
            sidebar = Area(root, "Strategic information", .77f, 1, 43, 0, 6);
            HudWidgets.Surface(sidebar, HudWidgets.Graphite);
            search = HudWidgets.Input(sidebar, "Find system", "Name or historical name", _ => Search());
            InRow((RectTransform)search.transform, 7, 32);
            for (var index = 0; index < matches.Length; index++)
            {
                int slot = index;
                matches[index] = HudWidgets.Button(sidebar, "Strategic search result " + (index + 1), "", () => PickMatch(slot));
                InRow((RectTransform)matches[index].transform, 42 + 26 * index, 24);
                matches[index].gameObject.SetActive(false);
            }
            date = HudWidgets.Input(sidebar, "Strategic date", "YYYY-MM-DD");
            date.characterLimit = 10;
            date.SetTextWithoutNotify(StrategicDate.Label(DefaultDate));
            date.onEndEdit.AddListener(SetDate);
            InRow((RectTransform)date.transform, 44, 29, 0, .41f);
            Button(sidebar, "Historical presets", "Presets", ShowPresets, 44, .42f, .72f);
            Button(sidebar, "Frame atlas", "Frame", Fit, 44, .73f, 1);
            Toggle("Borders", () => borders, () => { borders = !borders; RefreshTerritory(); }, 80, 0, .5f);
            Toggle("Faction names", () => factionNames, () => factionNames = !factionNames, 80, .5f, 1);
            Toggle("Systems", () => systemNames, () => systemNames = !systemNames, 110, 0, .5f);
            Toggle("Capitals", () => capitals, () => capitals = !capitals, 110, .5f, 1);
            Toggle("Hex grid", () => grid, () => grid = !grid, 140, 0, .5f);
            Toggle("Connectors", () => connectors, () => connectors = !connectors, 140, .5f, 1);
            CreateNavigationControls();
            status = RowLabel(sidebar, "Loading external atlas…", 15, 239, 55);
            status.textWrappingMode = TextWrappingModes.Normal;
            status.alignment = TextAlignmentOptions.TopLeft;
            var scroll = HudWidgets.Scroll(sidebar, "Strategic details scroll", out var content);
            var scrollTop = DetailsTop();
            scroll.anchorMin = new Vector2(0, 0);
            scroll.anchorMax = Vector2.one;
            scroll.offsetMin = new Vector2(8, 9);
            scroll.offsetMax = new Vector2(-8, -scrollTop);
            readout = HudWidgets.Label(content, "System information", "", 16);
            readout.richText = false;
            readout.textWrappingMode = TextWrappingModes.Normal;
            readout.alignment = TextAlignmentOptions.TopLeft;
            HudWidgets.Fill(readout.rectTransform);
            var fitter = content.gameObject.AddComponent<ContentSizeFitter>();
            fitter.verticalFit = ContentSizeFitter.FitMode.PreferredSize;
            var layout = content.gameObject.AddComponent<VerticalLayoutGroup>();
            layout.childControlHeight = true;
            layout.childControlWidth = true;
            layout.childForceExpandHeight = false;
            var loadingPath = Path.Combine(StrategicCatalogFile.Folder, StrategicCatalog.FileName);
            loading = Task.Run(() => LoadAtlas(loadingPath));
        }

        private static StrategicAtlas LoadAtlas(string path)
        {
            if (!File.Exists(path) && !File.Exists(StrategicOverrides.PathName))
                throw new FileNotFoundException("Local strategic catalog is missing.", path);
            return new StrategicAtlas(StrategicOverrides.Apply(StrategicOverrides.LoadBaseline(), StrategicOverrides.Load()));
        }

        internal void Close()
        {
            if (!IsOpen) return;
            root.gameObject.SetActive(false);
            UnityEngine.Object.Destroy(root.gameObject);
            back();
        }

        internal void Tick(bool input)
        {
            if (!IsOpen) return;
            if (input && !EditorHistoryInput.Typing && UnityEngine.InputSystem.Keyboard.current?.escapeKey.wasPressedThisFrame == true)
            {
                if (picker != null) CloseMapPicker();
                else if (filterPanel != null) CloseFilter();
                else if (presetPanel != null) ClosePresets();
                else Close();
                return;
            }
            if (atlas == null && loading.IsCompleted && !settled)
            {
                settled = true;
                if (loading.IsCompletedSuccessfully)
                {
                    atlas = loading.Result;
                    BeginNavigation();
                    CenterOnTerra();
                    ApplyDate(currentDate);
                    Search();
                }
                else
                {
                    status.text = "Local strategic data unavailable.";
                    readout.text = (loading.Exception?.GetBaseException() is FileNotFoundException or DirectoryNotFoundException
                        ? "Convert your local MekHQ installation in Unity: Tools → AlphaStrike → Convert local MekHQ strategic data."
                        : loading.Exception?.GetBaseException().Message) + "\n\n" + StrategicCatalogFile.Folder;
                }
            }
            TickNavigation();
            TickHistory();
            if (snapshot == null) return;
            var rect = viewport.rect.size;
            if (rect != size) { size = rect; markersDirty = true; }
            if (focus != goal || !Mathf.Approximately(zoom, desiredZoom))
            {
                var blend = 1f - Mathf.Exp(-20 * Time.unscaledDeltaTime);
                focus = Vector2.Distance(focus, goal) < .001f ? goal : Vector2.Lerp(focus, goal, blend);
                zoom = Mathf.Abs(zoom - desiredZoom) < .001f ? desiredZoom : Mathf.Lerp(zoom, desiredZoom, blend);
                markersDirty = true;
            }
            if (!markersDirty) return;
            markersDirty = false;
            world.localScale = new Vector3(zoom, zoom, 1);
            world.anchoredPosition = -focus * zoom;
            DrawVisible();
        }

        private bool markersDirty = true;
        private StrategicSystem[] found = Array.Empty<StrategicSystem>();

        private void Search()
        {
            found = atlas?.Search(search.text, int.MaxValue).Where(Displayed).Take(matches.Length).ToArray() ?? Array.Empty<StrategicSystem>();
            for (var i = 0; i < matches.Length; i++)
            {
                var show = i < found.Length;
                matches[i].gameObject.SetActive(show);
                if (!show) continue;
                var text = matches[i].GetComponentInChildren<HudText>();
                text.richText = false;
                text.text = found[i].NameAt(currentDate);
                text.overflowMode = TextOverflowModes.Ellipsis;
                text.textWrappingMode = TextWrappingModes.NoWrap;
            }
        }

        private void PickMatch(int slot)
        {
            if (slot >= found.Length) return;
            var system = found[slot];
            search.SetTextWithoutNotify("");
            Search();
            Select(system);
            goal = StrategicMapGeometry.Center(system.Q, system.R);
            desiredZoom = Mathf.Max(desiredZoom, 12);
        }

        private void SetDate(string text)
        {
            var value = StrategicDate.Parse(text.Trim());
            if (value == 0)
            {
                date.SetTextWithoutNotify(StrategicDate.Label(currentDate));
                status.text = "Enter a valid date as YYYY-MM-DD.";
                return;
            }
            presetNote = null;
            ApplyDate(value);
        }

        private Task<StrategicSnapshot> snapshotLoading;
        private int requestedDate = DefaultDate;

        private void ApplyDate(int value)
        {
            if (atlas == null) return;
            requestedDate = value;
            date.SetTextWithoutNotify(StrategicDate.Label(value));
            if (snapshotLoading == null && snapshot?.Date != value) StartSnapshot(value);
        }

        private void StartSnapshot(int value)
        {
            status.text = "Loading ownership · " + StrategicDate.Label(value);
            snapshotLoading = Task.Run(() => atlas.Snapshot(value));
        }

        private void TickHistory()
        {
            if (snapshotLoading == null || !snapshotLoading.IsCompleted) return;
            var result = snapshotLoading;
            snapshotLoading = null;
            if (!result.IsCompletedSuccessfully)
            {
                status.text = "Cannot load this date: " + result.Exception?.GetBaseException().Message;
                return;
            }
            if (result.Result.Date != requestedDate) { StartSnapshot(requestedDate); return; }
            CommitDate(result.Result);
        }

        private void CommitDate(StrategicSnapshot result)
        {
            var value = result.Date;
            currentDate = value;
            snapshot = result;
            RefreshDisplayedSystems();
            if (selected != null && !Displayed(selected)) selected = null;
            date.SetTextWithoutNotify(StrategicDate.Label(value));
            var availability = value < 20861031 || value > 31521231 ? " · Outside recorded ownership" :
                historyPolicy.CanStart(value) ? "" : " · Campaign start locked";
            status.text = $"{atlas.Named.Count:N0} systems · {StrategicDate.Label(value)}{availability}";
            if (presetNote != null) status.text += "\n" + presetNote;
            search.transform.SetAsLastSibling();
            foreach (var button in matches) button.transform.SetAsLastSibling();
            RefreshTerritory();
            RefreshRoute();
            Search();
            ShowSystem();
        }

        private void RefreshTerritory()
        {
            if (snapshot == null) return;
            foreach (var graphic in visible.Values) Release(graphic);
            visible.Clear();
            chunks.Clear();
            foreach (var entry in snapshot.Territory)
            {
                var chunk = StrategicAtlas.Chunk(entry.Key.Q, entry.Key.R);
                if (!chunks.TryGetValue(chunk, out var cells)) chunks[chunk] = cells = new();
                var claims = entry.Value;
                cells.Add(new StrategicMapGeometry.Cell(entry.Key, ModeColor(claims, entry.Key), CellColor(claims), BorderGroup(claims)));
            }
            markersDirty = true;
        }

        private Color CellColor(StrategicSnapshot.Claims claims)
        {
            if (claims.State == StrategicOwnership.Owned && atlas.Factions.TryGetValue(claims.Owners[0], out var faction) && faction.Rgb is int rgb)
                return Color.Lerp(new Color32(18, 22, 27, 255), new Color32((byte)(rgb >> 16), (byte)(rgb >> 8), (byte)rgb, 255), .4f);
            return claims.State switch
            {
                StrategicOwnership.Contested => new Color32(116, 76, 111, 255),
                StrategicOwnership.Independent => new Color32(92, 96, 80, 255),
                StrategicOwnership.Abandoned => new Color32(45, 44, 47, 255),
                _ => new Color32(31, 35, 42, 255)
            };
        }

        private static string BorderGroup(StrategicSnapshot.Claims claims) => claims.State switch
        {
            StrategicOwnership.Owned or StrategicOwnership.Independent or StrategicOwnership.Contested => claims.Key,
            _ => null
        };

        private void Fit()
        {
            if (atlas == null || atlas.Named.Count == 0) return;
            var min = new Vector2((float)atlas.Named.Values.Min(s => s.X), (float)atlas.Named.Values.Min(s => s.Y));
            var max = new Vector2((float)atlas.Named.Values.Max(s => s.X), (float)atlas.Named.Values.Max(s => s.Y));
            FrameBounds(min, max, 60);
        }

        private void CenterOnTerra()
        {
            var span = new Vector2(470, 470);
            FrameBounds(-span, span, 35);
            (focus, zoom) = (goal, desiredZoom);
        }

        private void FrameBounds(Vector2 min, Vector2 max, float margin)
        {
            goal = (max + min) * .5f;
            var viewSize = viewport.rect.size - Vector2.one * margin;
            desiredZoom = Mathf.Clamp(Mathf.Min(viewSize.x / Mathf.Max(4, max.x - min.x),
                viewSize.y / Mathf.Max(4, max.y - min.y)), .08f, 40);
            markersDirty = true;
        }

        internal void Pan(Vector2 from, Vector2 to, Camera camera)
        {
            if (snapshot == null || !Local(from, camera, out var a) || !Local(to, camera, out var b)) return;
            focus = goal = (goal + (a - b) / zoom);
            markersDirty = true;
        }

        internal void Zoom(float scroll, Vector2 screen, Camera camera)
        {
            if (snapshot == null || !Local(screen, camera, out var cursor)) return;
            var next = Mathf.Clamp(desiredZoom * Mathf.Pow(1.18f, Mathf.Clamp(scroll, -6, 6)), .08f, 64);
            goal += cursor * (1f / desiredZoom - 1f / next);
            desiredZoom = next;
        }

        internal void Pick(Vector2 screen, Camera camera)
        {
            if (atlas == null || !Local(screen, camera, out var position)) return;
            position = position / zoom + focus;
            var cell = StrategicHex.Cell(position.x, position.y);
            atlas.Named.TryGetValue(cell, out var system);
            if (system != null && !Displayed(system)) system = null;
            if (system == null && zoom < 8)
            {
                var radius = 9 / zoom;
                system = Nearest(position, radius);
            }
            Select(system);
        }

        private StrategicSystem Nearest(Vector2 point, float radius)
        {
            var best = radius * radius;
            StrategicSystem selectedSystem = null;
            var bounds = ChunkBounds(point, new Vector2(radius, radius));
            for (var q = bounds.MinQ; q <= bounds.MaxQ; q++)
            for (var r = bounds.MinR; r <= bounds.MaxR; r++)
                if (atlas.Chunks.TryGetValue((q, r), out var systems))
                    foreach (var system in systems)
                    {
                        if (system.Connector || !Displayed(system)) continue;
                        var d = (StrategicMapGeometry.Center(system.Q, system.R) - point).sqrMagnitude;
                        if (d < best || d == best && string.CompareOrdinal(system.Id, selectedSystem?.Id) < 0)
                            (best, selectedSystem) = (d, system);
                    }
            return selectedSystem;
        }

        private void Select(StrategicSystem system)
        {
            selected = system;
            markersDirty = true;
            RefreshRoute();
            ShowSystem();
        }

        private void ShowSystem()
        {
            if (snapshot == null) return;
            if (selected == null)
            {
                readout.text = "Select a system on the map or search by name.\n\nDrag to pan. Scroll to zoom.\n\nTerritory is an approximation of dated ownership.\n\nContested · Purple\nIndependent · Olive\nAbandoned · Dark grey\nUnknown / unclaimed · Slate" +
                    (routeOrigin == null ? "" : "\n\nRoute from " + routeOrigin.NameAt(currentDate) + ". Select a destination.");
                return;
            }
            var claims = snapshot.Ownership[selected.Id];
            var ownerNames = claims.Owners.Select(OwnerName);
            var lines = new List<string> { selected.NameAt(currentDate), claims.State.ToString() };
            if (claims.Owners.Length != 0) lines.Add(string.Join(" / ", ownerNames));
            lines.Add(FormattableString.Invariant($"Original  {selected.X:0.###}, {selected.Y:0.###} LY"));
            lines.Add($"Hex  {selected.Q}, {selected.R}");
            AddDetails(lines);
            readout.text = string.Join("\n", lines);
        }

        private string OwnerName(string owner) => atlas.Factions.TryGetValue(owner, out var faction)
            ? faction.ValueAt("name", currentDate, faction.Name) : owner;

        private void AddDetails(List<string> rows)
        {
            AppendRoute(rows);
            AppendStrategicDetails(rows);
        }
        partial void AppendStrategicDetails(List<string> rows);

        private bool Local(Vector2 screen, Camera camera, out Vector2 result)
        {
            if (!RectTransformUtility.ScreenPointToLocalPointInRectangle(viewport, screen, camera, out result)) return false;
            result -= viewport.rect.center;
            return true;
        }

        private static (int MinQ, int MaxQ, int MinR, int MaxR) ChunkBounds(Vector2 center, Vector2 half)
        {
            var low = StrategicHex.Cell(center.x - half.x, center.y - half.y);
            var high = StrategicHex.Cell(center.x + half.x, center.y + half.y);
            var lowR = StrategicHex.Cell(center.x + half.x, center.y - half.y);
            var highR = StrategicHex.Cell(center.x - half.x, center.y + half.y);
            var first = StrategicAtlas.Chunk(low.Q - 1, lowR.R - 1);
            var last = StrategicAtlas.Chunk(high.Q + 1, highR.R + 1);
            return (first.Q, last.Q, first.R, last.R);
        }

        private void DrawVisible()
        {
            var half = size / (2 * zoom);
            var bounds = ChunkBounds(focus, half);
            retire.Clear();
            foreach (var entry in visible)
                if (entry.Key.Q < bounds.MinQ || entry.Key.Q > bounds.MaxQ || entry.Key.R < bounds.MinR || entry.Key.R > bounds.MaxR)
                    retire.Add(entry.Key);
            foreach (var cell in retire) { Release(visible[cell]); visible.Remove(cell); }
            lines.Clear();
            markers.Clear();
            usedLabelBounds.Clear();
            labelIndex = 0;
            for (var q = bounds.MinQ; q <= bounds.MaxQ; q++)
            for (var r = bounds.MinR; r <= bounds.MaxR; r++)
            {
                var key = (q, r);
                if (!visible.ContainsKey(key) && chunks.TryGetValue(key, out var cells)) MakeChunk(key, cells);
                if (atlas.Chunks.TryGetValue(key, out var systems))
                    foreach (var system in systems) DrawSystem(system);
            }
            if (factionNames && zoom < 8)
                foreach (var row in snapshot.RegionalLabels)
                {
                    var system = row.Value.System;
                    var point = Screen(StrategicMapGeometry.Center(system.Q, system.R));
                    Label(point + new Vector2(0, 11), OwnerName(row.Key), Color.Lerp(CellColor(row.Value), HudWidgets.Ink, .66f), 14);
                }
            if (grid && zoom >= 12) DrawGrid();
            DrawNavigation();
            DrawSpecialMarkers();
            if (selected != null)
                markers.Add(new StrategicMapGeometry.Marker(Screen(StrategicMapGeometry.Center(selected.Q, selected.R)),
                    HudWidgets.Amber, Mathf.Max(7, zoom), outline: true));
            points.rectTransform.sizeDelta = size;
            points.Draw(lines, markers);
            for (var i = labelIndex; i < labels.Count; i++) labels[i].gameObject.SetActive(false);
        }

        private void DrawSystem(StrategicSystem system)
        {
            if (system.Connector ? !connectors : !Displayed(system)) return;
            var point = Screen(system.Connector ? new Vector2((float)system.X, (float)system.Y) :
                StrategicMapGeometry.Center(system.Q, system.R));
            if (!Inside(point)) return;
            var capital = !system.Connector && capitals && snapshot.Capitals.ContainsKey(system.Id);
            Color tint = system.Connector ? (Color)new Color32(94, 136, 161, 170) : HudWidgets.Ink;
            if (!system.Connector && snapshot.Ownership[system.Id].State is StrategicOwnership.Unknown or
                StrategicOwnership.Abandoned or StrategicOwnership.Undiscovered or StrategicOwnership.Unclaimed)
                tint = new Color32(141, 148, 158, 195);
            markers.Add(new StrategicMapGeometry.Marker(point, capital ? HudWidgets.Amber : tint,
                capital ? 4.5f : system.Connector ? 1.2f : Mathf.Clamp(zoom * .35f, 1, 3), star: capital));
            if (showProduction && !system.Connector && productionSites.Contains(system.Id))
                markers.Add(new StrategicMapGeometry.Marker(point + new Vector2(4, 4), new Color32(239, 168, 103, 255), 2.3f));
            if (systemNames && (capital && zoom >= 3 || !system.Connector && zoom >= 7))
                Label(point + Vector2.right * (system == selected ? Mathf.Max(9, zoom * 1.17f + 3) : 8),
                    system.NameAt(currentDate), capital ? HudWidgets.Amber : HudWidgets.Ink, 13);
        }

        private void DrawGrid()
        {
            var low = StrategicHex.Cell(focus.x - size.x / (2 * zoom), focus.y - size.y / (2 * zoom));
            var high = StrategicHex.Cell(focus.x + size.x / (2 * zoom), focus.y + size.y / (2 * zoom));
            var span = Mathf.CeilToInt(size.x / (2 * zoom * (float)StrategicHex.RootThree));
            for (var q = low.Q - 2; q <= high.Q + 2; q++)
            for (var r = low.R - span - 2; r <= high.R + span + 2; r++)
            {
                var center = Screen(StrategicMapGeometry.Center(q, r));
                if (!Inside(center, 2 * zoom) || lines.Count > 6500) continue;
                for (var i = 0; i < 3; i++)
                {
                    var a = i * Mathf.PI / 3;
                    var b = (i + 1) * Mathf.PI / 3;
                    var radius = zoom * (float)(StrategicHex.Pitch / StrategicHex.RootThree);
                    lines.Add(new StrategicMapGeometry.Segment(center + radius * new Vector2(Mathf.Cos(a), Mathf.Sin(a)),
                        center + radius * new Vector2(Mathf.Cos(b), Mathf.Sin(b)), new Color32(145, 161, 181, 65), .65f));
                }
            }
        }

        private void MakeChunk((int Q, int R) key, List<StrategicMapGeometry.Cell> cells)
        {
            var graphic = pool.Count > 0 ? pool.Pop() : HudWidgets.Rect(world, "Territory batch").gameObject.AddComponent<StrategicMapGeometry>();
            var rect = graphic.rectTransform;
            HudWidgets.Anchor(rect, .5f, .5f);
            var start = StrategicMapGeometry.Center(key.Q * StrategicAtlas.ChunkSide, key.R * StrategicAtlas.ChunkSide);
            var end = StrategicMapGeometry.Center((key.Q + 1) * StrategicAtlas.ChunkSide, (key.R + 1) * StrategicAtlas.ChunkSide);
            rect.anchoredPosition = (start + end) * .5f;
            rect.sizeDelta = end - start + new Vector2(6, 6);
            graphic.gameObject.SetActive(true);
            graphic.Configure(cells, snapshot, borders);
            visible.Add(key, graphic);
        }

        private void Release(StrategicMapGeometry graphic)
        {
            graphic.gameObject.SetActive(false);
            if (pool.Count < 512) pool.Push(graphic);
            else UnityEngine.Object.Destroy(graphic.gameObject);
        }

        private Vector2 Screen(Vector2 point) => (point - focus) * zoom;
        private bool Inside(Vector2 point, float extra = 0) =>
            Mathf.Abs(point.x) < size.x * .5f + extra && Mathf.Abs(point.y) < size.y * .5f + extra;

        private void Label(Vector2 point, string value, Color tint, int font)
        {
            if (labelIndex >= 110 || !Inside(point)) return;
            var width = Mathf.Min(180, Mathf.Max(24, value.Length * font * .53f + 8));
            var rectangle = new Rect(point.x - 3, point.y - 9, width + 7, 18);
            foreach (var other in usedLabelBounds) if (rectangle.Overlaps(other)) return;
            usedLabelBounds.Add(rectangle);
            if (labelIndex == labels.Count)
            {
                var label = HudWidgets.Label(viewport, "Atlas label", "", font);
                HudWidgets.Anchor(label.rectTransform, .5f, .5f);
                label.textWrappingMode = TextWrappingModes.NoWrap;
                label.overflowMode = TextOverflowModes.Ellipsis;
                label.richText = false;
                labels.Add(label);
            }
            var text = labels[labelIndex++];
            text.gameObject.SetActive(true);
            text.rectTransform.anchoredPosition = point + new Vector2(width * .5f, 0);
            text.rectTransform.sizeDelta = new Vector2(width, 20);
            if (text.text != value) text.text = value;
            text.color = tint;
            text.fontSize = font;
        }

        private static RectTransform Area(Transform parent, string name, float left, float right,
            float top, float bottom, float padding, bool topRow = false)
        {
            var rect = HudWidgets.Rect(parent, name);
            rect.anchorMin = new Vector2(left, topRow ? 1 : 0);
            rect.anchorMax = new Vector2(right, 1);
            rect.offsetMin = new Vector2(padding, topRow ? -bottom : bottom);
            rect.offsetMax = new Vector2(-padding, -top);
            return rect;
        }

        private static void InRow(RectTransform child, float top, float height, float left = 0, float right = 1)
        {
            child.anchorMin = new Vector2(left, 1);
            child.anchorMax = new Vector2(right, 1);
            child.offsetMin = new Vector2(6, -top - height);
            child.offsetMax = new Vector2(-6, -top);
        }

        private static Button Button(Transform parent, string name, string caption, Action action, float top, float left, float right)
        {
            var button = HudWidgets.Button(parent, name, caption, action);
            InRow((RectTransform)button.transform, top, 26, left, right);
            return button;
        }

        private static HudText RowLabel(Transform parent, string caption, int font, float top, float height)
        {
            var text = HudWidgets.Label(parent, caption, caption, font);
            InRow(text.rectTransform, top, height);
            return text;
        }

        private void Toggle(string caption, Func<bool> value, Action action, float y, float left, float right)
        {
            HudText text = null;
            var button = Button(sidebar, caption, "", () =>
            {
                action();
                text.text = caption + (value() ? " · On" : " · Off");
                text.color = value() ? HudWidgets.Amber : HudWidgets.Ink;
                markersDirty = true;
            }, y, left, right);
            text = button.GetComponentInChildren<HudText>();
            text.text = caption + (value() ? " · On" : " · Off");
            text.color = value() ? HudWidgets.Amber : HudWidgets.Ink;
        }

        private static int DetailsTop() => 301;
    }

    internal sealed class StrategicViewportInput : MonoBehaviour, IBeginDragHandler, IDragHandler, IEndDragHandler,
        IPointerClickHandler, IScrollHandler
    {
        internal StrategicMapView View;
        private bool dragged;
        public void OnBeginDrag(PointerEventData data) => dragged = true;
        public void OnDrag(PointerEventData data) => View.Pan(data.position - data.delta, data.position, data.pressEventCamera);
        public void OnEndDrag(PointerEventData data) => dragged = false;
        public void OnPointerClick(PointerEventData data)
        {
            if (!dragged && data.button == PointerEventData.InputButton.Left &&
                (data.position - data.pressPosition).sqrMagnitude < 25) View.Pick(data.position, data.pressEventCamera);
        }
        public void OnScroll(PointerEventData data) => View.Zoom(data.scrollDelta.y, data.position, data.enterEventCamera);
    }
}
