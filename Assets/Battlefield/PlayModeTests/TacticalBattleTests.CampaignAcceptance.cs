using System;
using System.Collections;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using NUnit.Framework;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using UnityEngine.UI;
using Object = UnityEngine.Object;

namespace AlphaStrike.Battlefield
{
    public sealed partial class TacticalBattleTests
    {
        // The optional local data sources are read-only. All campaign and battle writes use test storage.
        [UnityTest, Explicit("Requires the external atlas and unit database for the historical campaign matrix.")]
        public IEnumerator CampaignAcceptance()
        {
            string source = Environment.GetEnvironmentVariable("ALPHASTRIKE_TEST_ATLAS");
            string units = Environment.GetEnvironmentVariable("ALPHASTRIKE_PHASE8_TEST_CATALOG");
            Assert.That(File.Exists(source) && File.Exists(units), Is.True, "Set both acceptance catalog paths.");
            Assert.That(PlayerData.TestRoot, Is.Not.Null);
            var atlas = new StrategicAtlas(StrategicCatalogFile.Read(source));
            var catalog = LocalUnitDatabase.Load(units);
            var data = Task.FromResult(atlas);
            var store = new CampaignFileStore(Path.Combine(root, "Acceptance"));
            var creation = new CampaignCreation(catalog, atlas, new StrategicHistoryPolicy());
            foreach (int month in new[] { 302501, 303901, 305001, 306101 })
            {
                var options = creation.Territories(month, CampaignCareer.Military).ToArray();
                Assert.That(options.Any(option => option.Label.StartsWith("Clan ", StringComparison.Ordinal)), Is.EqualTo(month >= 305001));
                Assert.That(creation.Territories(month, CampaignCareer.Mercenary), Is.Not.Empty);
            }
            Assert.That(creation.DateBlock(306201), Is.Not.Null);
            foreach (int month in new[] { 302501, 305001, 306101 })
            foreach (var career in new[] { CampaignCareer.Mercenary, CampaignCareer.Military })
            {
                yield return SceneManager.LoadSceneAsync("Battlefield");
                yield return null;
                var view = Object.FindAnyObjectByType<BattlefieldView>();
                var hud = view.Hud;
                hud.ConfigureUnitBrowser(catalog);
                MainMenuTestNavigation.Open();
                hud.OpenCampaignSetup(store, data);
                hud.TickCampaignSetup(false);
                var company = GameObject.Find("Company name").GetComponent<TMP_InputField>();
                var first = company.text;
                Click("Random company name");
                Assert.That(company.text, Is.Not.EqualTo(first));
                company.text = "  ";
                Assert.That(Button("Choose campaign force").interactable, Is.False);
                string tag = $"Acceptance{month / 100}{career}";
                company.text = tag;
                GameObject.Find("Starting month").GetComponent<TMP_InputField>().text = $"{month / 100}-01";
                bool officer = career == CampaignCareer.Military;
                if (officer)
                {
                    Click("Career");
                    Pick("Military");
                    Click("Starting faction");
                    if (GameObject.Find("Filter options") is { } filter)
                        filter.GetComponent<TMP_InputField>().text = "Free Worlds League";
                    Pick("Free Worlds League");
                }
                Assert.That(Button("Starting faction").interactable, Is.EqualTo(officer));
                Assert.That(Button("Starting location").interactable, Is.EqualTo(!officer));
                CaptureCampaign(tag + "Creation", renderScale: 1.2f);
                Click("Choose campaign force");
                var start = Field<CampaignStart>(hud, "campaignStart");
                Assert.That(creation.Block(start), Is.Null);
                Assert.That(start.Month, Is.EqualTo(month));
                Assert.That(start.Faction, Is.EqualTo(officer ? start.Territory : "mul:34"));
                var builder = Field<ArmyBuilderView>(hud, "armyBuilder");
                var roster = Field<ArmyDraft[]>(builder, "drafts")[0];
                Click("BLUFOR quick random force");
                Assert.That(roster.TotalPv, Is.InRange(67, 100));
                Assert.That(roster.UsedCapacity, Is.LessThanOrEqualTo(8));
                Assert.That(roster.Slots.All(item => roster.SelectionBlock(item.VariantId) == null), Is.True);
                Click("Close Army Builder");
                Click("Choose campaign force");
                Assert.That(Field<CampaignStart>(hud, "campaignStart").System, Is.EqualTo(start.System));
                CaptureCampaign(tag + "Roster", builder, 1.2f);
                Assert.That(Button("Found campaign").interactable, Is.True);
                Click("Found campaign");
                var map = Field<StrategicMapView>(hud, "strategicMap");
                yield return WaitForMap(map);
                var state = Field<CampaignState>(map, "campaign");
                Assert.That(state.LocationSystemId, Is.EqualTo(start.System));
                Assert.That(state.AllegianceFactionId, Is.EqualTo(start.Faction));
                Assert.That(state.Pilots.All(pilot => pilot.AllegianceFactionId == state.AllegianceFactionId), Is.True);
                Assert.That(state.Pilots.All(pilot => officer || pilot.FactionBornId != "mul:34"), Is.True);
                var id = state.Id;
                LogAcceptance($"{tag} | {atlas.Systems[start.System].Name} | {start.Territory} | {roster.TotalPv} PV | seed {state.RandomState}");
                CaptureCampaign(tag + "Map", renderScale: 1.2f);
                var origin = atlas.Systems[start.System];
                var graph = Field<StrategicJumpGraph>(map, "graph");
                var neighbor = graph.Connections(origin.Id).Select(item => item.System)
                    .First(item => !item.Connector && item.Ownership(CampaignCalendar.FirstDay(month)).State != StrategicOwnership.Undiscovered);
                var finder = GameObject.Find("Find system").GetComponent<TMP_InputField>();
                finder.text = neighbor.NameAt(CampaignCalendar.FirstDay(month));
                Click("Strategic search result 1");
                Assert.That(map.PlayerSystemId, Is.EqualTo(start.System));
                Assert.That(store.Load(id).Revision, Is.EqualTo(state.Revision));
                Assert.That(Button("Review campaign travel").interactable, Is.EqualTo(!officer));
                CaptureCampaign(tag + "Destination", renderScale: 1.2f);
                if (!officer)
                {
                    Click("Review campaign travel");
                    CaptureCampaign(tag + "Travel", renderScale: 1.2f);
                    Click("Cancel");
                    Assert.That(store.Load(id).LocationSystemId, Is.EqualTo(start.System));
                }
                finder.text = origin.NameAt(CampaignCalendar.FirstDay(month));
                Click("Strategic search result 1");
                Click("Planetary details");
                CaptureCampaign(tag + "Details", renderScale: 1.2f);
                Click("Planetary details");

                GameObject.Find("Headquarters navigation").transform.Find("Units").GetComponent<Button>().onClick.Invoke();
                var search = GameObject.Find("Equipment search").GetComponent<TMP_InputField>();
                search.text = "unavailable chassis";
                Assert.That(GameObject.Find("Army unit card"), Is.Null);
                CaptureCampaign(tag + "Empty", renderScale: 1.2f);
                Click("Reset equipment filters");
                GameObject.Find("PV Max").GetComponent<TMP_InputField>().text = "0";
                Assert.That(GameObject.Find("Army unit card"), Is.Null);
                Click("Reset equipment filters");
                var condition = GameObject.Find("Unit condition icon").GetComponent<HudHint>();
                condition.OnPointerEnter(new PointerEventData(EventSystem.current));
                Assert.That(GameObject.Find("Equipment filter status").GetComponent<HudText>().text, Does.Contain("Condition"));
                condition.OnPointerExit(new PointerEventData(EventSystem.current));
                var hint = GameObject.Find("Deployment eligibility icon").GetComponent<HudHint>();
                hint.OnPointerEnter(new PointerEventData(EventSystem.current));
                Assert.That(GameObject.Find("Equipment filter status").GetComponent<HudText>().text, Is.EqualTo(hint.Explanation));
                CaptureCampaign(tag + "Units", renderScale: 1.2f);
                CaptureCampaign(tag + "UnitsLarge", renderScale: 1.95f);
                hint.OnPointerExit(new PointerEventData(EventSystem.current));
                if (!officer)
                {
                    var target = Object.FindObjectsByType<Button>().First(button => button.name == "Paint unit model" && button.interactable);
                    target.onClick.Invoke();
                    float painterLimit = Time.realtimeSinceStartup + 20;
                    while (GameObject.Find("Apply to unit") == null && Time.realtimeSinceStartup < painterLimit) yield return null;
                    var painter = Object.FindAnyObjectByType<MechCelPreview>().Painting;
                    Click("Whole");
                    painter.SetColor(new Color32(40, 172, 190, 255));
                    painter.Apply();
                    Click("Apply to unit");
                    var painted = store.Load(id).Units.Single(unit => unit.PaintSchemeId != null);
                    Assert.That(painted.PaintAssetId, Is.Not.Null);
                    Click("Return to Units");
                    while (Field<bool>(view, "painterOpen") && Time.realtimeSinceStartup < painterLimit) yield return null;
                    Assert.That(Field<bool>(view, "painterOpen"), Is.False);
                    CaptureCampaign(tag + "Paint", renderScale: 1f);
                }
                Click("Close campaign units");
                Click("Personnel");
                CaptureCampaign(tag + "Personnel", renderScale: 1.95f);
                Click("Category VTOL");
                Assert.That(GameObject.Find("Edit campaign pilot identity"), Is.Null);
                CaptureCampaign(tag + "EmptyCrew", renderScale: 1.2f);
                Click("Category All");
                Click("Recruit personnel");
                CaptureCampaign(tag + "Recruit", renderScale: 1.2f);
                Click("Close campaign personnel");
                Click("Market");
                if (officer)
                {
                    Assert.That(Button("Market sell").interactable, Is.False);
                    Click("Roll monthly requisition");
                    Click("Confirm transaction");
                    Assert.That(CampaignEconomy.Read(store.Load(id)).RequisitionMonth, Is.EqualTo(month));
                    CaptureCampaign(tag + "Requisition", renderScale: 1.2f);
                    Click("Requisition equipment");
                }
                else
                {
                    CaptureCampaign(tag + "Market", renderScale: 1.95f);
                    Click("Buy equipment");
                }
                Click("Confirm transaction");
                var bought = store.Load(id);
                var purchased = bought.Units.Single(unit => !unit.PilotId.HasValue);
                if (!officer)
                {
                    Click("Market sell");
                    Assert.That(catalog.TryCreateDefinition(purchased.VariantId, 4, out var acquired, out _), Is.True);
                    GameObject.Find("Equipment search").GetComponent<TMP_InputField>().text = acquired.DisplayName;
                    var card = Object.FindObjectsByType<HudText>().First(label => label.name == "Unit designation" && label.text == acquired.DisplayName &&
                        !label.transform.parent.parent.Find("Unit card body").Find("Edit card pilot").gameObject.activeSelf);
                    card.transform.parent.parent.Find("Unit card body").GetComponent<Button>().onClick.Invoke();
                    CaptureCampaign(tag + "Sale", renderScale: 1.2f);
                    Click("Sell equipment");
                    Click("Confirm transaction");
                    Assert.That(store.Load(id).Units.Length, Is.EqualTo(state.Units.Length));
                }
                Click("Close campaign economy");
                Click("Finances");
                if (!officer)
                {
                    Click("Loans");
                    GameObject.Find("Request loan amount").GetComponent<TMP_InputField>().text = "1000001";
                    CaptureCampaign(tag + "Loans", renderScale: 1.95f);
                    Click("Request loan");
                    Click("Confirm transaction");
                    Click("Return to finances");
                }
                Click("Maintenance breakdown");
                CaptureCampaign(tag + "Finances", renderScale: 1.95f);
                Click("Close campaign economy");
                Click("Factions");
                CaptureCampaign(tag + "Factions", renderScale: 1.95f);
                Click("Close campaign economy");
                Click("Contracts");
                if (officer)
                {
                    Click("Faction command · native catalog");
                    Click("Confirm contract transaction");
                }
                else
                {
                    var offers = CampaignContracts.Read(store.Load(id)).Offers;
                    Assert.That(offers, Is.Not.Empty);
                    Click("Select contract " + offers[0].Id);
                }
                CaptureCampaign(tag + "Board", renderScale: 1.95f);
                if (officer) Assert.That(GameObject.Find("Contract cards").GetComponentsInChildren<HudText>()
                    .Any(label => label.text.Contains("Free Worlds League")), Is.True);
                SelectRoster(state);
                Click(officer ? "Review orders" : "Review contract acceptance");
                CaptureCampaign(tag + "Signing", renderScale: 1f);
                Click("Confirm contract transaction");
                var signed = CampaignContracts.Current(store.Load(id));
                Assert.That(signed, Is.Not.Null);
                LogAcceptance($"{tag} | {signed.Offer.Focus} | {signed.Offer.Employer} vs {signed.Offer.Enemy} | {atlas.Systems[signed.Offer.System].Name}");
                if (signed.Offer.System != start.System)
                {
                    Click("Review transportation to work site");
                    CaptureCampaign(tag + "Fare", renderScale: 1.2f);
                    Click("Confirm contract transaction");
                    Assert.That(store.Load(id).Travel.HasValue || store.Load(id).LocationSystemId == signed.Offer.System, Is.True);
                }
                for (int i = 0; i < 8; i++)
                {
                    var saved = store.Load(id);
                    var agreement = CampaignContracts.Current(saved);
                    if (agreement == null) break;
                    if (!saved.Travel.HasValue && agreement.StartMonth == 0)
                    {
                        Click("Open first contract month");
                        Click("Confirm contract transaction");
                        continue;
                    }
                    if (CampaignContracts.Next(agreement) != null) break;
                    Click("Close contracts");
                    Click("Finances");
                    var preview = Field<CampaignSession>(map, "campaignSession").PreviewAdvance();
                    Assert.That(preview.CanConfirm, Is.True, string.Join(" ", preview.Blockers));
                    Click("Preview Advance Month");
                    Click("Confirm transaction");
                    Assert.That(store.Load(id).Treasury, Is.EqualTo(preview.ProjectedBalance));
                    Click("Close campaign economy");
                    Click("Contracts");
                }
                var ledger = CampaignContracts.Read(store.Load(id));
                if (ledger.Active == null)
                {
                    // A peaceful garrison can finish before any mission is available.
                    var peaceful = ledger.Archive.Single(contract => contract.Offer.Id == signed.Offer.Id);
                    Assert.That(peaceful.Offer.Kind, Is.EqualTo(ContractKind.Garrison), tag);
                    Assert.That(peaceful.Outcome, Is.EqualTo(ContractOutcome.Success), tag);
                    Assert.That(peaceful.PaidMonths, Is.EqualTo(peaceful.Schedule.Length));
                    Assert.That(peaceful.Schedule.Sum(), Is.Zero);
                    Assert.That(peaceful.Tracks, Is.Empty);
                    LogAcceptance(tag + " | peaceful garrison completed");
                    yield return ReloadCampaign(hud, id, store.Load(id), data);
                    continue;
                }
                var next = CampaignContracts.Next(ledger.Active);
                Assert.That(next, Is.Not.Null);
                SelectRoster(state);
                Click("Review deployment");
                Click("Confirm contract transaction");
                Click("Prepare mission briefing");
                var plan = Field<CampaignBattlePlan>(Field<CampaignContractsView>(map, "contractsView"), "briefing");
                if (!officer && plan != null)
                {
                    var painted = store.Load(id).Units.Single(unit => unit.PaintSchemeId != null);
                    var model = plan.Setup.Force(Team.Allied).Units[Array.FindIndex(plan.Roster, item => item.Id == painted.Id)];
                    Assert.That(model.VisualPaint, Is.EqualTo(painted.PaintSchemeId));
                }
                CaptureCampaign(tag + "Briefing", renderScale: 1.2f);
                Assert.That(GameObject.Find("Auto-resolve track"), Is.Not.Null, string.Join(" | ",
                    GameObject.Find("Contract details").GetComponentsInChildren<HudText>().Select(label => label.text)));
                if (officer)
                {
                    Click("Deploy manually");
                    yield return null;
                    var workspace = Field<CampaignBattleWorkspace>(view, "campaignBattle");
                    Assert.That(workspace.HasCheckpoint, Is.True);
                    typeof(BattlefieldView).GetMethod("SaveAndReturnCampaign", System.Reflection.BindingFlags.NonPublic |
                        System.Reflection.BindingFlags.Instance).Invoke(view, null);
                    yield return WaitForMap(Field<StrategicMapView>(hud, "strategicMap"));
                    Click("Resume campaign battle");
                    yield return null;
                    Assert.That(Field<CampaignBattleWorkspace>(view, "campaignBattle").Track, Is.EqualTo(next.Id));
                    typeof(BattlefieldView).GetMethod("SaveAndReturnCampaign", System.Reflection.BindingFlags.NonPublic |
                        System.Reflection.BindingFlags.Instance).Invoke(view, null);
                    yield return WaitForMap(Field<StrategicMapView>(hud, "strategicMap"));
                    Click("Auto-resolve from checkpoint");
                }
                else Click("Auto-resolve track");
                float deadline = Time.realtimeSinceStartup + 90;
                while (Field<CampaignBattleWorkspace>(view, "campaignBattle") != null && Time.realtimeSinceStartup < deadline)
                {
                    if (GameObject.Find("Pass Edge") != null) Click("Pass Edge");
                    yield return null;
                }
                yield return WaitForMap(Field<StrategicMapView>(hud, "strategicMap"));
                Assert.That(GameObject.Find("Review campaign settlement"), Is.Not.Null, "No campaign result for " + next.Mission);
                CaptureCampaign(tag + "Result", renderScale: 1.2f);
                var before = store.Load(id);
                Click("Review campaign settlement");
                CaptureCampaign(tag + "Settlement", renderScale: 1.2f);
                Click("Confirm contract transaction");
                var ended = store.Load(id);
                var resolved = CampaignContracts.Current(ended).Tracks.Single(track => track.Id == next.Id);
                Assert.That(resolved.Outcome, Is.Not.EqualTo(TrackOutcome.Pending));
                Assert.That(ended.Revision, Is.EqualTo(before.Revision + 1));
                Assert.That(CampaignPersonnel.Read(ended).SettledTracks.Count(track => track == next.Id), Is.EqualTo(1));
                Assert.That(CampaignWorkshop.Read(ended).SettledTracks.Count(track => track == next.Id), Is.EqualTo(1));
                LogAcceptance($"{tag} | {next.Mission} | {resolved.Outcome} | {resolved.Vp}:{resolved.EnemyVp} VP | settlement {ended.Treasury - before.Treasury} C-Bills");
                Click("Close contracts");
                GameObject.Find("Headquarters navigation").transform.Find("Units").GetComponent<Button>().onClick.Invoke();
                var damage = CampaignWorkshop.Read(ended).Units.FirstOrDefault(item => item.Damage is > CampaignRepairLevel.Fit and < CampaignRepairLevel.Lost);
                if (damage != null)
                {
                    Assert.That(catalog.TryCreateDefinition(damage.Variant, 4, out var profile, out _), Is.True);
                    GameObject.Find("Equipment search").GetComponent<TMP_InputField>().text = profile.DisplayName;
                }
                var repair = Object.FindObjectsByType<Button>().FirstOrDefault(b => b.name.StartsWith("Repair · ", StringComparison.Ordinal));
                if (repair != null)
                {
                    repair.onClick.Invoke();
                    CaptureCampaign(tag + "Repair", renderScale: 1.2f);
                    if (Button("Confirm Workshop order").interactable) Click("Confirm Workshop order");
                    else Click("Cancel Workshop order");
                    ended = store.Load(id);
                }
                Click("Close campaign units");
                yield return ReloadCampaign(hud, id, ended, data);
            }
        }

