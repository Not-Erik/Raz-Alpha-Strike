using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace AlphaStrike.Battlefield
{
    internal sealed partial class StrategicMapView
    {
        private StrategicSimulationState military;
        private Dictionary<string, StrategicWorldState> militaryWorlds;
        private Dictionary<string, StrategicInvasion> activeFronts;
        private int snapshotMilitaryRevision = -1, pendingMilitaryRevision = -1;
        private string militaryFocusFaction;
        private bool detailedNews;
        private string militaryPayload;

        private static StrategicSimulationState ReadMilitary(CampaignState state, CampaignStrategic rules)
        {
            var saved = CampaignStrategic.Read(state);
            return saved == null || saved.HubRevision < StrategicSimulationState.CurrentHubRevision ? rules.Opening(state) : saved;
        }

        private void InstallMilitary(StrategicSimulationState state, string payload)
        {
            military = state;
            militaryWorlds = military.Worlds.ToDictionary(world => world.Id, StringComparer.Ordinal);
            activeFronts = military.Invasions.ToDictionary(front => front.Target, StringComparer.Ordinal);
            militaryPayload = payload;
            diplomacyColors.Clear();
        }

        private bool RefreshMilitary()
        {
            if (campaign == null || graph == null || atlas == null) return false;
            try
            {
                var payload = campaign.Extensions.FirstOrDefault(row => row.Id == CampaignStrategic.Extension).Payload;
                if (military != null && ReferenceEquals(militaryPayload, payload)) return false;
                InstallMilitary(ReadMilitary(campaign, strategicRules), payload);
                return true;
            }
            catch (Exception error) when (ArmyLibrary.FileError(error))
            {
                status.text = "Strategic campaign data: " + error.Message;
                return false;
            }
        }

        private void RefreshWarOverlay()
        {
            var mesh = new StrategicMapRenderer.Geometry();
            if (military != null && mode is StrategicMapMode.Military or StrategicMapMode.Political or StrategicMapMode.Logistics)
            {
                foreach (var invasion in military.Invasions)
                {
                    if (!atlas.Systems.TryGetValue(invasion.Staging ?? invasion.Origin, out var origin) ||
                        !atlas.Systems.TryGetValue(invasion.Target, out var target) || !Displayed(target)) continue;
                    var from = WorldPoint(origin);
                    var to = WorldPoint(target);
                    if (showContested) mesh.Circle(to, new Color32(251, 192, 119, 255), 6, true);
                    if (from == to) continue;
                    var heading = (to - from).normalized;
                    var side = new Vector2(-heading.y, heading.x);
                    var tint = FactionTint(invasion.Attacker, 236);
                    mesh.Line(from, to, tint, 2);
                    var tip = Vector2.Lerp(from, to, .8f);
                    float arrowSize = 2.6f;
                    mesh.Line(tip, tip - heading * arrowSize + side * arrowSize * .7f, tint, 2.3f);
                    mesh.Line(tip, tip - heading * arrowSize - side * arrowSize * .7f, tint, 2.3f);
                }
                if (mode == StrategicMapMode.Logistics)
                    foreach (var transfer in military.Transit)
                        for (int i = 1; i < transfer.Route.Length; i++)
                            if (atlas.Systems.TryGetValue(transfer.Route[i - 1], out var from) &&
                                atlas.Systems.TryGetValue(transfer.Route[i], out var to) && Displayed(to))
                                mesh.Line(WorldPoint(from), WorldPoint(to), new Color32(113, 200, 212, 205), 1.2f);
            }
            renderer.Invasions(mesh);
        }

        private Color32 FactionTint(string key, byte alpha)
        {
            if (key != null && atlas.Factions.TryGetValue(key, out var faction) && faction.Rgb is int rgb)
            {
                Color color = Color.Lerp(new Color32((byte)(rgb >> 16), (byte)(rgb >> 8), (byte)rgb, alpha), Color.white, .24f);
                color.a = alpha / 255f;
                return color;
            }
            return new Color32(183, 185, 190, alpha);
        }

        private readonly Dictionary<string, Color> diplomacyColors = new(StringComparer.Ordinal);

        private Color MilitaryTint(StrategicSnapshot.Claims claim)
        {
            if (mode == StrategicMapMode.HistoricalClaims)
            {
                var historically = claim.System.Ownership(currentDate);
                return CellColor(new StrategicSnapshot.Claims(claim.System, historically.State, historically.Owners));
            }
            if (militaryWorlds == null || !militaryWorlds.TryGetValue(claim.System.Id, out var data))
                return CellColor(claim);
            switch (mode)
            {
                case StrategicMapMode.Military:
                    return activeFronts.ContainsKey(data.Id) ? new Color32(142, 65, 61, 255) :
                        Color.Lerp(new Color32(46, 50, 57, 255), new Color32(176, 121, 60, 255), data.Garrison / 8100f);
                case StrategicMapMode.Economy:
                    return Color.Lerp(new Color32(46, 50, 57, 255), new Color32(86, 147, 121, 255), data.Economy / 6f);
                case StrategicMapMode.Logistics:
                    return data.SupplyCut ? new Color32(150, 68, 56, 255) :
                        Color.Lerp(new Color32(42, 49, 59, 255), new Color32(91, 153, 176, 255), (int)data.Hub / 3f);
                case StrategicMapMode.Diplomacy:
                    var reference = militaryFocusFaction ?? militaryWorlds.GetValueOrDefault(playerSystemId)?.Owner;
                    if (data.Owner == null || reference == null) return CellColor(claim);
                    if (data.Owner == reference) return new Color32(73, 116, 151, 255);
                    if (diplomacyColors.TryGetValue(data.Owner, out var cached)) return cached;
                    bool war = military.Wars.Any(value => value.Includes(reference) && value.Includes(data.Owner));
                    if (war) return diplomacyColors[data.Owner] = new Color32(146, 55, 59, 255);
                    var relation = military.Diplomacy.FirstOrDefault(row => row.A == reference && row.B == data.Owner ||
                        row.B == reference && row.A == data.Owner)?.Status;
                    return diplomacyColors[data.Owner] = relation switch
                    {
                        StrategicRelations.Allied => new Color32(73, 127, 94, 255),
                        StrategicRelations.BorderDispute => new Color32(145, 104, 65, 255),
                        _ => new Color32(47, 49, 55, 255)
                    };
                default:
                    return CellColor(claim);
            }
        }

        private void AppendMilitaryDetails(List<string> rows)
        {
            if (militaryWorlds == null || !militaryWorlds.TryGetValue(selected.Id, out var world)) return;
            rows.Add("\nStrategic forces");
            rows.Add($"Garrison {world.Garrison:N0}/{world.Capacity:N0} PV · tier {world.GarrisonTier}");
            rows.Add($"Economy tier {world.Economy} · {StrategicSimulation.NetAt(world, military.Month):N0} net PV/month");
            rows.Add(world.SupplyCut ? "Supply Cut" : "No recorded supply cut");
            if (activeFronts.TryGetValue(selected.Id, out var operation))
            {
                rows.Add($"{OwnerName(operation.Attacker)} {operation.Force:N0} PV → {OwnerName(operation.Defender)} {world.Garrison:N0} PV");
                rows.Add($"{operation.Progress / 100m:0.##}% conquest · {operation.Months} resolved month(s)");
                rows.Add($"Last dice {operation.AttackerDice} ({operation.AttackerModifier:+0;-0;0}) / {operation.DefenderDice} ({operation.DefenderModifier:+0;-0;0})");
                rows.Add($"Losses {operation.AttackerLoss:N0} / {operation.DefenderLoss:N0} PV · {(operation.SupplyCut ? "Offensive Supply Cut" : "Offensive supply connected")}");
            }
            foreach (var transfer in military.Transit.Where(transfer => transfer.Destination == world.Id))
                rows.Add($"{transfer.Pv:N0} PV en route · {CampaignWorkshop.MonthText(transfer.ArrivalMonth)}");
            if (mode == StrategicMapMode.HistoricalClaims)
                rows.Add("Recorded historical claimants: " + string.Join(" / ", selected.Ownership(currentDate).Owners.Select(OwnerName)));
        }

        private string MilitaryOverview()
        {
            if (military == null || military.HubRevision == 0) return "Strategic campaign balances will appear when the local atlas is ready.";
            var deployed = military.Invasions.ToLookup(front => front.Attacker);
            var garrisons = military.Worlds.Where(world => world.Owner != null).ToLookup(world => world.Owner);
            var transit = military.Transit.ToLookup(transfer => transfer.Owner);
            return string.Join("\n\n", military.Factions.Where(faction => garrisons.Contains(faction.Id) || faction.Reserve > 0)
                .OrderBy(faction => OwnerName(faction.Id), StringComparer.Ordinal).Select(faction =>
                {
                    long war = military.Wars.Sum(pool => pool.Includes(faction.Id) ? pool.Balance(faction.Id) : 0);
                    return $"{OwnerName(faction.Id)}\nReserve {faction.Reserve:N0} · garrisons {garrisons[faction.Id].Sum(world => world.Garrison):N0} PV" +
                        $"\nGross {faction.Gross:N0} / net {faction.Net:N0} PV per month" +
                        $"\nWar pools {war:N0} · committed {faction.OtherCommitments + deployed[faction.Id].Sum(front => front.Force):N0}" +
                        $" · transit {transit[faction.Id].Sum(transfer => transfer.Pv):N0} PV";
                }));
        }

        private string MilitaryNews() => military == null || military.News.Count == 0 ? "No strategic reports this campaign." :
            string.Join("\n", military.News.Skip(Math.Max(0, military.News.Count - 250)).Select(news =>
                $"{CampaignWorkshop.MonthText(news.Month)} · {news.Summary.Replace("mekhq:system:", "")}" +
                (detailedNews && news.Detail != null ? "\n" + news.Detail.Replace("mekhq:system:", "") : "")));
    }
}
