using System;
using UnityEngine;

namespace AlphaStrike.Battlefield
{
    internal sealed partial class StrategicMapView
    {
        private readonly Func<CampaignBattleWorkspace, ArmyBattleSetup, bool, string> launchTrack;
        private readonly Func<ArmyBuilderView.RuleState> trackRules;
        private CampaignStrategic strategicRules;

        private void OpenEconomy(CampaignEconomyView.Page page, string transaction = null, Func<CampaignTransition> preview = null, string[] review = null)
        {
            if (snapshot == null || graph == null || campaignStore == null || campaignCatalog == null)
            {
                status.text = "Load the local atlas and unit catalog to open campaign accounts.";
                return;
            }
            if (economyView?.IsOpen == true || personnelView?.IsOpen == true || workshopView?.IsOpen == true || contractsView?.IsOpen == true) return;
            try
            {
                EnsureCampaignSession();
                economyView = new CampaignEconomyView(root, campaignSession, economy, atlas, page, ApplyEconomyState, campaignCatalog, personnel, transaction != null);
                if (transaction != null) economyView.OpenTransaction(transaction, preview ?? campaignSession.PreviewAdvance, review);
            }
            catch (Exception error) when (ArmyLibrary.FileError(error))
            { status.text = error.Message; }
        }

        private void EnsureCampaignSession()
        {
            economy ??= new CampaignEconomy(new CampaignEconomyCatalog(campaignCatalog, atlas));
            personnel ??= new CampaignPersonnel(campaignCatalog, economy);
            workshop ??= new CampaignWorkshop(new CampaignWorkshopCatalog(campaignCatalog, atlas, personnel), economy);
            strategicRules ??= new CampaignStrategic(atlas.Catalog, graph);
            contracts ??= new CampaignContracts(new CampaignContractCatalog(campaignCatalog, atlas, graph, personnel, campaignLocations), economy, personnel, workshop, strategicRules);
            economy.Contracts = contracts;
            campaignSession ??= new CampaignSession(campaignStore, campaign.Id,
                new CampaignCalendarEngine(new ICampaignMonthlyRule[] { strategicRules, workshop, contracts, economy, personnel, new CampaignMilitary() }, economy));
        }

        private void OpenPersonnel()
        {
            if (personnelView?.IsOpen == true || economyView?.IsOpen == true || workshopView?.IsOpen == true || contractsView?.IsOpen == true) return;
            if (snapshot == null || graph == null || campaignStore == null || campaignCatalog == null)
            {
                status.text = "Load the local atlas and unit catalog to open personnel.";
                return;
            }
            try
            {
                EnsureCampaignSession();
                personnelView = new CampaignPersonnelView(root, campaignSession, personnel, campaignCatalog, ApplyEconomyState,
                    economy);
            }
            catch (Exception error) when (ArmyLibrary.FileError(error)) { status.text = error.Message; }
        }

        internal Action<string, string, string, Action<string>, Team, float> RosterPainter { get; set; }

        private void OpenUnits()
        {
            if (snapshot == null || graph == null || campaignStore == null || campaignCatalog == null)
            { status.text = "Load the local atlas and unit catalog to open the Workshop."; return; }
            if (workshopView?.IsOpen == true || personnelView?.IsOpen == true || economyView?.IsOpen == true || contractsView?.IsOpen == true) return;
            try
            {
                EnsureCampaignSession();
                workshopView = new CampaignWorkshopView(root, campaignSession, workshop, ApplyEconomyState, campaignCatalog, personnel, RosterPainter);
            }
            catch (Exception error) when (ArmyLibrary.FileError(error)) { status.text = error.Message; }
        }

        private bool contractsRequested;

        internal void OpenContracts()
        {
            if (loadingFailed) return;
            if (campaignStore == null || campaignCatalog == null)
            { status.text = "Load the local unit catalog to open Contracts."; return; }
            if (snapshot == null || graph == null)
            {
                // A battle returns directly to its settlement while the campaign map opens.
                contractsRequested = true;
                return;
            }
            contractsRequested = false;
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
            bool hasMilitary = RefreshMilitary();
            RefreshHeadquarters();
            if (playerSystemId != updated.LocationSystemId)
            {
                PlayerSystemId = updated.LocationSystemId;
                if (atlas.Systems.TryGetValue(updated.LocationSystemId, out var location)) selected = location;
            }
            if (monthChanged || hasMilitary && snapshotMilitaryRevision != military.PoliticalRevision)
            {
                ApplyDate(CampaignCalendar.FirstDay(updated.Month));
                return;
            }
            if (snapshot == null) return;
            status.text = "Company location · " + SystemName(updated.LocationSystemId);
            RefreshRoute();
            if (hasMilitary)
            {
                filterRevision++;
                RefreshMarkers();
                RefreshTerritory();
                RefreshWarOverlay();
            }
            ShowSystem();
        }
    }
}