        private static IEnumerator ReloadCampaign(PrototypeHud hud, Guid id, CampaignState ended, Task<StrategicAtlas> data)
        {
            Click("Campaign menu");
            Click("Return to main menu");
            hud.CampaignAtlasForSave = () => data;
            Click("Load Game");
            Click("Campaign Saves");
            Click("Load campaign " + id);
            hud.TickMainMenu();
            Assert.That(hud.HasOpenStrategicMap, Is.True);
            var reloadedMap = Field<StrategicMapView>(hud, "strategicMap");
            yield return WaitForMap(reloadedMap);
            var reloaded = Field<CampaignState>(reloadedMap, "campaign");
            Assert.That(reloaded.LocationSystemId, Is.EqualTo(ended.LocationSystemId));
            Assert.That(reloaded.Treasury, Is.EqualTo(ended.Treasury));
            Assert.That(reloaded.Units.Select(unit => unit.PaintSchemeId), Is.EqualTo(ended.Units.Select(unit => unit.PaintSchemeId)));
            Assert.That(reloaded.FactionReputation, Is.EqualTo(ended.FactionReputation));
            Click("Campaign menu");
            Click("Return to main menu");
            yield return null;
        }

        private static IEnumerator WaitForMap(StrategicMapView map)
        {
            Assert.That(map, Is.Not.Null);
            float deadline = Time.realtimeSinceStartup + 30;
            while (!map.BenchmarkReady && Time.realtimeSinceStartup < deadline) yield return null;
            Assert.That(map.BenchmarkReady, Is.True);
        }

