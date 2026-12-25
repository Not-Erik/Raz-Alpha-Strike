using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using UnityEngine;

namespace AlphaStrike.Battlefield
{
    internal sealed partial class StrategicMapView
    {
        private StrategicMapMode mode;
        private RectTransform filterPanel, picker;
        private HudText modeCaption, filterCaption;
        private readonly Dictionary<string, string> constraints = new(StringComparer.Ordinal);
        private bool showContested = true, showAbandoned = true, showProduction = true, showPlayer = true, showHubs = true, connections, procedural;
        private string playerSystemId;
        internal string PlayerSystemId { get => playerSystemId; set { playerSystemId = value; RefreshMarkers(); } }
        private int filterRevision;

        private void CreateMapControls()
        {
            float top = campaign == null ? 46 : 5;
            if (campaign != null)
                Button(sidebar, "Frame atlas", "Frame", Fit, top, .74f, 1);
            modeCaption = Button(sidebar, "Strategic map mode", "Political", ChooseMode, top, 0, campaign == null ? .57f : .4f).GetComponentInChildren<HudText>();
            filterCaption = Button(sidebar, "Strategic filters", "Filters", ShowFilters, top, campaign == null ? .57f : .4f, campaign == null ? 1 : .74f).GetComponentInChildren<HudText>();
        }

        private void ChooseMode()
        {
            if (snapshot == null || picker != null) return;
            Pick("Map mode", Enum.GetValues(typeof(StrategicMapMode)).Cast<StrategicMapMode>()
                .Where(m => campaign != null || m <= StrategicMapMode.Environment || m == StrategicMapMode.HistoricalClaims)
                .Select(m => (m.ToString(), m == StrategicMapMode.HistoricalClaims ? "Historical claims" : m.ToString())),
                key =>
                {
                    mode = Enum.Parse<StrategicMapMode>(key);
                    modeCaption.text = mode == StrategicMapMode.HistoricalClaims ? "Historical claims" : key;
                    RefreshTerritory();
                    RefreshWarOverlay();
                    ShowSystem();
                });
        }

        private void ShowFilters()
        {
            if (snapshot == null || filterPanel != null) return;
            filterPanel = HudWidgets.Rect(root, "Strategic filter dialog");
            HudWidgets.Fill(filterPanel);
            HudWidgets.Surface(filterPanel, new Color(0, 0, 0, .73f));
            var panel = DialogPanel(filterPanel, "Filters", 596);
            HudWidgets.Surface(panel, HudWidgets.Graphite);
            RowLabel(panel, "Map filters", 22, 1, 38);
            Button(panel, "Close filters", "Close", CloseFilter, 6, .75f, 1);
            var scroll = HudWidgets.Scroll(panel, "Filter controls", out var content);
            scroll.anchorMin = Vector2.zero;
            scroll.anchorMax = Vector2.one;
            scroll.offsetMin = new Vector2(5, 6);
            scroll.offsetMax = new Vector2(-5, -43);
            content.sizeDelta = new Vector2(0, 620);
            Toggle(content, "Borders", () => borders, () => { borders = !borders; renderer.Borders(borders); }, 5, 0, .5f);
            Toggle(content, "Faction names", () => factionNames, () => factionNames = !factionNames, 5, .5f, 1);
            Toggle(content, "Systems", () => systemNames, () => systemNames = !systemNames, 41, 0, .5f);
            Toggle(content, "Capitals", () => capitals, () => { capitals = !capitals; RefreshMarkers(); }, 41, .5f, 1);
            Toggle(content, "Hex grid", () => grid, () => grid = !grid, 77, 0, .5f);
            Toggle(content, "Connectors", () => connectors, () => { connectors = !connectors; RefreshMarkers(); RefreshConnections(); }, 77, .5f, 1);
            FilterSwitch(content, "Contested systems", () => showContested, () => showContested = !showContested, 113, 0, .5f);
            FilterSwitch(content, "Abandoned systems", () => showAbandoned, () => showAbandoned = !showAbandoned, 113, .5f, 1);
            Toggle(content, "Production markers", () => showProduction, () => { showProduction = !showProduction; RefreshMarkers(); }, 149, 0, .5f);
            Toggle(content, "Player location", () => showPlayer, () => { showPlayer = !showPlayer; RefreshMarkers(); }, 149, .5f, 1);
            Toggle(content, "Jump connections", () => connections, () => { connections = !connections; RefreshConnections(); }, 185, 0, campaign == null ? .5f : 1);
            if (campaign == null) FilterSwitch(content, "Rating hints", () => procedural, () => procedural = !procedural, 185, .5f, 1);
            Toggle(content, "Logistics Hubs", () => showHubs, () => { showHubs = !showHubs; RefreshMarkers(); }, 221, 0, .5f);
            Toggle(content, "Hiring halls", () => showHalls, () => { showHalls = !showHalls; RefreshMarkers(); }, 221, .5f, 1);
            Toggle(content, "Military facilities", () => showFacilities, () => { showFacilities = !showFacilities; RefreshMarkers(); }, 257, 0, 1);
            FilterPick(content, "Faction", "faction",
                atlas.Factions.Values.OrderBy(f => OwnerName(f.Id), StringComparer.OrdinalIgnoreCase).Select(f => (f.Id, OwnerName(f.Id))), 297);
            FilterPick(content, "Biome", "biome", ValuesFor("biomes").Concat(ValuesFor("biome")).Distinct().Select(s => (s, s)), 337);
            FilterPick(content, "Atmosphere", "atmosphere", ValuesFor("atmosphere").Select(s => (s, Readable(s))), 377);
            FilterPick(content, "Condition", "condition", new[] { ("cold", "Cold · below −15 °C"), ("hot", "Hot · above 35 °C"),
                ("lowg", "Low gravity · below 0.8 g"), ("highg", "High gravity · above 1.2 g"),
                ("wet", "Water · at least 50%"), ("dry", "Dry · below 12% water") }, 417);
            foreach (var (key, y) in new[] { ("wealth", 457), ("technology", 497), ("industry", 537) })
                FilterPick(content, char.ToUpperInvariant(key[0]) + key[1..], key, Enumerable.Range(1, 5).Select(n => (n.ToString(), n.ToString())), y);
            var goods = HudWidgets.Input(content, "Manufactured product", "Search product or unit designation", value =>
            {
                Constraint("production", value.Trim());
            });
            goods.SetTextWithoutNotify(constraints.GetValueOrDefault("production", ""));
            InRow((RectTransform)goods.transform, 577, 32);
        }

