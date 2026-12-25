using System;
using System.Threading.Tasks;

namespace AlphaStrike.Battlefield
{
    internal sealed partial class PrototypeHud
    {
        private CampaignCreationView campaignCreation;
        private ArmyBuilderView campaignRoster;
        private CampaignFileStore campaignStore;
        private CampaignStart campaignStart;

        internal bool HasOpenCampaignSetup => campaignCreation?.IsOpen == true;

        private void OpenCampaignSetup() => OpenCampaignSetup(CampaignFileStore.ForPlayer(), StrategicMapView.StartAtlasLoad());

        internal void OpenCampaignSetup(CampaignFileStore store, Task<StrategicAtlas> atlas)
        {
            if (campaignCreation != null) return;
            SetDrawer(Drawer.None);
            ShowHint(null);
            campaignStore = store;
            campaignCreation = new CampaignCreationView(canvasRect, browserCatalog, atlas,
                EditCampaignRoster, () => CloseCampaignSetup(returnToMenu: true));
            campaignCreation.Layout(width, height, touch);
        }

        internal void TickCampaignSetup(bool input)
        {
            campaignCreation?.Resize(width, height, touch);
            campaignCreation?.Tick(input);
        }

        private void EditCampaignRoster(CampaignStart start)
        {
            campaignStart = start;
            campaignRoster ??= new ArmyBuilderView(canvasRect, browserCatalog, () => CampaignCreation.RosterRules, null,
                () => campaignCreation.Show(true), foundCampaign: FoundCampaign);
            campaignRoster.RosterPainter = OpenRosterPainter;
            string planet = campaignCreation.Atlas.Result.Systems[start.System].NameAt(CampaignCalendar.FirstDay(start.Month));
            campaignRoster.SetCampaignLocation(planet);
            campaignRoster.ConfigureCampaign(start);
            campaignCreation.Show(false);
            armyBuilder = campaignRoster;
            armyBuilder.Open(width, height, touch);
        }

        private string FoundCampaign(ArmyDraft roster)
        {
            try
            {
                var id = Guid.NewGuid();
                uint seed = BitConverter.ToUInt32(id.ToByteArray(), 0);
                var state = campaignCreation.Service.Create(campaignStart, roster, id, seed == 0 ? 1u : seed, campaignStore);
                ResumeCampaign(state, campaignCreation.Atlas);
                return null;
            }
            catch (Exception error) when (ArmyLibrary.FileError(error)) { return error.Message; }
        }

        private void ResumeCampaign(CampaignState state, Task<StrategicAtlas> atlas)
        {
            CloseCampaignSetup(returnToMenu: false);
            OpenStrategicMap(state, atlas);
        }

        private void CloseCampaignSetup(bool returnToMenu)
        {
            // Hide the abandoned draft before the atlas captures covered canvas children.
            if (campaignRoster != null && armyBuilder == campaignRoster) armyBuilder = null;
            campaignRoster?.DisposeCampaignRoster();
            campaignRoster = null;
            campaignCreation?.Dispose();
            campaignCreation = null;
            if (returnToMenu) OpenMainMenu();
        }
    }
}