        private static void SelectRoster(CampaignState state)
        {
            Click("Select Force");
            foreach (var unit in state.Units) Click("Select force unit " + unit.Id);
            Click("Return from force selection");
        }

        private static void LogAcceptance(string text)
        {
            var folder = Environment.GetEnvironmentVariable("ALPHASTRIKE_CAMPAIGN_CAPTURE");
            if (!string.IsNullOrEmpty(folder)) File.AppendAllText(Path.Combine(folder, "Acceptance_Runs.txt"), text + Environment.NewLine);
        }

        private static void InspectLabels(string directory, string name)
        {
            var clipped = GameObject.Find("Strategic Map")?.GetComponentsInChildren<HudText>() ?? Array.Empty<HudText>();
            var issues = clipped.Where(text => !string.IsNullOrWhiteSpace(text.text))
                .Where(text => text.GetComponentInParent<TMP_InputField>() == null && text.GetComponentInParent<CanvasGroup>()?.alpha != 0)
                .Where(text => text.name != "Army Armor value" && text.name != "Army Structure value")
                .Where(text => text.transform.parent.name != "Personnel row" || text.text.Contains(" · Assigned"))
                .Where(text =>
                {
                    text.ForceMeshUpdate();
                    return text.isTextOverflowing || text.textWrappingMode == TextWrappingModes.Normal && text.preferredHeight > text.rectTransform.rect.height + 5 ||
                        text.textWrappingMode == TextWrappingModes.NoWrap && text.preferredWidth > text.rectTransform.rect.width + 2;
                }).Select(text => $"{name} | {text.transform.parent.name} | {text.name} | {text.text.Replace("\n", " ")}");
            File.WriteAllLines(Path.Combine(directory, name + "_Labels.txt"), issues);
        }
    }
}
