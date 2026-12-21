using System;
using UnityEngine;

namespace AlphaStrike.Battlefield
{
    internal sealed partial class StrategicMapView
    {
        private void AddEconomyNavigation()
        {
            var nav = HudWidgets.Rect(sidebar, "Campaign navigation");
            nav.anchorMin = Vector2.zero;
            nav.anchorMax = new Vector2(1, 0);
            nav.pivot = Vector2.zero;
            HudWidgets.Place(nav, 0, 0, 0, 42);
            HudWidgets.Surface(nav, HudWidgets.Title);
            Button(nav, "Open campaign personnel", "Personnel", OpenPersonnel, 7, 0, .34f);
            Button(nav, "Open campaign market", "Market", () => OpenEconomy(false), 7, .34f, .67f);
            Button(nav, "Open campaign finances", "Finances", () => OpenEconomy(true), 7, .67f, 1);
        }

        private void OpenEconomy(bool finances)
        {
            if (atlas == null || campaignStore == null || campaignCatalog == null)
            {
                status.text = "Load the local atlas and unit catalog to open campaign accounts.";
                return;
            }
            if (economyView?.IsOpen == true || personnelView?.IsOpen == true) return;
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
            campaignSession ??= new CampaignSession(campaignStore, campaign.Id,
                new CampaignCalendarEngine(new ICampaignMonthlyRule[] { economy, personnel }, economy));
        }

        private void OpenPersonnel()
        {
            if (personnelView?.IsOpen == true || economyView?.IsOpen == true) return;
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
