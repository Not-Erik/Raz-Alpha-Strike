using System;
using System.IO;
using System.Linq;
using UnityEngine;
using UnityEngine.UI;

namespace AlphaStrike.Battlefield
{
    internal sealed partial class ArmyBuilderView
    {
        private readonly Button generationButton;
        private readonly Func<OptionalBattleRules> generationRules;
        private bool useProcedural;
        private MapGenerationSettings generation = new(7301);

        private void PickGeneration()
        {
            Pick("Map generation", new[]
            {
                ("mode", useProcedural ? "Source · Procedural" : "Source · Existing"),
                ("preview", "Preview procedural map"),
                ("seed", $"Map seed · {generation.Seed}"),
                ("biome", $"Biome · {generation.Biome}"),
                ("transition", "Transition · " + (generation.Transition?.ToString() ?? "None")),
                ("elevation", $"Elevation · {generation.Elevation}%"),
                ("vegetation", $"Vegetation · {generation.Vegetation}%"),
                ("water", $"Water · {generation.Water}%"),
                ("roughness", $"Roughness · {generation.Roughness}%"),
                ("roads", $"Roads · {generation.Roads}%"),
                ("urban", $"Urban density · {generation.Urban}%"),
                ("clustering", $"Clustering · {generation.Clustering}%")
            }, null, key =>
            {
                switch (key)
                {
                    case "mode": useProcedural = !useProcedural; RefreshMapCaption(); RecordArmy(); return;
                    case "preview": PreviewGeneration(); return;
                    case "seed":
                        EditGroupText("Map seed", generation.Seed.ToString(), value =>
                        {
                            if (!int.TryParse(value, out int seed)) throw new InvalidDataException("Enter any signed 32-bit seed.");
                            Change(seed: seed);
                        });
                        return;
                    case "biome":
                    case "transition":
                        var names = Enum.GetNames(typeof(MapBiome)).Select(name => (name, name));
                        Pick(key == "biome" ? "Primary biome" : "Transition biome",
                            key == "biome" ? names : new[] { ("None", "None") }.Concat(names),
                            key == "biome" ? generation.Biome.ToString() : generation.Transition?.ToString() ?? "None",
                            value =>
                            {
                                if (key == "biome") Change(biome: Enum.Parse<MapBiome>(value));
                                else Change(transition: value == "None" ? null : Enum.Parse<MapBiome>(value), updateTransition: true);
                            });
                        return;
                    case "elevation": EditNumber("Elevation", generation.Elevation, 0, 100, value => Change(elevation: value)); return;
                    case "vegetation": EditNumber("Vegetation", generation.Vegetation, 0, 100, value => Change(vegetation: value)); return;
                    case "water": EditNumber("Water", generation.Water, 0, 100, value => Change(water: value)); return;
                    case "roughness": EditNumber("Roughness", generation.Roughness, 0, 100, value => Change(roughness: value)); return;
                    case "roads": EditNumber("Roads", generation.Roads, 0, 100, value => Change(roads: value)); return;
                    case "urban": EditNumber("Urban density", generation.Urban, 0, 100, value => Change(urban: value)); return;
                    case "clustering": EditNumber("Clustering", generation.Clustering, 0, 100, value => Change(clustering: value)); return;
                }
            });
        }

        private void Change(int? seed = null, MapBiome? biome = null, MapBiome? transition = null, bool updateTransition = false,
            int? elevation = null, int? vegetation = null, int? water = null, int? roughness = null,
            int? roads = null, int? urban = null, int? clustering = null)
        {
            generation = new MapGenerationSettings(seed ?? generation.Seed, biome ?? generation.Biome,
                updateTransition ? transition : generation.Transition, elevation ?? generation.Elevation,
                vegetation ?? generation.Vegetation, water ?? generation.Water, roughness ?? generation.Roughness,
                roads ?? generation.Roads, urban ?? generation.Urban, clustering ?? generation.Clustering);
            RefreshMapCaption();
            RecordArmy();
        }

