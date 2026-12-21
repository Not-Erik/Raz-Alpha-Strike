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
        private readonly RectTransform root, viewport, sidebar, header;
        private readonly HudText status, readout;
        private readonly TMP_InputField search, date;
        private readonly Button[] matches = new Button[5];
        private readonly StrategicMapRenderer renderer;
        private readonly Canvas parentCanvas;
        private readonly Action back;
        private readonly Task<StrategicAtlas> loading;
        private CampaignState campaign;
        private readonly LocalUnitDatabase campaignCatalog;
        private readonly CampaignFileStore campaignStore;
        private readonly HudText heading;
        private CampaignEconomyView economyView;
        private CampaignEconomy economy;
        private CampaignPersonnel personnel;
        private CampaignPersonnelView personnelView;
        private CampaignWorkshop workshop;
        private CampaignWorkshopView workshopView;
        private CampaignContracts contracts;
        private CampaignContractsView contractsView;
        private CampaignSession campaignSession;
        private bool initialCampaignFocus;
        private readonly List<Rect> usedLabelBounds = new(110);
        private StrategicAtlas atlas;
        private StrategicHexLayout geometry;
        private readonly Dictionary<int, StrategicSnapshot> snapshots = new();
        private readonly Queue<int> snapshotOrder = new();
        private StrategicSnapshot snapshot;
        private StrategicSystem selected;
        private Vector2 focus, goal;
        private float zoom = 1, desiredZoom = 1;
        private Vector2 size;
        private int labelIndex, currentDate = DefaultDate;
        private bool settled, borders = true, factionNames = true, systemNames = true, capitals = true, grid, connectors;
        internal bool IsOpen => root != null;

        internal StrategicMapView(Transform parent, Action returnToMenu, CampaignState campaign = null,
            Task<StrategicAtlas> atlasLoad = null, LocalUnitDatabase campaignCatalog = null, CampaignFileStore campaignStore = null,
            Func<CampaignBattleWorkspace, ArmyBattleSetup, bool, string> launchTrack = null, Func<ArmyBuilderView.RuleState> trackRules = null)
        {
            back = returnToMenu;
            this.campaign = campaign;
            this.campaignCatalog = campaignCatalog;
            this.campaignStore = campaignStore;
            this.launchTrack = launchTrack;
            this.trackRules = trackRules;
            if (campaign != null)
            {
                currentDate = CampaignCalendar.FirstDay(campaign.Month);
                playerSystemId = campaign.LocationSystemId;
            }
            var assumptions = StrategicLocalSettings.Load();
            historyPolicy = new() { LatestCampaignStart = assumptions.LatestCampaignStart };
            daysPerJump = assumptions.DaysPerJump;
            root = HudWidgets.Rect(parent, "Strategic Map");
            HudWidgets.Fill(root);
            HudWidgets.Surface(root, new Color32(17, 20, 25, 255));
            root.SetAsLastSibling();
            header = Area(root, "Strategic header", 0, 1, 0, 41, 0, true);
            HudWidgets.Surface(header, HudWidgets.Title);
            heading = RowLabel(header, campaign == null ? "Strategic Map · Historical atlas" :
                $"{campaign.CompanyName} · {campaign.Treasury:N0} C-Bills", 20, 0, 38);
            heading.richText = false;
            heading.rectTransform.anchorMax = new Vector2(.46f, 1);
            heading.textWrappingMode = TextWrappingModes.NoWrap;
            heading.overflowMode = TextOverflowModes.Ellipsis;
            heading.raycastTarget = false;
            var exit = (RectTransform)(campaign == null
                ? HudWidgets.Button(header, "Return from Strategic Map", "Return", Close)
                : CreateHeadquartersMenu()).transform;
            HudWidgets.Anchor(exit, 1, 1);
            HudWidgets.Place(exit, -5, 4, campaign == null ? 96 : 36, 32);
            CreateMapControls();
            viewport = Area(root, "Strategic map viewport", campaign == null ? 0 : .21f, .77f, 43, campaign == null ? 0 : 49, 4);
            HudWidgets.Surface(viewport, new Color32(17, 20, 25, 255));
            viewport.gameObject.AddComponent<RectMask2D>();
            viewport.gameObject.AddComponent<StrategicViewportInput>().View = this;
            renderer = new StrategicMapRenderer(viewport);
            root.gameObject.AddComponent<StrategicAtlasLifetime>().Renderer = renderer;
            parentCanvas = parent.GetComponentInParent<Canvas>();
            sidebar = Area(root, "Strategic information", .77f, 1, 43, campaign == null ? 0 : 49, 6);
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
            date.SetTextWithoutNotify(StrategicDate.Label(currentDate));
            date.readOnly = campaign != null;
            date.onEndEdit.AddListener(SetDate);
            InRow((RectTransform)date.transform, 44, 29, 0, .41f);
            Button(sidebar, "Historical presets", "Presets", ShowPresets, 44, .42f, .72f).gameObject.SetActive(campaign == null);
            Button(sidebar, "Frame atlas", "Frame", Fit, 44, .73f, 1);
            Toggle("Borders", () => borders, () => { borders = !borders; renderer.Borders(borders); }, 80, 0, .5f);
            Toggle("Faction names", () => factionNames, () => factionNames = !factionNames, 80, .5f, 1);
            Toggle("Systems", () => systemNames, () => systemNames = !systemNames, 110, 0, .5f);
            Toggle("Capitals", () => capitals, () => { capitals = !capitals; RefreshMarkers(); }, 110, .5f, 1);
            Toggle("Hex grid", () => grid, () => grid = !grid, 140, 0, .5f);
            Toggle("Connectors", () => connectors, () => { connectors = !connectors; RefreshMarkers(); RefreshConnections(); }, 140, .5f, 1);
            CreateNavigationControls();
            status = RowLabel(sidebar, "Loading external atlas…", 15, 239, 55);
            status.textWrappingMode = TextWrappingModes.Normal;
            status.alignment = TextAlignmentOptions.TopLeft;
            var scroll = HudWidgets.Scroll(sidebar, "Strategic details scroll", out var content);
            var scrollTop = DetailsTop();
            scroll.anchorMin = new Vector2(0, 0);
            scroll.anchorMax = Vector2.one;
            scroll.offsetMin = new Vector2(8, campaign == null ? 9 : 44);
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
            if (campaign != null) AddHeadquarters();
            loading = atlasLoad ?? StartAtlasLoad();
        }

        internal static Task<StrategicAtlas> StartAtlasLoad()
        {
            var path = Path.Combine(StrategicCatalogFile.Folder, StrategicCatalog.FileName);
            return Task.Run(() => LoadAtlas(path));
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
            renderer.Dispose();
            root.gameObject.SetActive(false);
            UnityEngine.Object.Destroy(root.gameObject);
            back();
        }

        internal void Tick(bool input)
        {
            if (!IsOpen) return;
            if (input && !EditorHistoryInput.Typing && UnityEngine.InputSystem.Keyboard.current?.escapeKey.wasPressedThisFrame == true)
            {
                if (contractsView?.IsOpen == true) contractsView.Back();
                else if (workshopView?.IsOpen == true) workshopView.Back();
                else if (personnelView?.IsOpen == true) personnelView.Back();
                else if (economyView?.IsOpen == true) economyView.Close();
                else if (headquartersMenu != null) CloseHeadquartersMenu();
                else if (picker != null) CloseMapPicker();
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
                    geometry = atlas.Geometry;
                    BeginNavigation();
                    CenterOnTerra();
                    ApplyDate(currentDate);
                    Search();
                    RefreshHeadquarters();
                }
                else
                {
                    status.text = "Local strategic data unavailable.";
                    readout.text = (loading.Exception?.GetBaseException() is FileNotFoundException or DirectoryNotFoundException
                        ? "Convert your local MekHQ installation in Unity: Tools → AlphaStrike → Convert local MekHQ strategic data."
                        : loading.Exception?.GetBaseException().Message) + "\n\n" + StrategicCatalogFile.Folder;
                }
            }
            if (personnelView?.IsOpen == true) personnelView.Tick();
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
            }
            if (markersDirty || Time.unscaledTime >= nextLabels &&
                ((focus - lastLabelFocus).sqrMagnitude * zoom * zoom > 144 ||
                 Mathf.Abs(zoom - lastLabelZoom) > zoom * .075f))
            {
                DrawLabels();
                (nextLabels, lastLabelFocus, lastLabelZoom, markersDirty) = (Time.unscaledTime + .12f, focus, zoom, false);
            }
            renderer.Present(focus, size, zoom, grid, parentCanvas.scaleFactor);
        }

        private Vector2 lastLabelFocus;
        private float nextLabels, lastLabelZoom;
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
            goal = WorldPoint(system);
            desiredZoom = Mathf.Max(desiredZoom, 12);
        }

        private void SetDate(string text)
        {
            if (campaign != null) return;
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
            if (snapshotLoading == null && (snapshot?.Date != value || snapshotMilitaryRevision != (military?.PoliticalRevision ?? -1)))
                ResolveSnapshot(value);
        }

        private void ResolveSnapshot(int value)
        {
            if (campaign == null && snapshots.TryGetValue(value, out var known)) { CommitDate(known); return; }
            status.text = "Loading ownership · " + StrategicDate.Label(value);
            var worlds = militaryWorlds;
            var prior = worlds != null && snapshotMilitaryRevision == military.PoliticalRevision ? snapshot : null;
            pendingMilitaryRevision = military?.PoliticalRevision ?? -1;
            snapshotLoading = Task.Run(() => worlds == null ? atlas.Snapshot(value) : atlas.Snapshot(value, worlds, prior));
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
            if (campaign == null && !snapshots.ContainsKey(result.Result.Date))
            {
                if (snapshotOrder.Count >= 3) snapshots.Remove(snapshotOrder.Dequeue());
                snapshots.Add(result.Result.Date, result.Result);
                snapshotOrder.Enqueue(result.Result.Date);
            }
            if (result.Result.Date != requestedDate || pendingMilitaryRevision != (military?.PoliticalRevision ?? -1))
            { ResolveSnapshot(requestedDate); return; }
            snapshotMilitaryRevision = pendingMilitaryRevision;
            CommitDate(result.Result);
        }

        private void CommitDate(StrategicSnapshot result)
        {
            var value = result.Date;
            currentDate = value;
            snapshot = result;
            RefreshDisplayedSystems();
            if (selected != null && !Displayed(selected)) selected = null;
            RefreshMarkers();
            date.SetTextWithoutNotify(StrategicDate.Label(value));
            var availability = value < 20861031 || value > 31521231 ? " · Outside recorded ownership" :
                historyPolicy.CanStart(value) ? "" : " · Campaign start locked";
            status.text = $"{atlas.Named.Count:N0} systems · {StrategicDate.Label(value)}{availability}";
            if (presetNote != null) status.text += "\n" + presetNote;
            search.transform.SetAsLastSibling();
            foreach (var button in matches) button.transform.SetAsLastSibling();
            RefreshTerritory();
            RefreshConnections();
            RefreshWarOverlay();
            if (!initialCampaignFocus && campaign != null && atlas.Systems.TryGetValue(campaign.LocationSystemId, out var home))
            {
                initialCampaignFocus = true;
                Select(home);
                focus = goal = WorldPoint(home);
                zoom = desiredZoom = 12;
            }
            RefreshRoute();
            Search();
            ShowSystem();
        }

        private void RefreshTerritory()
        {
            if (snapshot == null) return;
            var appearance = mode == StrategicMapMode.Political
                ? (showContested ? 1 : 0) | (showAbandoned ? 2 : 0) : filterRevision;
            if (renderer.UseTerrain(snapshot, mode, appearance, borders)) return;
            var colors = new Dictionary<(int Q, int R), (Color32 Color, string Group)>();
            var source = mode == StrategicMapMode.Political ? snapshot.Territory :
                geometry.Occupied.ToDictionary(pair => pair.Key, pair => snapshot.Ownership[pair.Value.Id]);
            foreach (var (cell, claim) in source)
            {
                if (mode != StrategicMapMode.Political && !Displayed(claim.System) ||
                    !showContested && claim.State == StrategicOwnership.Contested ||
                    !showAbandoned && claim.State == StrategicOwnership.Abandoned) continue;
                colors.Add(cell, (ModeColor(claim), mode == StrategicMapMode.Political ? claim.Key : null));
            }
            renderer.Terrain(snapshot, mode, appearance, borders, colors);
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
            if (snapshot == null || !Local(screen, camera, out var position)) return;
            position = position / zoom + focus;
            var cell = geometry.Cell(position.x, position.y);
            geometry.Occupied.TryGetValue(cell, out var system);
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
                if (geometry.Chunks.TryGetValue((q, r), out var systems))
                    foreach (var system in systems)
                    {
                        if (system.Connector || !Displayed(system)) continue;
                        var d = (WorldPoint(system) - point).sqrMagnitude;
                        if (d < best || d == best && string.CompareOrdinal(system.Id, selectedSystem?.Id) < 0)
                            (best, selectedSystem) = (d, system);
                    }
            return selectedSystem;
        }

        private void Select(StrategicSystem system)
        {
            selected = system;
            if (mode == StrategicMapMode.Diplomacy && system != null && militaryWorlds != null &&
                militaryWorlds.TryGetValue(system.Id, out var focusWorld) && focusWorld.Owner != militaryFocusFaction)
            {
                militaryFocusFaction = focusWorld.Owner;
                filterRevision++;
                RefreshTerritory();
            }
            markersDirty = true;
            RefreshRoute();
            ShowSystem();
        }

        private void ShowSystem()
        {
            if (snapshot == null) return;
            if (selected == null)
            {
                readout.text = "Select a system on the map or search by name.\n\nDrag to pan. Scroll to zoom.\n\nPolitical colors follow dated ownership and nearby named systems.\n\nContested · Purple\nIndependent · Olive\nAbandoned · Dark grey\nUnknown / unclaimed · Slate" +
                    (routeOrigin == null ? "" : "\n\nRoute from " + routeOrigin.NameAt(currentDate) + ". Select a destination.");
                return;
            }
            var claims = snapshot.Ownership[selected.Id];
            var ownerNames = claims.Owners.Select(OwnerName);
            var lines = new List<string> { selected.NameAt(currentDate), claims.State.ToString() };
            if (claims.Owners.Length != 0) lines.Add(string.Join(" / ", ownerNames));
            lines.Add(FormattableString.Invariant($"Original  {selected.X:0.###}, {selected.Y:0.###} LY"));
            var placement = geometry.Positions[selected.Id];
            lines.Add($"Hex  {placement.Assigned.Q}, {placement.Assigned.R} · 10 LY");
            if (placement.Steps != 0) lines.Add($"Display relocation  {placement.Steps} hex(es)");
            bool front = activeFronts?.ContainsKey(selected.Id) == true ||
                mode is StrategicMapMode.Military or StrategicMapMode.Logistics;
            if (front) AppendMilitaryDetails(lines);
            AddDetails(lines);
            if (!front) AppendMilitaryDetails(lines);
            readout.text = string.Join("\n", lines);
        }

        private string OwnerName(string owner) => snapshot != null && snapshot.FactionNames.TryGetValue(owner, out var name)
            ? name : owner;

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

        private (int MinQ, int MaxQ, int MinR, int MaxR) ChunkBounds(Vector2 center, Vector2 half)
        {
            var low = geometry.Cell(center.x - half.x, center.y - half.y);
            var high = geometry.Cell(center.x + half.x, center.y + half.y);
            var lowR = geometry.Cell(center.x + half.x, center.y - half.y);
            var highR = geometry.Cell(center.x - half.x, center.y + half.y);
            var first = StrategicAtlas.Chunk(low.Q - 1, lowR.R - 1);
            var last = StrategicAtlas.Chunk(high.Q + 1, highR.R + 1);
            return (first.Q, last.Q, first.R, last.R);
        }

        private void DrawLabels()
        {
            using var profile = StrategicMapBenchmark.ViewportMarker.Auto();
            labelIndex = 0;
            usedLabelBounds.Clear();
            renderer.BeginLabels();
            if (systemNames && selected != null) Label(WorldPoint(selected), snapshot.DisplayNames[selected.Id], HudWidgets.Amber, 14);
            if (factionNames && zoom < 8)
                foreach (var row in snapshot.RegionalLabels)
                    if (Displayed(row.Value.System))
                        Label(WorldPoint(row.Value.System), OwnerName(row.Key), Color.Lerp(CellColor(row.Value), HudWidgets.Ink, .73f), 14);
            if (systemNames && zoom >= 2.7f)
            {
                var bounds = ChunkBounds(focus, size / (2 * zoom));
                for (var q = bounds.MinQ; q <= bounds.MaxQ && labelIndex < 110; q++)
                for (var r = bounds.MinR; r <= bounds.MaxR && labelIndex < 110; r++)
                    if (geometry.Chunks.TryGetValue((q, r), out var systems))
                        foreach (var system in systems)
                        {
                            if (system.Connector || system == selected || !Displayed(system)) continue;
                            var capital = capitals && snapshot.Capitals.ContainsKey(system.Id);
                            if (capital || zoom >= 5.5f)
                                Label(WorldPoint(system), snapshot.DisplayNames[system.Id], capital ? HudWidgets.Amber : HudWidgets.Ink, 13);
                        }
            }
            renderer.EndLabels();
        }

        private Vector2 Screen(Vector2 point) => (point - focus) * zoom;

        private void Label(Vector2 world, string value, Color tint, int font)
        {
            if (labelIndex >= 110) return;
            var point = Screen(world);
            if (Mathf.Abs(point.x) > size.x * .49f || Mathf.Abs(point.y) > size.y * .48f) return;
            var width = Mathf.Max(25, value.Length * font * .58f + 10);
            var rectangle = new Rect(point.x, point.y - 10, width, 20);
            if (rectangle.xMax > size.x * .5f - 7) return;
            foreach (var other in usedLabelBounds) if (rectangle.Overlaps(other)) return;
            usedLabelBounds.Add(rectangle);
            labelIndex++;
            renderer.Label(world + Vector2.right * (7 / zoom), value, tint, font, zoom);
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