        private IEnumerable<string> ValuesFor(string field) => atlas.Named.Values
            .SelectMany(s => new StrategicPlanetaryProfile(s, currentDate).Primary(field)?.Values ?? Array.Empty<string>())
            .Distinct(StringComparer.OrdinalIgnoreCase).OrderBy(s => s, StringComparer.OrdinalIgnoreCase);

        private void FilterSwitch(RectTransform parent, string label, Func<bool> selected, Action change, int y, float left, float right)
        {
            HudText value = null;
            var button = Button(parent, label, "", () =>
            {
                change();
                value.text = label + (selected() ? " · On" : " · Off");
                value.color = selected() ? HudWidgets.Amber : HudWidgets.Ink;
                UpdateFilters();
            }, y, left, right);
            value = button.GetComponentInChildren<HudText>();
            value.text = label + (selected() ? " · On" : " · Off");
            value.color = selected() ? HudWidgets.Amber : HudWidgets.Ink;
        }

        private void FilterPick(RectTransform parent, string title, string key, IEnumerable<(string Key, string Label)> options, int y)
        {
            string current = constraints.GetValueOrDefault(key, "");
            string Caption(string value) => title + " · " + (value.Length == 0 ? "Any" : key == "faction" ? OwnerName(value) : Readable(value));
            HudText caption = null;
            var button = Button(parent, title + " filter", Caption(current), () =>
            {
                var values = options.Prepend((Key: "", Label: "Any")).ToArray();
                Pick(title, values, value =>
                {
                    Constraint(key, value);
                    caption.text = title + " · " + values.First(pair => pair.Key == value).Label;
                });
            }, y, 0, 1);
            caption = button.GetComponentInChildren<HudText>();
        }

        private void Pick(string title, IEnumerable<(string Key, string Label)> values, Action<string> select)
        {
            CloseMapPicker();
            picker = HudChoicePopup.Open(root, root.rect.width, root.rect.height, 34, title, values, null, (key, _) =>
            {
                CloseMapPicker();
                select(key);
            }, CloseMapPicker);
        }

        private void CloseMapPicker()
        {
            if (picker == null) return;
            picker.gameObject.SetActive(false);
            UnityEngine.Object.Destroy(picker.gameObject);
            picker = null;
        }

