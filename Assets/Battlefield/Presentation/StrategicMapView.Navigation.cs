using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Threading.Tasks;
using Newtonsoft.Json;
using UnityEngine;
using UnityEngine.UI;

namespace AlphaStrike.Battlefield
{
    internal sealed partial class StrategicMapView
    {
        internal sealed class Preset
        {
            public int Date = 0;
            public string Label = "", Note = "";
            public bool Corrected = false;
        }

        private readonly StrategicHistoryPolicy historyPolicy;
        private readonly int daysPerJump;
        private RectTransform presetPanel;
        private Task<StrategicJumpGraph> graphLoading;
        private StrategicJumpGraph graph;
        private StrategicSystem routeOrigin;
        private StrategicRoute route;
        private Button routeFrom, clearRoute, frameRoute;
        private string presetNote;
        private bool routeGraphFailed;
        private int contractScale = 1;
        private decimal coverage;

        private void CreateNavigationControls()
        {
            routeFrom = Button(sidebar, "Set route origin", "Route from selected", () =>
            {
                routeOrigin = selected;
                RefreshRoute();
                ShowSystem();
            }, 174, 0, .47f);
            routeFrom.interactable = false;
            frameRoute = Button(sidebar, "Frame route", "Frame route", FrameRoute, 174, .47f, .75f);
            frameRoute.interactable = false;
            clearRoute = Button(sidebar, "Clear route", "Clear route", () =>
            {
                routeOrigin = null;
                RefreshRoute();
                ShowSystem();
            }, 174, .75f, 1);
            clearRoute.interactable = false;
            var scale = Button(sidebar, "Contract scale", "Scale 1", () => { }, 205, 0, .35f);
            scale.onClick.AddListener(() =>
            {
                contractScale = contractScale % 3 + 1;
                scale.GetComponentInChildren<HudText>().text = $"Scale {contractScale}";
                ShowSystem();
            });
            var field = HudWidgets.Input(sidebar, "Employer transportation coverage", "Employer % (0–100)");
            field.characterLimit = 8;
            field.onEndEdit.AddListener(text =>
            {
                if (decimal.TryParse(text, NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out var value))
                    coverage = Math.Max(0, Math.Min(100, value));
                field.SetTextWithoutNotify(coverage == 0 ? "" : coverage.ToString(CultureInfo.InvariantCulture));
                ShowSystem();
            });
            InRow((RectTransform)field.transform, 205, 26, .35f, 1);
        }

        private void BeginNavigation()
        {
            var nodes = atlas.Catalog.Systems;
            graphLoading = Task.Run(() => new StrategicJumpGraph(nodes));
        }

        private void TickNavigation()
        {
            if (graphLoading == null || !graphLoading.IsCompleted) return;
            if (graphLoading.IsCompletedSuccessfully) graph = graphLoading.Result;
            else
            {
                routeGraphFailed = true;
                Debug.LogWarning("Strategic routing unavailable: " + graphLoading.Exception?.GetBaseException().Message);
            }
            graphLoading = null;
            if (graph != null && campaign != null && RefreshMilitary())
            {
                snapshotMilitaryRevision = -1;
                ApplyDate(CampaignCalendar.FirstDay(campaign.Month));
            }
            RefreshConnections();
            RefreshRoute();
            ShowSystem();
        }

        private bool Navigable(StrategicSystem system) => system.Connector ||
            snapshot.Ownership[system.Id].State != StrategicOwnership.Undiscovered;

        private void RefreshRoute()
        {
            route = atlas != null && graph != null && routeOrigin != null && selected != null
                ? graph.Find(routeOrigin.Id, selected.Id, Navigable) : null;
            routeFrom.interactable = graph != null && selected != null && Navigable(selected);
            clearRoute.interactable = routeOrigin != null;
            frameRoute.interactable = route?.Jumps > 0;
            RefreshRouteMesh();
            markersDirty = true;
        }

        private void FrameRoute()
        {
            if (route == null) return;
            var min = new Vector2(float.PositiveInfinity, float.PositiveInfinity);
            var max = new Vector2(float.NegativeInfinity, float.NegativeInfinity);
            foreach (var node in route.Nodes)
            {
                var point = WorldPoint(node);
                min = Vector2.Min(min, point);
                max = Vector2.Max(max, point);
            }
            FrameBounds(min, max, 150);
        }

