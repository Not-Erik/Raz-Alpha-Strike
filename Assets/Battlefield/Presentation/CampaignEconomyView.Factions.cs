using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace AlphaStrike.Battlefield
{
    internal sealed partial class CampaignEconomyView
    {
        private readonly List<Texture2D> emblems = new();

        private void ReleaseEmblems()
        {
            foreach (var image in emblems) UnityEngine.Object.Destroy(image);
            emblems.Clear();
        }

        private string FactionName(string id, int month) => CampaignCreation.FactionName(catalog, atlas, id, month);

        private void DrawFactions(CampaignState state, RectTransform content)
        {
            body.anchorMin = new Vector2(.12f, .08f);
            body.anchorMax = new Vector2(.88f, .92f);
            int year = state.Month / 100;
            bool military = state.Career == CampaignCareer.Military;
            var local = economy.LocalLender(state);
            var ids = catalog.HistoricalFactions(year)
                .Where(f => CampaignCreation.VisibleAtDate(catalog, f.Key, year))
                .Select(f => f.Key).ToHashSet(StringComparer.Ordinal);
            if (state.AllegianceFactionId != null) ids.Add(state.AllegianceFactionId);
            var factions = ids.Select(id => (Id: id, Name: FactionName(id, state.Month), Score: CampaignPricing.Standing(state, id)))
                .OrderByDescending(f => f.Id == state.AllegianceFactionId).ThenByDescending(f => f.Id == local)
                .ThenBy(f => f.Name, StringComparer.OrdinalIgnoreCase).ToArray();
            long extent = Math.Max(10, factions.Select(f => Math.Abs((long)f.Score)).DefaultIfEmpty().Max());
            summary.text = $"General reputation {state.GeneralReputation:+0;-0;0}   ·   {CampaignWorkshop.MonthText(state.Month)}   ·   " +
                $"Uncapped standing · Display range −{extent} to +{extent} · Center mark 0";
            float row = 0;
            if (military)
            {
                Line(content, $"{CampaignMilitary.RankName(CampaignMilitary.Rank(state))} · Rank 2 at +3, rank 3 at +5. " +
                    "Orders use fixed terms. Equipment comes through military requisitions. No voluntary lending.", ref row);
            }
            else
            {
                int steps = ContractRules.NegotiationAllowance(state.Scale, state.GeneralReputation);
                Line(content, $"General reputation allows {steps} negotiation {(steps == 1 ? "step" : "steps")} at Scale {state.Scale}. " +
                    "Standing affects local equipment prices and stock, employer access and loans.", ref row);
                Line(content, economy.LoanBlock(state) ?? "Eligible for a loan at the current location.", ref row);
            }
            if (factions.Length == 0) Line(content, "No verified factions for this year.", ref row);
            var images = EmblemFiles();
            foreach (var faction in factions)
            {
                bool affiliated = faction.Id == state.AllegianceFactionId;
                string role = affiliated ? " · Affiliation" : "";
                if (faction.Id == local) role += " · Local";
                var card = Strip(content, row, 94);
                HudWidgets.Surface(card, HudWidgets.Background);
                Emblem(card, images, faction.Name, catalog.NativeFactionLabel(faction.Id));
                var title = Text(card, faction.Name + role, 17, 74, 2, 0, 32);
                title.rectTransform.offsetMax = new Vector2(-238, -2);
                title.textWrappingMode = TextWrappingModes.Normal;
                var score = faction.Score;
                string standing = score <= CampaignPricing.ClosedStanding ? "Closed" : score < 0 ? "Restricted" :
                    score == 0 ? "Neutral" : "Favorable";
                var reputation = Text(card, $"{standing}   {score:+0;-0;0}", 17, 0, 2, 0, 32);
                reputation.alignment = TextAlignmentOptions.MidlineRight;
                reputation.rectTransform.anchorMin = new Vector2(1, 1);
                reputation.rectTransform.offsetMin = new Vector2(-232, -34);
                reputation.rectTransform.offsetMax = new Vector2(-10, -2);
                reputation.color = CashColor(score);
                float y = Mathf.Max(35, Mathf.Ceil(title.GetPreferredValues(title.text, card.rect.width - 312, 0).y) + 6);
                title.rectTransform.offsetMin = new Vector2(74, -y);
                DrawStandingBar(card, score, extent, y);
                string effects = StandingEffects(state, faction.Id, score, affiliated, military);
                var details = Text(card, effects, 15, 74, y + 17, 0, 40);
                details.rectTransform.offsetMax = new Vector2(-10, -y - 17);
                details.textWrappingMode = TextWrappingModes.Normal;
                float height = Mathf.Max(91, y + 25 + Mathf.Ceil(details.GetPreferredValues(effects, card.rect.width - 84, 0).y));
                card.sizeDelta = new Vector2(0, height);
                details.rectTransform.offsetMin = new Vector2(74, -height + 5);
                row += height + 5;
            }
            content.sizeDelta = new Vector2(0, row + 4);
        }

        private static string StandingEffects(CampaignState state, string id, int score, bool affiliated, bool military)
        {
            var band = CampaignEconomyCatalog.AccessBand(score);
            string stock = band.Tier == 0 ? "Market closed" : band.Restricted
                ? $"Tier {(band.Tier == 1 ? "1" : "1–2")} · Local production or trade score ≥{band.Trade} · No surplus salvage"
                : band.Trade > 0 ? $"Up to tier {band.Tier} · Tier {band.Tier} needs trade score ≥{band.Trade} · Local production exempt"
                : $"Stock up to tier {band.Tier} · Local production exempt";
            if (band.Tier != 0 && !military) stock = $"Equipment {CampaignPricing.PricePercent(score)}% of base · " + stock;
            if (military)
                return (band.Tier == 0 ? "Recruitment closed" : "Recruitment permitted") + " · " +
                    (affiliated ? "Parent faction · Military orders and requisitions" : "No assignment authority");
            string contracts = CampaignMilitary.Banned(state, id) ? "Employer banned after rogue departure" :
                band.Tier == 0 ? "Contracts closed" : "Contracts permitted by standing";
            string lending = score < 0 ? "Lending blocked" : "Lender threshold met";
            if (id == CampaignCreation.MercenaryFaction) lending = "No territorial lender";
            if (affiliated) lending += score >= CampaignEconomy.RequiredLoanReputation ? " · Affiliation qualifies" : " · Affiliation too low";
            return stock + "\n" + contracts + "   ·   " + lending;
        }

        private static void DrawStandingBar(RectTransform card, int score, long extent, float y)
        {
            var bar = Strip(card, y + 2, 10);
            bar.name = "Reputation bar";
            bar.offsetMin = new Vector2(74, -y - 12);
            bar.offsetMax = new Vector2(-10, -y - 2);
            HudWidgets.Surface(bar, HudWidgets.Graphite);
            var fill = HudWidgets.Rect(bar, "Standing fill");
            float end = .5f + .5f * score / extent;
            fill.anchorMin = new Vector2(Mathf.Min(.5f, end), 0);
            fill.anchorMax = new Vector2(Mathf.Max(.5f, end), 1);
            fill.offsetMin = fill.offsetMax = Vector2.zero;
            HudWidgets.Surface(fill, CashColor(score));
            var neutral = HudWidgets.Rect(bar, "Neutral marker");
            HudWidgets.Anchor(neutral, .5f, .5f);
            HudWidgets.Place(neutral, 0, 0, 2, 14);
            HudWidgets.Surface(neutral, HudWidgets.Ink);
        }

        // Local artwork stays external. Match exact normalized names, never guess a faction from a partial match.
        private static string EmblemKey(string name) =>
            string.Concat(name.Where(char.IsLetterOrDigit)).ToLowerInvariant();

        private static Dictionary<string, string> EmblemFiles()
        {
            var files = new Dictionary<string, string>(StringComparer.Ordinal);
            string root = Environment.GetEnvironmentVariable("ALPHASTRIKE_MEKHQ") ?? @"D:\Games\MekHQ-0.51.0\MekHQ-0.51.00";
            var images = Path.Combine(root, "data", "images");
            try
            {
                var logos = Path.Combine(images, "widgets", "Bloodwolf", "Parts", "boardview", "factions");
                if (Directory.Exists(logos))
                    foreach (string file in Directory.EnumerateFiles(logos, "*.png"))
                        files.TryAdd(EmblemKey(Path.GetFileNameWithoutExtension(file)), file);
                var universe = Path.Combine(images, "universe", "factions");
                if (Directory.Exists(universe))
                    foreach (string file in Directory.EnumerateFiles(universe, "logo_*.png"))
                        files.TryAdd(EmblemKey(Path.GetFileNameWithoutExtension(file).Substring(5)), file);
                var pieces = Path.Combine(images, "force", "Pieces", "Logos");
                if (Directory.Exists(pieces))
                    foreach (string file in Directory.EnumerateFiles(pieces, "*.png", SearchOption.AllDirectories).OrderBy(s => s, StringComparer.Ordinal))
                        files.TryAdd(EmblemKey(Path.GetFileNameWithoutExtension(file)), file);
            }
            catch (Exception error) when (ArmyLibrary.FileError(error)) { }
            return files;
        }

        private void Emblem(RectTransform card, Dictionary<string, string> files, string name, string native)
        {
            string key = EmblemKey(name);
            if (key == "mercenary") key = "mercenaries";
            if (files.TryGetValue(key, out var path) || native != null && files.TryGetValue(EmblemKey(native), out path))
            {
                try
                {
                    if (new FileInfo(path).Length <= 8 * 1024 * 1024)
                    {
                        var texture = new Texture2D(2, 2, TextureFormat.RGBA32, true);
                        emblems.Add(texture);
                        if (ImageConversion.LoadImage(texture, File.ReadAllBytes(path), markNonReadable: true))
                        {
                            var image = HudWidgets.Rect(card, "Faction emblem");
                            float scale = 54f / Mathf.Max(texture.width, texture.height);
                            HudWidgets.Place(image, 35 - texture.width * scale / 2, 44 - texture.height * scale / 2,
                                texture.width * scale, texture.height * scale);
                            if (Path.GetFileName(path).StartsWith("logo_", StringComparison.OrdinalIgnoreCase))
                            {
                                var backdrop = HudWidgets.Rect(card, "Emblem background");
                                HudWidgets.Place(backdrop, 6, 15, 58, 58);
                                HudWidgets.Surface(backdrop, HudWidgets.Secondary);
                                image.SetAsLastSibling();
                            }
                            image.gameObject.AddComponent<RawImage>().texture = texture;
                            return;
                        }
                    }
                }
                catch (Exception error) when (ArmyLibrary.FileError(error)) { }
            }
            var initial = Text(card, string.IsNullOrEmpty(name) ? "?" : name.Substring(0, 1), 23, 8, 16, 54, 54);
            initial.alignment = TextAlignmentOptions.Center;
            initial.color = HudWidgets.Secondary;
        }
    }
}