        private void CloseFilter()
        {
            CloseMapPicker();
            if (filterPanel == null) return;
            filterPanel.gameObject.SetActive(false);
            UnityEngine.Object.Destroy(filterPanel.gameObject);
            filterPanel = null;
        }

        private void Constraint(string key, string value)
        {
            if (string.IsNullOrEmpty(value)) constraints.Remove(key);
            else constraints[key] = value;
            UpdateFilters();
        }

        private void UpdateFilters()
        {
            filterCaption.text = constraints.Count == 0 ? "Filters" : $"Filters ({constraints.Count})";
            filterRevision++;
            RefreshDisplayedSystems();
            RefreshMarkers();
            RefreshConnections();
            markersDirty = true;
            if (selected != null && !Displayed(selected)) Select(null);
            else ShowSystem();
            Search();
            RefreshTerritory();
            RefreshWarOverlay();
        }

        private readonly HashSet<string> shown = new(StringComparer.Ordinal);
        private bool showHalls = true, showFacilities = true;
        private CampaignCreation campaignLocations;
        private IReadOnlyCollection<string> adaptedHalls = Array.Empty<string>();
        private ServiceMarkers services;

        internal sealed class ServiceMarkers
        {
            internal readonly HashSet<string> Halls = new(StringComparer.Ordinal);
            internal readonly HashSet<string> Facilities = new(StringComparer.Ordinal);
            internal readonly HashSet<string> Production = new(StringComparer.Ordinal);

            internal ServiceMarkers(StrategicAtlas atlas, int date)
            {
                foreach (var world in atlas.Named.Values)
                {
                    var profile = new StrategicPlanetaryProfile(world, date);
                    if (Service(profile, "hiringHall") != null) Halls.Add(world.Id);
                    if (Service(profile, "militaryFacility") != null) Facilities.Add(world.Id);
                    foreach (var key in StrategicOverrides.ProductionKeys)
                    {
                        if (profile.Primary(key)?.Values.Length is not > 0) continue;
                        Production.Add(world.Id);
                        break;
                    }
                }
            }
        }

        private void RefreshDisplayedSystems()
        {
            shown.Clear();
            if (snapshot == null) return;
            foreach (var world in atlas.Named.Values)
                if (Matches(world)) shown.Add(world.Id);
        }

        private void RefreshServices()
        {
            services = StrategicAtlasCache.For(atlas).Services(snapshot);
            if (campaignLocations != null) adaptedHalls = campaignLocations.AdaptedHalls(campaign.Month);
        }

        private bool Displayed(StrategicSystem world) => world.Connector || shown.Contains(world.Id);

        private bool Matches(StrategicSystem world)
        {
            var claim = snapshot.Ownership[world.Id];
            if (!showContested && claim.State == StrategicOwnership.Contested ||
                !showAbandoned && claim.State == StrategicOwnership.Abandoned) return false;
            if (constraints.Count == 0) return true;
            var profile = new StrategicPlanetaryProfile(world, currentDate);
            foreach (var (key, value) in constraints)
            {
                bool match = key switch
                {
                    "faction" => claim.Owners.Contains(value),
                    "biome" => profile.Biomes.Contains(value, StringComparer.OrdinalIgnoreCase),
                    "atmosphere" => profile.Atmosphere == value,
                    "condition" => Condition(profile, value),
                    "production" => Products(profile).Any(p => p.Contains(value, StringComparison.OrdinalIgnoreCase)),
                    _ => world.Rating(key, currentDate, procedural)?.Value == value
                };
                if (!match) return false;
            }
            return true;
        }

        private static bool Condition(StrategicPlanetaryProfile profile, string condition) => condition switch
        {
            "cold" => profile.Temperature < -15, "hot" => profile.Temperature > 35,
            "lowg" => profile.Gravity < .8, "highg" => profile.Gravity > 1.2,
            "wet" => profile.Water >= 50, "dry" => profile.Water < 12, _ => false
        };

        private static IEnumerable<string> Products(StrategicPlanetaryProfile profile) =>
            StrategicOverrides.ProductionKeys.SelectMany(key => profile.Primary(key)?.Values ?? Array.Empty<string>());

