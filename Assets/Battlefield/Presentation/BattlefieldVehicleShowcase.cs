using System;
using System.Collections.Generic;
using System.Linq;

namespace AlphaStrike.Battlefield
{
    public sealed partial class BattlefieldView
    {
        internal void ShowVehicleShowcase()
        {
            ShowMap(MapSize.Large, 0, scenario: BattlefieldFixture.VehicleShowcase);
            UnityEngine.Debug.Log($"Vehicle and infantry showcase: {units.Visuals.Count} playable displays, " +
                $"{editedBoard.features.Length} placed scenario props.");
        }

        internal static MapDocument VehicleShowcaseMap()
        {
            var document = MapDocument.Blank(MapSize.Large);
            document.name = "Vehicle and infantry model showcase";
            var catalog = RazgrizTerrainCatalog.Load();
            var props = UnityEngine.Resources.Load<RazgrizTerrainCatalog>(RazgrizTerrainCatalog.VehiclePropsPath);
            if (props == null) return document;
            document.features = props.assets.OrderByDescending(asset => asset.hexCount).ThenBy(asset => asset.id, StringComparer.Ordinal)
                .Select((entry, index) =>
                {
                    var anchor = Hex.FromOffset(4 + 3 * index, 4);
                    if (!catalog.TryPlace(entry, anchor, 0, out _, out var cells) || !cells.All(document.Contains))
                        throw new InvalidOperationException($"Invalid showcase footprint: {entry.id}.");
                    return new MapFeature { label = entry.name, asset = entry.id, cells = cells.Select(document.Index).ToArray() };
                }).ToArray();
            return document;
        }

        internal IReadOnlyList<UnitDefinition> VehicleShowcaseLineup() => BuildVehicleShowcase(unitCatalog);

        internal static IReadOnlyList<UnitDefinition> BuildVehicleShowcase(LocalUnitDatabase database)
        {
            var representatives = new Dictionary<string, UnitDefinition>(StringComparer.Ordinal);
            if (database != null)
                foreach (var card in database.Query(new UnitCatalogQuery { PlayableOnly = true, ApplyCutoff = false }))
                {
                    if (card.UnitClass is not ("CombatVehicle" or "SupportVehicle" or "Vtol" or "ConventionalInfantry")) continue;
                    string asset = MechGameplayVisuals.AssetIdFor(card.Id, card.Chassis, card.Size ?? 1, null, false);
                    if (asset != null && !representatives.ContainsKey(asset) &&
                        database.TryCreateDefinition(card.Id, 4, out var definition, out _, applyCutoff: false))
                        representatives.Add(asset, definition);
                }

            return MechPaintCatalog.Load().Where(entry => entry.spanMm > 0 && entry.motive is not ("" or "p" or "a"))
                .Select(entry => representatives.GetValueOrDefault(entry.assetId) ??
                    ShowcaseProfile(entry)).ToArray();
        }

        private static UnitDefinition ShowcaseProfile(MechPaintCatalog.Entry entry)
        {
            var motive = entry.motive switch
            {
                "t" => GroundMotive.Tracked, "w" => GroundMotive.Wheeled, "h" => GroundMotive.Hover,
                "v" => GroundMotive.Vtol, "m" => GroundMotive.Motorized, _ => GroundMotive.Foot
            };
            // Mechanized and airlift formation art can be inspected with the supported vehicle
            // motive in this fixture. Their imported infantry cards retain their current locks.
            var kind = motive switch
            {
                GroundMotive.Foot or GroundMotive.Motorized => UnitKind.ConventionalInfantry,
                GroundMotive.Vtol => UnitKind.Vtol,
                _ => UnitKind.SupportVehicle
            };
            var profile = new UnitProfile("Display fixture", kind, true, 10, 4, 1, 1,
                "1", "0", "0", 0, 2, 1, motive: motive);
            return new UnitDefinition("showcase:" + entry.chassisId, entry.chassis, 8, profile,
                jumpMove: entry.motive == "j" ? 8 : 0).WithVisual(entry.assetId, null);
        }
    }
}
