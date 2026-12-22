using System;
using System.Collections.Generic;
using System.Linq;
using Newtonsoft.Json.Linq;
using UnityEngine;

namespace AlphaStrike.Battlefield
{
    public sealed partial class BattlefieldView
    {
        private LocalUnitDatabase databaseBaseline;

        private void OpenEmptyDatabaseCatalog()
        {
            databaseBaseline = LocalUnitDatabase.EmptyForEditor();
            unitCatalog = LoadDatabaseOverrides(databaseBaseline);
            hud.ConfigureUnitBrowser(unitCatalog);
        }

        private LocalUnitDatabase LoadDatabaseOverrides(LocalUnitDatabase baseline)
        {
            try
            {
                var data = DatabaseOverrides.Current.Data;
                SupplementalDatabase.Validate(data, RegisteredDatabaseEntries, baseline);
                return baseline.WithOverrides(data);
            }
            catch (Exception error) when (ArmyLibrary.FileError(error))
            {
                DatabaseOverrides.Current.PreserveUnusableFile();
                Debug.LogWarning($"Database overrides unavailable: {error.Message}");
                return baseline.WithOverrides(new DatabaseOverrides.Document());
            }
        }

        private void OpenDatabaseEditor() => OpenDatabaseEditor(null);

        private void OpenDatabaseEditor(Action returnToEditor)
        {
            if (animation.Busy || painterOpen) return;
            if (databaseBaseline == null) OpenEmptyDatabaseCatalog();
            hud.OpenDatabaseEditor(databaseBaseline, unitCatalog, RegisteredDatabaseEntries, () =>
            {
                historicalLineup = unrestrictedLineup = null;
                usingMechShowcase = false;
            }, returnToEditor);
        }

        private IEnumerable<(string Id, JObject Properties)> RegisteredDatabaseEntries(DatabaseOverrides.Kind kind)
        {
            switch (kind)
            {
                case DatabaseOverrides.Kind.Terrain:
                    foreach (var entry in terrains.Values)
                        yield return (entry.id, new JObject { ["name"] = entry.label, ["terrainId"] = entry.id, ["color"] = new JArray(entry.color) });
                    break;
                case DatabaseOverrides.Kind.Objects:
                    var catalog = RazgrizTerrainCatalog.Load();
                    var objects = new MapEditorAssets(Array.Empty<(string, string, Color)>(), catalog);
                    foreach (var asset in objects.For(EditorAssetTab.Objects))
                        yield return (asset.Id, new JObject { ["name"] = asset.Name, ["assetId"] = asset.Id });
                    break;
                case DatabaseOverrides.Kind.BattlefieldSupport:
                    foreach (BattlefieldSupport support in Enum.GetValues(typeof(BattlefieldSupport)))
                        yield return (support.ToString(), new JObject { ["name"] = SupportRules.Profile(support).Name, ["supportId"] = support.ToString() });
                    break;
                case DatabaseOverrides.Kind.ObjectiveAssets:
                    foreach (var name in SupplementalDatabase.SiteTypes)
                        yield return (SupplementalDatabase.SiteId(name), SupplementalDatabase.SiteProperties(name));
                    break;
            }
        }
    }

    internal sealed partial class PrototypeHud
    {
        private Action openDatabaseEditor;
        private Action<MechPaintingPanel.Access, string, string, string, Action<string>, Team?, float?> openPaintEditor;
        private DatabaseEditorView databaseEditor;
        private Action databaseReturn;
        internal bool HasOpenDatabaseEditor => databaseEditor?.IsOpen == true;

        internal void ConfigureDatabaseEditor(Action open, Action<MechPaintingPanel.Access, string, string, string, Action<string>, Team?, float?> paint) =>
            (openDatabaseEditor, openPaintEditor) = (open, paint);

        internal void OpenDatabaseEditor(LocalUnitDatabase baseline, LocalUnitDatabase catalog,
            Func<DatabaseOverrides.Kind, IEnumerable<(string Id, JObject Properties)>> registered, Action changed, Action returnToEditor)
        {
            SetDrawer(Drawer.None);
            databaseReturn = returnToEditor;
            databaseEditor ??= new DatabaseEditorView(canvasRect, baseline, catalog, DatabaseOverrides.Current,
                registered, changed, ReturnFromDatabase,
                asset => openPaintEditor?.Invoke(MechPaintingPanel.Access.Model, asset, null, null, null, null, null),
                (asset, saved, scheme, apply, height) => openPaintEditor?.Invoke(MechPaintingPanel.Access.Catalog, asset, saved, scheme, apply, null, height));
            databaseEditor.Open();
        }

        private void ReturnFromDatabase()
        {
            databaseEditor.Close();
            var resume = databaseReturn;
            databaseReturn = null;
            if (resume == null) OpenEditorsMenu();
            else resume();
        }

        internal void DatabaseBack() => databaseEditor.Back();

        internal void DatabasePainterReturned()
        {
            if (HasOpenDatabaseEditor) databaseEditor.PainterReturned();
            if (HasOpenArmyBuilder) armyBuilder.RefreshModelViews();
        }

        private void OpenRosterPainter(string asset, string savedPaint, string unitPaint, Action<string> apply, Team team, float height) =>
            openPaintEditor?.Invoke(MechPaintingPanel.Access.Player, asset, savedPaint, unitPaint, apply, team, height);
    }
}