        private Color ModeColor(StrategicSnapshot.Claims claims)
        {
            if (mode == StrategicMapMode.Political) return CellColor(claims);
            if (mode >= StrategicMapMode.Military) return MilitaryTint(claims);
            var world = claims.System;
            var profile = new StrategicPlanetaryProfile(world, currentDate);
            if (mode == StrategicMapMode.Environment)
            {
                if (profile.Atmosphere == null) return new Color32(47, 49, 55, 255);
                if (profile.Atmosphere != "BREATHABLE") return new Color32(132, 82, 94, 255);
                if (profile.Temperature is < -15) return new Color32(108, 163, 184, 255);
                if (profile.Temperature is > 35) return new Color32(174, 125, 78, 255);
                return new Color32(79, 129, 105, 255);
            }
            float? amount;
            if (mode == StrategicMapMode.Population)
                amount = profile.Population is decimal population ? Mathf.Clamp01((float)Math.Log10(1 + (double)population) / 10) : null;
            else
            {
                var grade = world.Rating(mode.ToString().ToLowerInvariant(), currentDate, procedural);
                amount = float.TryParse(grade?.Value, NumberStyles.None, CultureInfo.InvariantCulture, out var number) ? (number - 1) / 4 : null;
            }
            return amount.HasValue ? Color.Lerp(new Color32(90, 72, 64, 255), new Color32(109, 185, 174, 255), amount.Value)
                : new Color32(47, 49, 55, 255);
        }

        private void RefreshMarkers()
        {
            if (snapshot == null) return;
            HideSystemTooltip();
            renderer.Systems(MarkerPoints());
            markersDirty = true;
        }

        internal IEnumerable<(Vector2 Point, Color Tint, StrategicMarker Type)> MarkerPoints()
        {
            foreach (var world in atlas.Catalog.Systems)
            {
                if (world.Connector)
                {
                    if (connectors) yield return (WorldPoint(world), new Color32(94, 136, 161, 190), StrategicMarker.Connector);
                    continue;
                }
                if (!Displayed(world)) continue;
                var point = WorldPoint(world);
                var claim = snapshot.Ownership[world.Id];
                bool capital = snapshot.Capitals.ContainsKey(world.Id);
                var (inhabited, empty, hub, _) = Site(world.Id);
                var marker = empty ? StrategicMarker.Empty : hub != StrategicHub.None ? StrategicMarker.Hub : StrategicMarker.Inhabited;
                Color32 tint = inhabited ? (Color32)HudWidgets.Ink : new Color32(141, 148, 158, 215);
                if (capitals && capital) tint = HudWidgets.Amber;
                else if (showProduction && services.Production.Contains(world.Id)) tint = new Color32(239, 168, 103, 255);
                if (marker != StrategicMarker.Hub || showHubs)
                    yield return (point, marker == StrategicMarker.Empty ? new Color32(8, 9, 12, 255) : tint, marker);
                if (!empty && showHalls && (services.Halls.Contains(world.Id) || adaptedHalls.Contains(world.Id)))
                    yield return (point, new Color32(103, 234, 255, 255), StrategicMarker.HiringHall);
                if (!empty && showFacilities && services.Facilities.Contains(world.Id))
                    yield return (point, new Color32(239, 172, 117, 255), StrategicMarker.MilitaryFacility);
                if (showContested && claim.State == StrategicOwnership.Contested)
                    yield return (point, new Color32(243, 185, 233, 255), StrategicMarker.Contested);
                if (showPlayer && world.Id == PlayerSystemId)
                    yield return (point, new Color32(100, 220, 244, 255), StrategicMarker.Player);
            }
        }

