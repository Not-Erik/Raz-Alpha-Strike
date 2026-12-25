using System;
using System.Linq;
using System.Collections.Generic;
using System.Text;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace AlphaStrike.Battlefield
{
    internal sealed partial class StrategicMapView
    {
        private enum CompanyPage { Readiness, Military, News }
        private CompanyPage companyPage;
        private RectTransform headquartersMenu, companyPanel;
        private Button travelButton, detailsButton;
        private HudText assignmentLabel;
        private bool detailsExpanded;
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
                ShowCompany(CompanyPage.News);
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

        private void ShowCompany(CompanyPage page)
        {
            CloseCompany();
            companyPage = page;
            companyPanel = HudWidgets.Rect(root, "Company overview dialog");
            HudWidgets.Fill(companyPanel);
            HudWidgets.Surface(companyPanel, new Color(0, 0, 0, .65f));
            var company = DialogPanel(companyPanel, "Company information panel", 540);
            HudWidgets.Surface(company, HudWidgets.Graphite);
            var title = Area(company, "Company title", 0, 1, 0, 34, 0, true);
            HudWidgets.Surface(title, HudWidgets.Title);
            companyTitle = RowLabel(title, "Company", 17, 0, 34);
            InRow(companyTitle.rectTransform, 0, 34, 0, .66f);
            Button(title, "Close company overview", "Return", CloseCompany, 1, .68f, 1);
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
            if (page == CompanyPage.Readiness && campaign.Career == CampaignCareer.Mercenary && campaignStore != null && campaignCatalog != null)
            {
                scroll.offsetMin = new Vector2(8, 46);
                var service = HudWidgets.Button(company, "Military service", "Military service", ReviewService);
                var rect = (RectTransform)service.transform;
                rect.anchorMin = Vector2.zero;
                rect.anchorMax = new Vector2(1, 0);
                rect.offsetMin = new Vector2(8, 6);
                rect.offsetMax = new Vector2(-8, 39);
            }
            scroll.offsetMax = new Vector2(-8, -122);
            companyDetails = HudWidgets.Label(content, "Readiness and accounts", "", 16);
            companyDetails.textWrappingMode = TextWrappingModes.Normal;
            companyDetails.alignment = TextAlignmentOptions.TopLeft;
            companyDetails.richText = false;
            content.gameObject.AddComponent<ContentSizeFitter>().verticalFit = ContentSizeFitter.FitMode.PreferredSize;
            var layout = content.gameObject.AddComponent<VerticalLayoutGroup>();
            layout.childControlHeight = layout.childControlWidth = true;
            layout.childForceExpandHeight = false;

            RefreshHeadquarters();
        }

        private void ReviewService()
        {
            if (snapshot == null || graph == null)
            {
                status.text = "Wait for campaign data and jump routes.";
                return;
            }
            CloseCompany();
            EnsureCampaignSession();
            var id = contracts.LocalEnlistmentFaction(campaign);
            var faction = id == null ? "No eligible local faction" : campaignCatalog.NativeFactionLabel(id);
            OpenEconomy(CampaignEconomyView.Page.Finances, "Military service", () => campaignSession.PreviewAction(contracts.Enlist()), new[]
            {
                "Enlistment is voluntary. Confirm only to change career and allegiance.",
                "Proposed service · " + faction,
                "The company transfers its equipment to the state and clears eligible debt.",
                "Minimum commitment · 12 months"
            });
        }

        internal void CloseCompany()
        {
            if (companyPanel == null) return;
            companyPanel.gameObject.SetActive(false);
            UnityEngine.Object.Destroy(companyPanel.gameObject);
            companyPanel = null;
        }

        private void AddHeadquarters()
        {
            var nav = HudWidgets.Rect(root, "Headquarters navigation");
            nav.anchorMin = Vector2.zero;
            nav.anchorMax = new Vector2(1, 0);
            nav.offsetMin = Vector2.zero;
            nav.offsetMax = new Vector2(0, 46);
            HudWidgets.Surface(nav, HudWidgets.Title);
            var commands = new (string Label, string Hint, Action Run)[]
            {
                ("Units", "Equipment, crew, painting and Workshop orders.", OpenUnits),
                ("Personnel", "Assignments, injuries and training.", OpenPersonnel),

                ("Market", "Buy and sell equipment.", () => OpenEconomy(CampaignEconomyView.Page.Market)),
                ("Contracts", "Contracts, assignments and battles.", OpenContracts),
                ("Finances", "Treasury, monthly forecast and transaction history.", () => OpenEconomy(CampaignEconomyView.Page.Finances)),
                ("Factions", "Show company standing by faction.", () => OpenEconomy(CampaignEconomyView.Page.Factions)),
                ("Advance Month", "Review income, upkeep, completed activities and unresolved battles.", () => OpenEconomy(CampaignEconomyView.Page.Finances, "Advance Month"))
            };
            for (int index = 0; index < commands.Length; index++)
            {
                var command = commands[index];
                var button = Button(nav, command.Label, command.Label, command.Run, 5, (float)index / commands.Length,
                    (index + 1f) / commands.Length);
                InRow((RectTransform)button.transform, 5, 36, (float)index / commands.Length, (index + 1f) / commands.Length);
                if (command.Label == "Contracts") assignmentLabel = button.GetComponentInChildren<HudText>();
                var hint = button.gameObject.AddComponent<HudHint>();
                hint.Explanation = command.Hint;
                hint.Show = text =>
                {
                    if (snapshot != null && !loadingFailed)
                        status.text = text ?? ("Company location · " + SystemName(campaign.LocationSystemId));
                };
            }
            travelButton = HudWidgets.Button(sidebar, "Review campaign travel", "Travel", ReviewHeadquartersTravel);
            detailsButton = HudWidgets.Button(sidebar, "Planetary details", "Planetary details", () =>
            {
                detailsExpanded = !detailsExpanded;
                ShowSystem();
            });
            PlaceAction(detailsButton, 0, .58f);
            PlaceAction(travelButton, .58f, 1);
            travelButton.interactable = detailsButton.interactable = false;
            RefreshHeadquarters();

            static void PlaceAction(Button button, float left, float right)
            {
                var rect = (RectTransform)button.transform;
                rect.anchorMin = new Vector2(left, 0);
                rect.anchorMax = new Vector2(right, 0);
                rect.offsetMin = new Vector2(6, 5);
                rect.offsetMax = new Vector2(-6, 40);
            }
        }

        private string SystemName(string id) => snapshot != null && snapshot.DisplayNames.TryGetValue(id, out var name) ? name : id;

        private (int Scale, int Months, string Arrival, long Gross, long Reimbursement) TravelQuote(CampaignContract agreement)
        {
            int scale = agreement?.Scale ?? campaign.Scale;
            var estimate = StrategicTransportation.Quote(route.Jumps, scale, 0);
            long gross = estimate.Gross * CampaignCalendarEngine.CbillsPerSupportPoint;
            var arrival = CampaignCalendar.Add(campaign.Month, estimate.DraconisMonths);
            return (scale, estimate.DraconisMonths, CampaignWorkshop.MonthText(arrival), gross, CampaignEconomy.EmployerFare(agreement, gross));
        }

        private void ShowCampaignSystem()
        {
            var rows = new List<string>();
            bool destination = selected != null && selected.Id != campaign.LocationSystemId;
            detailsButton.interactable = selected != null;
            detailsButton.GetComponentInChildren<HudText>().text = detailsExpanded ? "Hide details" : "Planetary details";
            travelButton.interactable = destination && route != null && route.Jumps > 0 && !campaign.Travel.HasValue &&
                campaignStore != null && campaignCatalog != null;
            if (selected == null)
            {
                readout.text = "Select a destination on the map or search by name.\n\nDrag to pan. Scroll to zoom.";
                return;
            }

            var claim = snapshot.Ownership[selected.Id];
            rows.Add(selected.NameAt(currentDate));
            rows.Add(claim.Owners.Length == 0 || claim.State == StrategicOwnership.Independent ? claim.State.ToString() :
                string.Join(" / ", claim.Owners.Select(OwnerName)) +
                (claim.State == StrategicOwnership.Contested ? " · Contested" : ""));
            rows.Add("\nServices");
            rows.Add(DescribeSite(selected.Id));
            AppendServices(rows, selected);
            if (!destination && !campaign.Travel.HasValue && CampaignEconomyCatalog.MarketFaction(campaignCatalog, atlas, campaign) != null)
                rows.Add(campaign.Career == CampaignCareer.Military ? "Military requisitions" : "Local market");
            if (campaign.Travel is { } trip)
                rows.Add($"\nIn transit to {SystemName(trip.Route[^1])}\nArrival · {CampaignWorkshop.MonthText(trip.ArrivalMonth)}");
            else if (!destination) rows.Add("\nCompany location");
            else if (route == null) rows.Add(graph == null && !routeGraphFailed ? "\nFinding route…" : "\nNo available 30 LY route.");
            else
            {
                var agreement = CampaignContracts.FareAgreement(campaign, selected.Id);
                var blocker = CampaignEconomy.TravelBlock(campaign, agreement);
                if (blocker != null)
                {
                    rows.Add("\n" + blocker);
                    travelButton.interactable = false;
                }
                rows.Add($"\nFrom {SystemName(campaign.LocationSystemId)}");
                rows.Add($"{route.Jumps} {(route.Jumps == 1 ? "jump" : "jumps")} · {route.Distance:0.##} LY");
                var quote = TravelQuote(agreement);
                rows.Add($"Company fare · {quote.Gross - quote.Reimbursement:N0} C-Bills");
                rows.Add("Arrival · " + quote.Arrival);
            }
            if (activeFronts?.ContainsKey(selected.Id) == true || mode is StrategicMapMode.Military or StrategicMapMode.Logistics)
                AppendMilitaryDetails(rows);
            if (detailsExpanded)
            {
                AppendStrategicDetails(rows);
                if (mode is not (StrategicMapMode.Military or StrategicMapMode.Logistics) && activeFronts?.ContainsKey(selected.Id) != true)
                    AppendMilitaryDetails(rows);
            }
            readout.text = string.Join("\n", rows);
        }

        private void ReviewHeadquartersTravel()
        {
            if (!travelButton.interactable || selected == null || route == null) return;
            var destination = selected.Id;
            var quote = TravelQuote(CampaignContracts.FareAgreement(campaign, destination));
            var lines = new[]
            {
                $"{SystemName(campaign.LocationSystemId)} → {SystemName(destination)}",
                $"{route.Jumps} {(route.Jumps == 1 ? "jump" : "jumps")} · {route.Distance:0.##} LY · Scale {quote.Scale}",
                quote.Months == 0 ? "Duration · Same month" : $"Duration · {quote.Months} additional month(s)",
                "Arrival · " + quote.Arrival,
                $"Gross fare · {quote.Gross:N0} C-Bills",
                $"Employer reimbursement · {quote.Reimbursement:N0} C-Bills",
                $"Company fare · {quote.Gross - quote.Reimbursement:N0} C-Bills"
            };
            OpenEconomy(CampaignEconomyView.Page.Finances, "Review travel", () => campaignSession.PreviewTravel(graph, destination, quote.Scale), lines);
        }

        private void RefreshHeadquarters()
        {
            if (campaign == null) return;
            heading.text = campaign.CompanyName;
            headquartersBalance.text = $"{campaign.Treasury:N0} C-Bills";
            assignmentLabel.text = campaign.Career == CampaignCareer.Military ? "Orders" : "Contracts";
            if (companyPanel == null) return;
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
            companyTitle.text = companyPage == CompanyPage.Readiness ? "Company" : companyPage.ToString();
            string FactionName(string id) => CampaignCreation.FactionName(campaignCatalog, atlas, id, campaign.Month);
            switch (companyPage)
            {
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
                    if (campaign.Travel is { } trip) report.AppendLine($"Travel arrival {CampaignWorkshop.MonthText(trip.ArrivalMonth)}");
                    break;
            }
            companyDetails.text = report.ToString();
        }
    }
}
