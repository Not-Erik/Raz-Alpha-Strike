using System;
using UnityEngine;

namespace AlphaStrike.Battlefield
{
    internal sealed partial class StrategicMapView
    {
        private readonly Func<CampaignBattleWorkspace, ArmyBattleSetup, bool, string> launchTrack;
        private readonly Func<ArmyBuilderView.RuleState> trackRules;

        private void AddEconomyNavigation()
        {
            var nav = HudWidgets.Rect(sidebar, "Campaign navigation");
            nav.anchorMin = Vector2.zero;
            nav.anchorMax = new Vector2(1, 0);
            nav.pivot = Vector2.zero;
            HudWidgets.Place(nav, 0, 0, 0, 108);
            HudWidgets.Surface(nav, HudWidgets.Title);
            Button(nav, "Open campaign personnel", "Personnel", OpenPersonnel, 4, 0, .5f);
            Button(nav, "Open campaign workshop", "Workshop", OpenWorkshop, 4, .5f, 1);
            Button(nav, "Open campaign market", "Market", () => OpenEconomy(false), 40, 0, .5f);
            Button(nav, "Open campaign finances", "Finances", () => OpenEconomy(true), 40, .5f, 1);
            Button(nav, "Open campaign contracts", "Contracts", OpenContracts, 76, 0, 1);
        }

        private void OpenEconomy(bool finances)
        {
            if (atlas == null || campaignStore == null || campaignCatalog == null)
            {
                status.text = "Load the local atlas and unit catalog to open campaign accounts.";
                return;
            }
            if (economyView?.IsOpen == true || personnelView?.IsOpen == true || workshopView?.IsOpen == true || contractsView?.IsOpen == true) return;
            try
            {
                EnsureCampaignSession();
                economyView = new CampaignEconomyView(root, campaignSession, economy, atlas, finances, ApplyEconomyState);
            }
            catch (Exception error) when (ArmyLibrary.FileError(error))
            { status.text = error.Message; }
        }

        private void EnsureCampaignSession()
        {
            economy ??= new CampaignEconomy(new CampaignEconomyCatalog(campaignCatalog, atlas));
            personnel ??= new CampaignPersonnel(campaignCatalog, economy);
            workshop ??= new CampaignWorkshop(new CampaignWorkshopCatalog(campaignCatalog, atlas, personnel), economy);
            graph ??= graphLoading?.GetAwaiter().GetResult() ?? new StrategicJumpGraph(atlas.Catalog.Systems);
            contracts ??= new CampaignContracts(new CampaignContractCatalog(campaignCatalog, atlas, graph, personnel), economy, personnel, workshop);
            economy.Contracts = contracts;
            campaignSession ??= new CampaignSession(campaignStore, campaign.Id,
                new CampaignCalendarEngine(new ICampaignMonthlyRule[] { workshop, contracts, economy, personnel, new CampaignMilitary() }, economy));
        }

        private void OpenPersonnel()
        {
            if (personnelView?.IsOpen == true || economyView?.IsOpen == true || workshopView?.IsOpen == true || contractsView?.IsOpen == true) return;
            if (atlas == null || campaignStore == null || campaignCatalog == null)
            {
                status.text = "Load the local atlas and unit catalog to open personnel.";
                return;
            }
            try
            {
                EnsureCampaignSession();
                personnelView = new CampaignPersonnelView(root, campaignSession, personnel, campaignCatalog, ApplyEconomyState,
                    () => OpenEconomy(false));
            }
            catch (Exception error) when (ArmyLibrary.FileError(error)) { status.text = error.Message; }
        }

        private void OpenWorkshop()
        {
            if (atlas == null || campaignStore == null || campaignCatalog == null)
            { status.text = "Load the local atlas and unit catalog to open the Workshop."; return; }
            if (workshopView?.IsOpen == true || personnelView?.IsOpen == true || economyView?.IsOpen == true || contractsView?.IsOpen == true) return;
            try
            {
                EnsureCampaignSession();
                workshopView = new CampaignWorkshopView(root, campaignSession, workshop, ApplyEconomyState);
            }
            catch (Exception error) when (ArmyLibrary.FileError(error)) { status.text = error.Message; }
        }

        internal void OpenContracts()
        {
            if (atlas == null || campaignStore == null || campaignCatalog == null)
            { status.text = "Load the local atlas and unit catalog to open Contracts."; return; }
            if (workshopView?.IsOpen == true || personnelView?.IsOpen == true || economyView?.IsOpen == true || contractsView?.IsOpen == true) return;
            try
            {
                EnsureCampaignSession();
                contractsView = new CampaignContractsView(root, campaignSession, contracts, economy, atlas, graph, ApplyEconomyState,
                    campaignStore, campaignCatalog, personnel, launchTrack, trackRules);
            }
            catch (Exception error) when (ArmyLibrary.FileError(error)) { status.text = error.Message; }
        }

        private void ApplyEconomyState(CampaignState updated)
        {
            bool monthChanged = updated.Month != campaign.Month;
            campaign = updated;
            heading.text = $"{campaign.CompanyName} · {campaign.Treasury:N0} C-Bills";
            if (playerSystemId != updated.LocationSystemId) PlayerSystemId = updated.LocationSystemId;
            if (monthChanged) ApplyDate(CampaignCalendar.FirstDay(updated.Month));
        }
    }
}