        private bool connectionsDrawn;
        private void RefreshConnections()
        {
            if (snapshot == null || !connections && !connectionsDrawn) return;
            connectionsDrawn = connections && graph != null;
            var mesh = new StrategicMapRenderer.Geometry();
            if (connections && graph != null)
            {
                var tint = new Color32(125, 165, 182, 85);
                foreach (var system in atlas.Catalog.Systems)
                {
                    if (!Displayed(system) || system.Connector && !connectors || !Navigable(system)) continue;
                    var from = WorldPoint(system);
                    foreach (var (other, _) in graph.Connections(system.Id))
                    {
                        if (string.CompareOrdinal(system.Id, other.Id) >= 0 || !Displayed(other) ||
                            other.Connector && !connectors || !Navigable(other)) continue;
                        mesh.Line(from, WorldPoint(other), tint, .75f);
                    }
                }
            }
            renderer.Connections(mesh);
        }
        partial void AppendStrategicDetails(List<string> rows)
        {
            var profile = new StrategicPlanetaryProfile(selected, currentDate);
            rows.Add("\nPlanetary conditions");
            AddFact(rows, "Gravity (g)", profile.Primary("gravity"));
            AddFact(rows, "Atmosphere", profile.Primary("atmosphere"));
            AddFact(rows, "Pressure", profile.Primary("pressure"));
            AddFact(rows, "Composition", profile.Primary("composition"));
            AddFact(rows, "Temperature (°C)", profile.Primary("temperature"));
            AddFact(rows, "Water (%)", profile.Primary("water"));
            AddFact(rows, "Biomes", profile.Primary("biomes") ?? profile.Primary("biome"));
            if (campaign == null && profile.Biomes.Length == 0 && profile.RecommendedBiomes() is { Length: > 0 } hints)
                rows.Add("Biome generation hint: " + string.Join(", ", hints) + " [inferred]");
            AddFact(rows, "Colonized", profile.Primary("colonizationDate"));
            AddFact(rows, "Abandoned", profile.Primary("abandonmentDate"));
            rows.Add("\nEconomy");
            rows.Add("Population: " + (profile.Population?.ToString("N0", CultureInfo.InvariantCulture) ?? "Unknown") + (campaign == null ? Evidence(profile.Primary("population")) : ""));
            foreach (var rating in new[] { "wealth", "technology", "industry" })
                AddFact(rows, char.ToUpperInvariant(rating[0]) + rating[1..], selected.Rating(rating, currentDate, procedural));
            foreach (var key in StrategicOverrides.ProductionKeys)
            {
                var fact = profile.Primary(key);
                if (fact != null || key == "production" && !Products(profile).Any()) AddFact(rows, Readable(key), fact);
            }
            if (campaign != null) return;
            rows.Add("\nInfrastructure and travel");
            foreach (var (key, label) in new[] { ("spaceport", "Spaceports"), ("repairFacility", "Repair facilities"), ("hpg", "HPG"),
                ("hiringHall", "Hiring hall"), ("zenithCharge", "Zenith station"), ("nadirCharge", "Nadir station"),
                ("spectralType", "Stellar type"), ("orbitalDist", "Orbit (AU)"), ("rechargeHours", "Recharge (hours)"), ("transitDays", "Transit (days)") })
                AddFact(rows, label, profile.Primary(key));
        }

        private static string Service(StrategicPlanetaryProfile profile, string key)
        {
            var fact = profile.Primary(key);
            if (fact == null || fact.Evidence is not (StrategicEvidence.Source or StrategicEvidence.Override)) return null;
            var value = fact.Value?.Trim();
            return string.IsNullOrEmpty(value) || value.ToUpperInvariant() is "NONE" or "FALSE" or "NO" or "0" or "UNKNOWN" or "QUESTIONABLE"
                ? null : Readable(value);
        }

        private void AppendServices(List<string> rows, StrategicSystem system)
        {
            var profile = new StrategicPlanetaryProfile(system, currentDate);
            if (adaptedHalls.Contains(system.Id)) rows.Add("Hiring hall · C (gameplay adaptation)");
            if (Service(profile, "hiringHall") is string hall) rows.Add("Hiring hall · " + hall);
            if (services.Facilities.Contains(system.Id)) rows.Add("Military facility · " + Service(profile, "militaryFacility"));
            if (campaign == null) return;
            foreach (var (key, label) in new[] { ("spaceport", "Spaceport"), ("repairFacility", "Repair facility"),
                ("hpg", "HPG"), ("zenithCharge", "Zenith station"), ("nadirCharge", "Nadir station") })
                if (Service(profile, key) is string value) rows.Add(label + (value.Equals("true", StringComparison.OrdinalIgnoreCase) ? "" : " · " + value));
        }

        private void AddFact(List<string> rows, string label, StrategicFact fact) =>
            rows.Add(label + ": " + (fact?.Values.Length > 0 ? string.Join(", ", fact.Values.Select(Readable)) : "Unknown") + (campaign == null ? Evidence(fact) : ""));

        private static string Evidence(StrategicFact fact) => fact == null ? "" : fact.Evidence switch
        {
            StrategicEvidence.Source when string.IsNullOrWhiteSpace(fact.Citation) => " [source, uncited]",
            StrategicEvidence.Source => " [source: " + fact.Citation + "]",
            _ => " [" + fact.Evidence.ToString().ToLowerInvariant() + "]"
        };

        private static string Readable(string value) => value.Replace('_', ' ');
    }
}
