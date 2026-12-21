using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Threading.Tasks;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace AlphaStrike.Battlefield
{
    internal sealed partial class StrategicMapView
    {
        internal const int DefaultDate = 30611231;
        private readonly RectTransform root, viewport, sidebar, header, loadingNotice;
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
        private readonly HudText heading, headquartersBalance;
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
            viewport = Area(root, "Strategic map viewport", campaign == null ? 0 : .21f, .77f, 4, campaign == null ? 0 : 49, 4);
            HudWidgets.Surface(viewport, new Color32(17, 20, 25, 255));
            viewport.gameObject.AddComponent<RectMask2D>();
            viewport.gameObject.AddComponent<StrategicViewportInput>().View = this;
            renderer = new StrategicMapRenderer(viewport);
            root.gameObject.AddComponent<StrategicAtlasLifetime>().Renderer = renderer;
            parentCanvas = parent.GetComponentInParent<Canvas>();
            loadingNotice = HudWidgets.Rect(viewport, "Atlas loading");
            HudWidgets.Anchor(loadingNotice, .5f, .5f);
            loadingNotice.sizeDelta = new Vector2(212, 38);
            HudWidgets.Surface(loadingNotice, HudWidgets.Graphite).raycastTarget = false;
            var loadingText = HudWidgets.Label(loadingNotice, "Atlas loading text", "Loading strategic atlas…", 15);
            loadingText.alignment = TextAlignmentOptions.Center;
            HudWidgets.Fill(loadingText.rectTransform, 4);
            sidebar = Area(root, "Strategic information", .77f, 1, 4, campaign == null ? 4 : 49, 6);
            HudWidgets.Surface(sidebar, HudWidgets.Graphite);
            header = Area(sidebar, "Strategic panel title", 0, 1, 0, 42, 0, true);
            HudWidgets.Surface(header, HudWidgets.Title);
            heading = RowLabel(header, campaign == null ? "Strategic Map" : campaign.CompanyName,
                17, 2, campaign == null ? 38 : 21);
            heading.richText = false;
            heading.rectTransform.offsetMax = new Vector2(-46, -2);
            heading.textWrappingMode = TextWrappingModes.NoWrap;
            heading.overflowMode = TextOverflowModes.Ellipsis;
            heading.raycastTarget = false;
            if (campaign != null)
            {
                headquartersBalance = RowLabel(header, "", 13, 21, 19);
                headquartersBalance.rectTransform.offsetMax = new Vector2(-46, -21);
                headquartersBalance.textWrappingMode = TextWrappingModes.NoWrap;
                headquartersBalance.overflowMode = TextOverflowModes.Ellipsis;
            }
            var exit = (RectTransform)CreateHeadquartersMenu().transform;
            HudWidgets.Anchor(exit, 1, 1);
            HudWidgets.Place(exit, -5, 5, 34, 32);
            CreateMapControls();
            search = HudWidgets.Input(sidebar, "Find system", "Name or historical name", _ => Search());
            InRow((RectTransform)search.transform, 83, 32);
            for (var index = 0; index < matches.Length; index++)
            {
                int slot = index;
                matches[index] = HudWidgets.Button(sidebar, "Strategic search result " + (index + 1), "", () => PickMatch(slot));
                InRow((RectTransform)matches[index].transform, 116 + 33 * index, 32);
                matches[index].gameObject.SetActive(false);
            }
            date = HudWidgets.Input(sidebar, "Strategic date", "YYYY-MM-DD");
            date.characterLimit = 10;
            date.SetTextWithoutNotify(StrategicDate.Label(currentDate));
            date.readOnly = campaign != null;
            date.onEndEdit.AddListener(SetDate);
            InRow((RectTransform)date.transform, 119, 32, 0, campaign == null ? .47f : .68f);
            Button(sidebar, "Historical presets", "Presets", ShowPresets, 119, .47f, .75f).gameObject.SetActive(campaign == null);
            Button(sidebar, "Frame atlas", "Frame", Fit, 119, campaign == null ? .75f : .68f, 1);
            CreateNavigationControls();
            status = RowLabel(sidebar, "Loading external atlas…", 14, 229, 60);
            status.textWrappingMode = TextWrappingModes.Normal;
            status.alignment = TextAlignmentOptions.TopLeft;
            var scroll = HudWidgets.Scroll(sidebar, "Strategic details scroll", out var content);
            scroll.anchorMin = new Vector2(0, 0);
            scroll.anchorMax = Vector2.one;
            scroll.offsetMin = new Vector2(8, campaign == null ? 9 : 44);
            scroll.offsetMax = new Vector2(-8, -290);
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

        internal static Task<StrategicAtlas> StartAtlasLoad() => StrategicAtlasCache.Load();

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
            LayoutSidebar();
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
                    FrameOverview();
                    (focus, zoom) = (goal, desiredZoom);
                    ApplyDate(currentDate);
                    Search();
                    RefreshHeadquarters();
                }
                else
                {
                    loadingNotice.gameObject.SetActive(false);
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
            status.text = "Loading ownership · " + StrategicDate.Label(value);
            var worlds = militaryWorlds;
            var prior = worlds != null && snapshotMilitaryRevision == military.PoliticalRevision ? snapshot : null;
            pendingMilitaryRevision = military?.PoliticalRevision ?? -1;
            snapshotLoading = campaign == null ? StrategicAtlasCache.For(atlas).Snapshot(value) :
                Task.Run(() => atlas.Snapshot(value, worlds, prior));
        }

        private void TickHistory()
        {
            if (snapshotLoading == null || !snapshotLoading.IsCompleted) return;
            var result = snapshotLoading;
            snapshotLoading = null;
            if (!result.IsCompletedSuccessfully)
            {
                loadingNotice.gameObject.SetActive(false);
                status.text = "Cannot load this date: " + result.Exception?.GetBaseException().Message;
                return;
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
            loadingNotice.gameObject.SetActive(false);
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
            if (mode == StrategicMapMode.Political)
            {
                renderer.Terrain(snapshot, mode, appearance, borders, PoliticalGeometry(atlas, snapshot, appearance));
                return;
            }
            var colors = new Dictionary<(int Q, int R), (Color32 Color, string Group)>();
            foreach (var (cell, system) in geometry.Occupied)
            {
                var claim = snapshot.Ownership[system.Id];
                if (!Displayed(system) ||
                    !showContested && claim.State == StrategicOwnership.Contested ||
                    !showAbandoned && claim.State == StrategicOwnership.Abandoned) continue;
                colors.Add(cell, (ModeColor(claim), null));
            }
            renderer.Terrain(snapshot, mode, appearance, borders, StrategicMapRenderer.PrepareTerrain(colors));
        }
        private Color CellColor(StrategicSnapshot.Claims claims) => CellColor(atlas, claims);

        internal static StrategicMapRenderer.TerrainGeometry PoliticalGeometry(StrategicAtlas atlas, StrategicSnapshot snapshot, int visibility) =>
            StrategicAtlasCache.For(atlas).Political(snapshot.Territory, visibility, () =>
            {
                var colors = new Dictionary<(int Q, int R), (Color32 Color, string Group)>(snapshot.Territory.Count);
                foreach (var (cell, claim) in snapshot.Territory)
                {
                    if ((visibility & 1) == 0 && claim.State == StrategicOwnership.Contested ||
                        (visibility & 2) == 0 && claim.State == StrategicOwnership.Abandoned) continue;
                    colors.Add(cell, (CellColor(atlas, claim), claim.Key));
                }
                return StrategicMapRenderer.PrepareTerrain(colors);
            });

        private static Color CellColor(StrategicAtlas atlas, StrategicSnapshot.Claims claims)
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
            var (min, max) = StrategicAtlasCache.For(atlas).Bounds;
            FrameBounds(min, max, 48);
        }

        private void FrameOverview()
        {
            if (atlas.Named.Count == 0) return;
            var (min, max) = StrategicAtlasCache.For(atlas).Bounds;
            // The opening view emphasizes the Inner Sphere and Periphery. Frame includes distant outliers.
            FrameBounds(Vector2.Max(min, new Vector2(-1040, -920)),
                Vector2.Min(max, new Vector2(1040, 920)), 48);
            // Custom atlases may be entirely outside that reference window.
            if (min.x > 1040 || max.x < -1040 || min.y > 920 || max.y < -920) Fit();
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
            var system = Nearest(position, (StrategicMapRenderer.MarkerRadius(zoom) + 7) / zoom);
            if (system == null && geometry.Occupied.TryGetValue(geometry.Cell(position.x, position.y), out var occupied) &&
                Displayed(occupied)) system = occupied;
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
            float offset = StrategicMapRenderer.MarkerRadius(zoom) + 6;
            var width = renderer.MeasureLabel(value, font);
            var rectangle = new Rect(point.x + offset, point.y - 11, width + 6, 22);
            if (rectangle.xMax > size.x * .5f - 7) rectangle.x = point.x - offset - rectangle.width;
            if (rectangle.xMin < -size.x * .5f + 7) return;
            foreach (var other in usedLabelBounds) if (rectangle.Overlaps(other)) return;
            usedLabelBounds.Add(rectangle);
            labelIndex++;
            renderer.Label(world + Vector2.right * ((rectangle.x - point.x) / zoom), value, tint, font, zoom);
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

        private static RectTransform DialogPanel(RectTransform parent, string name, float idealWidth)
        {
            var panel = HudWidgets.Rect(parent, name);
            panel.anchorMin = new Vector2(.5f, .09f);
            panel.anchorMax = new Vector2(.5f, .91f);
            float half = Mathf.Min(idealWidth, parent.rect.width - 28) * .5f;
            panel.offsetMin = new Vector2(-half, 0);
            panel.offsetMax = new Vector2(half, 0);
            return panel;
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
            InRow((RectTransform)button.transform, top, 32, left, right);
            var text = button.GetComponentInChildren<HudText>();
            text.fontSize = 14;
            text.textWrappingMode = TextWrappingModes.NoWrap;
            text.overflowMode = TextOverflowModes.Ellipsis;
            return button;
        }

        private static HudText RowLabel(Transform parent, string caption, int font, float top, float height)
        {
            var text = HudWidgets.Label(parent, caption, caption, font);
            InRow(text.rectTransform, top, height);
            return text;
        }

        private void Toggle(RectTransform parent, string caption, Func<bool> value, Action action, float y, float left, float right)
        {
            HudText text = null;
            var button = Button(parent, caption, "", () =>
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

        private float layoutWidth;
        private void LayoutSidebar()
        {
            float width = root.rect.width;
            if (width <= 0 || Mathf.Approximately(width, layoutWidth)) return;
            layoutWidth = width;
            float panel = Mathf.Min(Mathf.Clamp(width * .24f, 316, 420), width * .46f);
            sidebar.anchorMin = new Vector2(1, 0);
            sidebar.offsetMin = new Vector2(-panel - 4, sidebar.offsetMin.y);
            sidebar.offsetMax = new Vector2(-4, sidebar.offsetMax.y);
            viewport.anchorMax = Vector2.one;
            viewport.offsetMax = new Vector2(-panel - 8, -4);
        }
    }

    internal sealed class StrategicAtlasCache
    {
        private static readonly object SourceLock = new();
        private static readonly ConditionalWeakTable<StrategicAtlas, StrategicAtlasCache> Entries = new();
        private static (string Path, long Modified, long Bytes) baselineStamp, overridesStamp;
        private static Task<StrategicAtlas> source;
        private static Task preload;
        private readonly StrategicAtlas atlas;
        private readonly Dictionary<int, Task<StrategicSnapshot>> snapshots = new();
        private readonly LinkedList<int> recent = new();
        private readonly ConditionalWeakTable<Dictionary<(int Q, int R), StrategicSnapshot.Claims>,
            StrategicMapRenderer.TerrainGeometry> political = new();
        internal readonly Task<StrategicJumpGraph> Graph;
        internal readonly (Vector2 Min, Vector2 Max) Bounds;
        internal double CatalogLoadMilliseconds { get; private set; }

        private StrategicAtlasCache(StrategicAtlas atlas)
        {
            this.atlas = atlas;
            var min = new Vector2(float.PositiveInfinity, float.PositiveInfinity);
            var max = new Vector2(float.NegativeInfinity, float.NegativeInfinity);
            foreach (var system in atlas.Named.Values)
            {
                var (x, y) = atlas.Geometry.Point(system);
                var point = new Vector2((float)x, (float)y);
                min = Vector2.Min(min, point);
                max = Vector2.Max(max, point);
            }
            Bounds = (min, max);
            Graph = Task.Run(() => new StrategicJumpGraph(atlas.Catalog.Systems));
        }

        internal static StrategicAtlasCache For(StrategicAtlas atlas) =>
            Entries.GetValue(atlas, value => new StrategicAtlasCache(value));

        internal static Task<StrategicAtlas> Load()
        {
            lock (SourceLock)
            {
                var baseline = Stamp(Path.Combine(StrategicCatalogFile.Folder, StrategicCatalog.FileName));
                var overrides = Stamp(StrategicOverrides.PathName);
                if (source != null && baseline == baselineStamp && overrides == overridesStamp) return source;
                (baselineStamp, overridesStamp) = (baseline, overrides);
                preload = null;
                return source = Task.Run(() =>
                {
                    var time = System.Diagnostics.Stopwatch.StartNew();
                    if (baseline.Bytes < 0 && overrides.Bytes < 0)
                        throw new FileNotFoundException("Local strategic catalog is missing.", baseline.Path);
                    var input = baseline.Bytes < 0 ? new StrategicCatalog() : StrategicCatalogFile.Read(baseline.Path);
                    var changes = overrides.Bytes < 0 ? new StrategicOverrides.Document() : StrategicOverrides.Read(overrides.Path);
                    var atlas = new StrategicAtlas(StrategicOverrides.Apply(input, changes));
                    For(atlas).CatalogLoadMilliseconds = time.Elapsed.TotalMilliseconds;
                    return atlas;
                });
            }
        }

        internal static void Preload()
        {
            lock (SourceLock)
            {
                var task = Load();
                preload ??= Warm(task);
            }
        }

        private static async Task Warm(Task<StrategicAtlas> loading)
        {
            try
            {
                var entry = For(await loading.ConfigureAwait(false));
                await Task.WhenAll(entry.Graph, entry.Snapshot(StrategicMapView.DefaultDate)).ConfigureAwait(false);
            }
            catch (Exception error) when (ArmyLibrary.FileError(error))
            {
                // Opening the atlas reports missing or invalid local data.
            }
        }

        private static (string Path, long Modified, long Bytes) Stamp(string path)
        {
            var info = new FileInfo(path);
            return info.Exists ? (path, info.LastWriteTimeUtc.Ticks, info.Length) : (path, 0, -1);
        }

        internal Task<StrategicSnapshot> Snapshot(int date)
        {
            lock (snapshots)
            {
                recent.Remove(date);
                recent.AddLast(date);
                if (snapshots.TryGetValue(date, out var task)) return task;
                if (snapshots.Count == 4)
                {
                    snapshots.Remove(recent.First.Value);
                    recent.RemoveFirst();
                }
                return snapshots[date] = Task.Run(() =>
                {
                    var snapshot = atlas.Snapshot(date);
                    StrategicMapView.PoliticalGeometry(atlas, snapshot, 3);
                    return snapshot;
                });
            }
        }

        internal StrategicMapRenderer.TerrainGeometry Political(Dictionary<(int Q, int R), StrategicSnapshot.Claims> territory,
            int visibility, Func<StrategicMapRenderer.TerrainGeometry> prepare) =>
            visibility == 3 ? political.GetValue(territory, _ => prepare()) : prepare();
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
