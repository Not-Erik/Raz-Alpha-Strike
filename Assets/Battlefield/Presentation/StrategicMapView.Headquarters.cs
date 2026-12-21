using System;
using System.Linq;
using System.Text;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace AlphaStrike.Battlefield
{
    internal sealed partial class StrategicMapView
    {
        private enum CompanyPage { Readiness, Units, Factions, Military, News }
        private CompanyPage companyPage;
        private RectTransform headquartersMenu;
        private PilotPortraitView commanderPortrait;
        private HudText commanderName, companyDetails, companyTitle;

        private Button CreateHeadquartersMenu()
        {
            var menu = HudWidgets.Button(header, campaign == null ? "Strategic menu" : "Campaign menu", "",
                ToggleHeadquartersMenu, label: false);
            BattleActionBar.CreateIcon(menu.transform, BattleAction.Menu).color = Color.white;
            return menu;
        }

        private void ToggleHeadquartersMenu()
        {
            if (headquartersMenu != null) { CloseHeadquartersMenu(); return; }
            headquartersMenu = HudWidgets.Rect(root, "Strategic context commands");
            HudWidgets.Anchor(headquartersMenu, 1, 1);
            HudWidgets.Place(headquartersMenu, -8, 46, Mathf.Min(232, sidebar.rect.width - 12), campaign == null ? 44 : 151);
            HudWidgets.Surface(headquartersMenu, HudWidgets.Graphite);
            if (campaign == null)
            {
                Button(headquartersMenu, "Return from Strategic Map", "Return to Main Menu", Close, 6, 0, 1);
                return;
            }
            Button(headquartersMenu, "Company overview", "Company overview", () =>
            {
                ShowCompany(CompanyPage.Readiness);
                CloseHeadquartersMenu();
            }, 5, 0, 1);
            Button(headquartersMenu, "Faction military strength", "Faction military strength", () =>
            { ShowCompany(CompanyPage.Military); CloseHeadquartersMenu(); }, 40, 0, 1);
            Button(headquartersMenu, "Strategic news", "Strategic news", () =>
            {
                if (companyPage == CompanyPage.News) detailedNews = !detailedNews;
                companyPage = CompanyPage.News;
                RefreshHeadquarters();
                CloseHeadquartersMenu();
            }, 75, 0, 1);
            Button(headquartersMenu, "Return to main menu", "Return to main menu", Close, 110, 0, 1);
        }

        private void CloseHeadquartersMenu()
        {
            headquartersMenu.gameObject.SetActive(false);
            UnityEngine.Object.Destroy(headquartersMenu.gameObject);
            headquartersMenu = null;
        }

        private void AddHeadquarters()
        {
            var company = Area(root, "Campaign company", 0, .21f, 4, 49, 5);
            HudWidgets.Surface(company, HudWidgets.Graphite);
            var title = Area(company, "Company title", 0, 1, 0, 34, 0, true);
            HudWidgets.Surface(title, HudWidgets.Title);
            companyTitle = RowLabel(title, "Company", 17, 0, 34);
            commanderPortrait = new PilotPortraitView(company);
            HudWidgets.Place(commanderPortrait.Root, 7, 40, 76, 76);
            commanderName = RowLabel(company, "", 17, 42, 72);
            commanderName.rectTransform.offsetMin = new Vector2(90, -114);
            commanderName.textWrappingMode = TextWrappingModes.Normal;
            commanderName.overflowMode = TextOverflowModes.Ellipsis;
            var scroll = HudWidgets.Scroll(company, "Company information", out var content);
            scroll.anchorMin = Vector2.zero;
            scroll.anchorMax = Vector2.one;
            scroll.offsetMin = new Vector2(8, 7);
            scroll.offsetMax = new Vector2(-8, -122);
            companyDetails = HudWidgets.Label(content, "Readiness and accounts", "", 16);
            companyDetails.textWrappingMode = TextWrappingModes.Normal;
            companyDetails.alignment = TextAlignmentOptions.TopLeft;
            companyDetails.richText = false;
            content.gameObject.AddComponent<ContentSizeFitter>().verticalFit = ContentSizeFitter.FitMode.PreferredSize;
            var layout = content.gameObject.AddComponent<VerticalLayoutGroup>();
            layout.childControlHeight = layout.childControlWidth = true;
            layout.childForceExpandHeight = false;

            var nav = HudWidgets.Rect(root, "Headquarters navigation");
            nav.anchorMin = Vector2.zero;
            nav.anchorMax = new Vector2(1, 0);
            nav.offsetMin = Vector2.zero;
            nav.offsetMax = new Vector2(0, 46);
            HudWidgets.Surface(nav, HudWidgets.Title);
            var commands = new (string Label, string Hint, Action Run)[]
            {
                ("Units", "Show owned equipment and its readiness.", () => ShowCompany(CompanyPage.Units)),
                ("Personnel", "Assignments, injuries and training.", OpenPersonnel),
                ("Workshop", "Repairs, rearming and refits.", OpenWorkshop),
                ("Market", "Local stock and recruitment.", () => OpenEconomy(false)),
                ("Contracts", "Contracts, assignments and battles.", OpenContracts),
                ("Finances", "Treasury, loans and transaction history.", () => OpenEconomy(true)),
                ("Factions", "Show company standing by faction.", () => ShowCompany(CompanyPage.Factions)),
                ("Advance Month", "Review income, upkeep, completed activities and unresolved battles.", () => OpenEconomy(true, "Advance Month"))
            };
            for (int index = 0; index < commands.Length; index++)
            {
                var command = commands[index];
                var button = Button(nav, command.Label, command.Label, command.Run, 5, (float)index / commands.Length,
                    (index + 1f) / commands.Length);
                InRow((RectTransform)button.transform, 5, 36, (float)index / commands.Length, (index + 1f) / commands.Length);
                var hint = button.gameObject.AddComponent<HudHint>();
                hint.Explanation = command.Hint;
                hint.Show = text => status.text = text ?? "";
            }
            var travel = HudWidgets.Button(sidebar, "Review campaign travel", "Review travel", ReviewHeadquartersTravel);
            var rect = (RectTransform)travel.transform;
            rect.anchorMin = Vector2.zero;
            rect.anchorMax = new Vector2(1, 0);
            rect.offsetMin = new Vector2(6, 4);
            rect.offsetMax = new Vector2(-6, 36);
            RefreshHeadquarters();
        }

        private void ShowCompany(CompanyPage page)
        {
            companyPage = companyPage == page ? CompanyPage.Readiness : page;
            RefreshHeadquarters();
        }

        private void ReviewHeadquartersTravel()
        {
            if (selected == null || selected.Connector || selected.Id == playerSystemId || graph == null)
            {
                status.text = "Select a reachable destination system.";
                return;
            }
            string destination = selected.Id;
            OpenEconomy(true, "Review travel", () => campaignSession.PreviewTravel(graph, destination, campaign.Scale));
        }

        private void RefreshHeadquarters()
        {
            if (campaign == null || companyDetails == null) return;
            heading.text = campaign.CompanyName;
            headquartersBalance.text = $"{campaign.Treasury:N0} C-Bills · {CampaignWorkshop.MonthText(campaign.Month)}";
            var history = CampaignPersonnel.Read(campaign);
            var commander = campaign.Pilots.FirstOrDefault(pilot => pilot.Id == campaign.CommanderId);
            commanderName.text = commander.Id == Guid.Empty ? "Commander unavailable" :
                commander.Name + (string.IsNullOrEmpty(commander.Callsign) ? "" : "\n" + commander.Callsign);
            if (commander.Id != Guid.Empty)
            {
                var portraitService = personnel ?? new CampaignPersonnel(campaignCatalog);
                var identity = portraitService.Identity(campaign, commander);
                commanderPortrait.Bind(identity.Portrait, factionBorn: identity.FactionBorn);
            }
            var report = new StringBuilder();
            var assets = CampaignWorkshop.Read(campaign);
            var accounts = CampaignEconomy.Read(campaign);
            companyTitle.text = companyPage == CompanyPage.Readiness ? "Company" : companyPage.ToString();
            string FactionName(string id) => atlas?.Factions.Values.FirstOrDefault(faction => faction.ExistingId == id ||
                faction.MulIds.Contains(id))?.Name ?? id;
            switch (companyPage)
            {
                case CompanyPage.Units:
                    foreach (var unit in campaign.Units)
                    {
                        string label = economy?.UnitName(unit.VariantId) ?? unit.VariantId;
                        var readiness = assets.Find(unit.Id);
                        report.AppendLine(label).Append("  ").AppendLine(readiness?.Job != null
                            ? $"Workshop until {CampaignWorkshop.MonthText(readiness.Job.DueMonth)}"
                            : readiness?.Damage.ToString() ?? "Fit");
                    }
                    break;
                case CompanyPage.Factions:
                    foreach (var item in campaign.FactionReputation.OrderBy(item => FactionName(item.FactionId), StringComparer.Ordinal))
                        report.AppendLine($"{FactionName(item.FactionId)}  {item.Reputation:+#;-#;0}");
                    break;
                case CompanyPage.Military:
                    report.Append(MilitaryOverview());
                    break;
                case CompanyPage.News:
                    companyTitle.text = detailedNews ? "Strategic news · detailed" : "Strategic news";
                    report.Append(MilitaryNews());
                    break;
                default:
                    int ready = campaign.Units.Count(unit => unit.PilotId.HasValue &&
                        history.Find(unit.PilotId.Value) is not ({ Dead: true } or { Wounds: >= 3 } or { Departed: true }) &&
                        assets.Find(unit.Id) is not ({ Damage: >= CampaignRepairLevel.RecoverableDestroyed } or { Job: not null }));
                    report.AppendLine(campaign.Career == CampaignCareer.Military
                        ? CampaignMilitary.RankName(CampaignMilitary.Rank(campaign)) : "Mercenary company");
                    report.AppendLine($"Scale {campaign.Scale} · {ready}/{campaign.Units.Length} crewed units available");
                    report.AppendLine($"General reputation {campaign.GeneralReputation:+#;-#;0}");
                    report.AppendLine($"Affiliation {FactionName(campaign.AllegianceFactionId)}");
                    report.AppendLine($"Treasury {campaign.Treasury:N0} C-Bills");
                    if (accounts.Debt != 0) report.AppendLine($"Warchest Debt {accounts.Debt:N0} C-Bills");
                    if (accounts.Loan != null) report.AppendLine($"Loan {accounts.Loan.Balance:N0} C-Bills");
                    if (campaign.History.Where(item => item.Month == campaign.Month && item.Kind == CampaignEventKind.Cash).ToArray() is { Length: > 0 } cash)
                    {
                        report.AppendLine($"This month in {cash.Sum(item => Math.Max(0, item.Amount)):N0}");
                        report.AppendLine($"This month out {-cash.Sum(item => Math.Min(0, item.Amount)):N0}");
                    }
                    if (campaign.Travel is { } trip) report.AppendLine($"Travel arrival {CampaignWorkshop.MonthText(trip.ArrivalMonth)}");
                    break;
            }
            companyDetails.text = report.ToString();
        }
    }
}