        private void RefreshMapCaption()
        {
            Caption(generationButton, playtestMap != null ? playtestMap.name : useProcedural ? $"Procedural · {generation.Seed}" :
                battleMode == TacticalMode.Legacy ? "Map generation" : "Map · Mission terrain");
        }

        private void PreviewGeneration()
        {
            ShowHint(null);
            ClosePopup();
            popup = Panel(root, "Procedural map preview", new Color(0, 0, 0, .67f));
            HudWidgets.Fill(popup);
            float w = Mathf.Min(790, width - 28), h = Mathf.Min(535, height - 24);
            var card = Panel(popup, "Generated terrain", HudWidgets.Graphite);
            HudWidgets.Place(card, (width - w) / 2, (height - h) / 2, w, h);
            var title = HudWidgets.Label(card, "Generated map title", "", 20);
            HudWidgets.Place(title.rectTransform, 12, 5, w - 24, 33);
            var display = new GameObject("Generated map image", typeof(RectTransform), typeof(RawImage), typeof(MapPreviewImage));
            display.transform.SetParent(card, false);
            var image = display.GetComponent<RawImage>();
            image.raycastTarget = false;
            var previewImage = display.GetComponent<MapPreviewImage>();
            var status = HudWidgets.Label(card, "Generated map status", "", 16);
            HudWidgets.Place(status.rectTransform, 12, h - 93, w - 24, 38);
            var apply = HudWidgets.Button(card, "Use generated map", "Use map", () =>
            {
                useProcedural = true;
                RefreshMapCaption();
                RecordArmy();
                ClosePopup();
            }, HudWidgets.Amber);
            var reroll = HudWidgets.Button(card, "Regenerate map", "Regenerate", () =>
            {
                Change(seed: unchecked(generation.Seed + 1));
                Draw();
            });
            var close = HudWidgets.Button(card, "Close generated map preview", "Return", ClosePopup);
            Put(reroll, 12, h - 46, 124, touch);
            Put(close, w - 214, h - 46, 95, touch);
            Put(apply, w - 114, h - 46, 102, touch);
            Draw();

            void Draw()
            {
                var mission = SelectedMission();
                var allied = drafts[0].Slots.Where(slot => slot.Definition != null).ToArray();
                var enemy = drafts[1].Slots.Where(slot => slot.Definition != null).ToArray();
                var size = ArmyBattleSetup.ResolveSize(drafts[0], Math.Max(allied.Length, enemy.Length));
                title.text = $"{generation.Biome} · {size} · Seed {generation.Seed}";
                var valid = ProceduralMapGenerator.TryGenerate(size, generation, mission, out var candidate, out string issue,
                    allied.Select(slot => slot.Definition).ToArray(), enemy.Select(slot => slot.Definition).ToArray(),
                    Array.FindIndex(allied, slot => slot.Officer == ArmyOfficer.Commander),
                    Array.FindIndex(enemy, slot => slot.Officer == ArmyOfficer.Commander), generationRules());
                apply.interactable = valid;
                if (!valid)
                {
                    image.enabled = false;
                    status.text = issue;
                    return;
                }
                var board = candidate.Create(mission, null, out var sites, generationRules());
                float aspect = previewImage.Draw(image, board, mission, sites, allied.Length, enemy.Length);
                float pictureHeight = Mathf.Min(h - 144, (w - 24) / aspect);
                float pictureWidth = pictureHeight * aspect;
                HudWidgets.Place(image.rectTransform, (w - pictureWidth) / 2, 42, pictureWidth, pictureHeight);
                image.enabled = true;
                status.text = $"{board.Width} × {board.Height}  ·  {candidate.RoadPorts.Count} road hexes  ·  " +
                    $"{board.Bridges.Count} bridges  ·  {board.Buildings.Count} buildings" +
                    (candidate.Attempt == 0 ? "" : $"  ·  Attempt {candidate.Attempt + 1}") +
                    "  ·  Force edges tinted  ·  Public sites gold";
            }
        }
    }
}