        private void AppendRoute(List<string> lines)
        {
            if (routeGraphFailed) lines.Add("\nRouting unavailable for this catalog.");
            if (routeOrigin == null) return;
            lines.Add("\nRoute from " + routeOrigin.NameAt(currentDate));
            if (route == null)
            {
                lines.Add(selected != null && (!Navigable(selected) || !Navigable(routeOrigin))
                    ? "A route endpoint is marked undiscovered at this date." : "No route at this date.");
                return;
            }
            lines.Add(FormattableString.Invariant($"{route.Jumps} jumps · {route.Distance:0.00} LY"));
            var quote = StrategicTransportation.Quote(route.Jumps, contractScale, coverage, daysPerJump);
            var simple = StrategicTransportation.Quote(route.Jumps, contractScale, coverage, simplified: true);
            lines.Add($"Scale {contractScale} · {quote.Gross} SP gross · {quote.Net:0.##} SP net");
            lines.Add($"Employer {quote.Employer:0.##} SP · Simplified reference {simple.Gross} SP");
            lines.Add($"Draconis Reach {quote.DraconisMonths} mo · Hinterlands {quote.HinterlandsMonths} mo");
            lines.Add($"Provisional estimate {quote.Days} days");
            for (var i = 1; i < route.Nodes.Count; i++)
            {
                var node = route.Nodes[i];
                lines.Add(FormattableString.Invariant($"{i}. {node.NameAt(currentDate)}{(node.Connector ? " [connector]" : "")} · {route.Legs[i - 1]:0.00} LY"));
            }
        }

        private void RefreshRouteMesh()
        {
            var mesh = new StrategicMapRenderer.Geometry();
            if (route != null)
            {
                var color = new Color32(111, 218, 219, 255);
                for (var i = 0; i < route.Nodes.Count; i++)
                {
                    var position = WorldPoint(route.Nodes[i]);
                    if (i > 0) mesh.Line(WorldPoint(route.Nodes[i - 1]), position, color, 1.8f);
                    mesh.Diamond(position, color, i == 0 ? 5 : 3);
                }
            }
            renderer.Route(mesh);
            renderer.Select(selected == null ? null : WorldPoint(selected));
        }
        private Vector2 WorldPoint(StrategicSystem node)
        {
            var point = geometry.Point(node);
            return new Vector2((float)point.X, (float)point.Y);
        }

        internal static Preset[] LoadHistoricalPresets()
        {
            var resource = Resources.Load<TextAsset>("StrategicHistoricalPresets");
            return resource == null ? Array.Empty<Preset>() : JsonConvert.DeserializeObject<Preset[]>(resource.text);
        }

        private void ShowPresets()
        {
            if (atlas == null || presetPanel != null) return;
            var choices = LoadHistoricalPresets();
            presetPanel = HudWidgets.Rect(root, "Historical preset dialog");
            HudWidgets.Fill(presetPanel);
            HudWidgets.Surface(presetPanel, new Color(0, 0, 0, .74f));
            var panel = Area(presetPanel, "Historical presets", .26f, .74f, 90, 90, 0);
            HudWidgets.Surface(panel, HudWidgets.Graphite);
            RowLabel(panel, "Historical presets", 22, 2, 42);
            Button(panel, "Close historical presets", "Close", ClosePresets, 10, .8f, 1);
            var list = HudWidgets.Scroll(panel, "Preset list", out var content);
            list.anchorMin = Vector2.zero;
            list.anchorMax = Vector2.one;
            list.offsetMin = new Vector2(4, 6);
            list.offsetMax = new Vector2(-4, -48);
            content.sizeDelta = new Vector2(0, choices.Length * 45f + 4);
            for (var i = 0; i < choices.Length; i++)
            {
                var choice = choices[i];
                var locked = historyPolicy.CanStart(choice.Date) ? "" : " · Start locked";
                var top = i * 45f;
                Button(content, choice.Label, $"{choice.Date / 10000} · {choice.Label}{locked}", () =>
                {
                    ClosePresets();
                    presetNote = choice.Corrected ? choice.Note : null;
                    ApplyDate(choice.Date);
                }, top, 0, 1);
                var note = RowLabel(content, choice.Note, 13, top + 25, 19);
                note.color = HudWidgets.Secondary;
                note.textWrappingMode = TMPro.TextWrappingModes.NoWrap;
                note.overflowMode = TMPro.TextOverflowModes.Ellipsis;
            }
        }

        private void ClosePresets()
        {
            if (presetPanel == null) return;
            presetPanel.gameObject.SetActive(false);
            UnityEngine.Object.Destroy(presetPanel.gameObject);
            presetPanel = null;
        }
    }
}
