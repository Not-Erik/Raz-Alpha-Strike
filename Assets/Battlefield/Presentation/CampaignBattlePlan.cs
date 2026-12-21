using System;
using System.Collections.Generic;
using System.Linq;

namespace AlphaStrike.Battlefield
{
    internal sealed class CampaignBattlePlan
    {
        internal ArmyBattleSetup Setup;
        internal CampaignUnit[] Roster;
        internal string Site, Conditions;
        internal MissionPlacement[] Placement;
        internal IReadOnlyList<string> Warnings;
        internal int Relocated;

        internal static CampaignBattlePlan Create(CampaignState state, CampaignContract contract, ContractTrack track,
            LocalUnitDatabase units, StrategicAtlas atlas, CampaignPersonnel personnel,
            ArmyBuilderView.RuleState rules, int edge = 0, BattlefieldSupport strike = BattlefieldSupport.LightStrike, int terrainChoice = 0)
        {
            if (track.Deployment == null || state.LocationSystemId != contract.Offer.System ||
                !atlas.Systems.TryGetValue(contract.Offer.System, out var system))
                throw new InvalidOperationException("Prepare the signed track roster at the contract site.");
            rules = new ArmyBuilderView.RuleState(rules.Attack ?? AttackMethod.Standard, rules.Ammo ?? true, rules.Pilots ?? true,
                rules.Support ?? true, rules.Environment ?? true, rules.Fire ?? true, rules.Options ?? OptionalBattleRules.All);
            var roster = track.Deployment.Select(id => state.Units.First(unit => unit.Id == id)).ToArray();
            var profiles = new UnitDefinition[roster.Length];
            var pilots = new BattlePilot[roster.Length];
            var workshop = CampaignWorkshop.Read(state);
            for (int i = 0; i < roster.Length; i++)
            {
                if (personnel.PrepareTrackPilot(state, roster[i].Id, out var definition, out pilots[i]) is string issue)
                    throw new InvalidOperationException(issue);
                var damage = CampaignWorkshop.Unit(state, workshop, roster[i]);
                var condition = damage.Tactical ?? new CampaignUnitCondition { Armor = damage.Armor, Structure = damage.Structure,
                    Engine = damage.Engine, FireControl = damage.FireControl, Movement = damage.Movement, Weapon = damage.Weapon, Motive = damage.Motive };
                profiles[i] = definition.WithCampaignCondition(condition);
            }
            if (track.CommandRoll == 12)
            {
                int target = Enumerable.Range(0, profiles.Length).Where(index => profiles[index].Profile.TracksCritical(CriticalKind.Weapon))
                    .OrderByDescending(index => profiles[index].PrintedWeaponDamage(WeaponRange.Medium).Points +
                        profiles[index].PrintedWeaponDamage(WeaponRange.Long).Points)
                    .ThenBy(index => profiles[index].Profile.Skill).DefaultIfEmpty(-1).First();
                if (target >= 0)
                {
                    var condition = profiles[target].CampaignCondition.Value;
                    condition.Weapon++;
                    profiles[target] = profiles[target].WithCampaignCondition(condition);
                }
            }
            int commander = Array.FindIndex(roster, unit => unit.PilotId == state.CommanderId);
            var activeCommand = personnel.TrackCommand(state, pilots.Select(pilot => pilot.Id));
            var allied = new ArmyBattleForce(profiles, pilots, commander, Array.Empty<int>(),
                activeCommand.HasValue && rules.Pilots.Value && rules.Options.Value.HasFlag(OptionalBattleRules.SpecialCommand)
                    ? new[] { activeCommand.Value } : Array.Empty<CommandAbility>(),
                track.Bsp, new int[SupportRules.Count], Array.Empty<ForceGroup>(), new Guid?[profiles.Length]);
            allied.CampaignEdge = personnel.EdgeForTrack(state, pilots.Select(pilot => pilot.Id));
            allied.CampaignModifiers = new CampaignBattleModifiers
            {
                ExposedInWoods = track.CommandRoll == 5, OpposingCriticalReroll = track.CommandRoll == 7,
                OpposingInitiativeReroll = track.NextInitiativeReroll > 0, OpposingInitiativeBonus = track.OpposingInitiativeBonus
            };

            var mission = MissionTemplates.Create(track.Mission, track.Attacker ? Team.Allied : Team.Enemy, (ForceScale)track.Scale, track.Seed);
            var limits = ForceScaleDefinition.For((ForceScale)track.Scale).Value;
            var (enemy, starts) = Opposition(units, state, contract, track, mission, limits);
            if (edge != 0 && track.CommandRoll != 6) throw new InvalidOperationException("The track has no home edge choice.");
            if (edge is < -1 or > 1) throw new ArgumentOutOfRangeException(nameof(edge));
            if (edge != 0 || starts.Count > 0)
            {
                var layout = new ScenarioLayout(Array.Empty<ScenarioZone>(), starts, ScenarioVictory.Template, false,
                    alliedHome: edge == 0 ? null : Shift(mission.Home(Team.Allied), edge));
                mission = new MissionDefinition(mission.Kind, mission.Attacker, mission.Scale, mission.TurnLimit, mission.Objectives, track.Seed, layout);
            }
            if (track.CommandRoll == 13 && rules.Support.Value && mission.AllowsSupport(Team.Allied, strike))
            {
                allied.CampaignStrike = strike;
                allied.CampaignStrikeCount = track.BonusStrikeSelections;
            }

            var planet = new StrategicPlanetaryProfile(system, CampaignCalendar.FirstDay(state.Month));
            var biomes = planet.RecommendedBiomes().Select(Biome).Where(value => value.HasValue)
                .Select(value => value.Value).Distinct().ToArray();
            var primary = biomes.Length == 0 ? MapBiome.Grassland : biomes[(track.Seed & int.MaxValue) % biomes.Length];
            MapBiome? transition = biomes.Length > 1 ? biomes.First(value => value != primary) : null;
            var weather = Weather(planet);
            ProceduralBoard generated = null;
            string problem = null;
            var size = limits.DefaultMap;
            MissionPlacement[] placements = null;
            IReadOnlyList<string> warnings = null;
            int relocated = 0;
            for (int attempt = 0; attempt < 4; attempt++)
            {
                var recipe = new MapGenerationSettings(unchecked(track.Seed + attempt * 127), primary, transition,
                    water: planet.Water is double wet ? Math.Clamp((int)Math.Round(wet), 0, 100) : 55);
                if (!ProceduralMapGenerator.TryGenerate(size, recipe, mission, out generated, out problem,
                    allied.Units, enemy.Units, allied.Commander, enemy.Commander, rules.Options.Value)) continue;
                var board = generated.Create(mission, weather.Create(rules.Environment.Value, rules.Fire.Value), out var sites, rules.Options.Value);
                var plan = new List<MissionPlacement>();
                problem = MissionPreparation.Plan(board, mission, sites, allied.Units, enemy.Units, allied.Commander, enemy.Commander, plan);
                if (problem != null) continue;
                if (track.CommandRoll == 1 && terrainChoice > 0 && track.TerrainShift >= 2)
                {
                    var original = MapDocument.Capture(board, generated.RoadPorts);
                    var reserved = sites.SelectMany(site => Enum.GetValues(typeof(HexDirection)).Cast<HexDirection>()
                        .Select(direction => site.Hex.Neighbor(direction)).Append(site.Hex)).Concat(plan.Select(entry => entry.Hex));
                    var changed = Relocate(original, reserved, track.TerrainPieces, track.TerrainShift,
                        unchecked(track.Seed + terrainChoice * 101), out int count);
                    if (count > 0)
                    {
                        var candidateRecipe = generated.WithSurfaceChanges(Enumerable.Range(0, changed.cells.Length)
                            .Where(index => !string.Equals(changed.cells[index].terrain, original.cells[index].terrain, StringComparison.Ordinal))
                            .Select(index => (changed.HexAt(index), changed.cells[index].Tile)));
                        var candidate = candidateRecipe.Create(mission, weather.Create(rules.Environment.Value, rules.Fire.Value),
                            out var newSites, rules.Options.Value);
                        var newPlan = new List<MissionPlacement>();
                        if (newSites.Select(site => (site.Id, site.Hex)).SequenceEqual(sites.Select(site => (site.Id, site.Hex))) &&
                            MissionPreparation.Plan(candidate, mission, newSites, allied.Units, enemy.Units, allied.Commander, enemy.Commander, newPlan) == null &&
                            MissionPreparation.TimingWarnings(candidate, mission, newSites, newPlan).Count <=
                            MissionPreparation.TimingWarnings(board, mission, sites, plan).Count)
                        {
                            (generated, relocated, board, sites, plan) = (candidateRecipe, count, candidate, newSites, newPlan);
                        }
                    }
                }
                warnings = MissionPreparation.TimingWarnings(board, mission, sites, plan);
                placements = plan.ToArray();
                break;
            }
            if (placements == null) throw new InvalidOperationException(problem ?? "No legal campaign battlefield was found.");
            var setup = new ArmyBattleSetup(allied, enemy, mission, size,
                new ArmyAutomation(ArmyPlayback.Manual, AiDifficulty.Normal, AiDifficulty.Normal, (uint)track.Seed, 1, false, true))
            {
                Mode = TacticalMode.Skirmish, Generated = generated, Rules = rules, CampaignWeather = weather
            };
            return new CampaignBattlePlan
            {
                Setup = setup, Roster = roster, Site = system.NameAt(planet.Date), Placement = placements, Warnings = warnings, Relocated = relocated,
                Conditions = $"{primary} · {weather.Gravity:0.##} g · {weather.Atmosphere} atmosphere · {weather.Temperature}"
            };
        }

        internal static MapDocument Relocate(MapDocument original, IEnumerable<Hex> reserved, int pieces, int inches, int seed, out int moved)
        {
            var adjusted = original.Copy();
            var blocked = new HashSet<int>(reserved.Where(original.Contains).Select(original.Index));
            foreach (var feature in original.features)
                blocked.UnionWith(feature.cells.Concat(feature.approaches).Concat(feature.entrances));
            var random = new Random(seed);
            var candidates = Enumerable.Range(0, original.cells.Length).Where(index => !blocked.Contains(index))
                .OrderBy(_ => random.Next()).ToArray();
            moved = 0;
            foreach (int source in candidates)
            {
                if (moved >= pieces || inches < 2) break;
                var piece = adjusted.cells[source];
                if (blocked.Contains(source) || piece.road || piece.roadPorts != 0 || piece.fieldwork ||
                    !(piece.terrain.Contains("woods", StringComparison.Ordinal) || piece.terrain.Contains("jungle", StringComparison.Ordinal) || piece.terrain == "rough")) continue;
                var from = adjusted.HexAt(source);
                int target = candidates.Where(index => !blocked.Contains(index) && adjusted.cells[index] is var cell &&
                    cell.terrain == "clear" && !cell.road && cell.roadPorts == 0 && !cell.fieldwork && cell.elevation == piece.elevation &&
                    from.Distance(adjusted.HexAt(index)) <= inches / 2).DefaultIfEmpty(-1).First();
                if (target < 0) continue;
                (adjusted.cells[source], adjusted.cells[target]) = (adjusted.cells[target], piece);
                blocked.Add(source);
                blocked.Add(target);
                moved++;
            }
            return adjusted;
        }

        private static HomeEdge Shift(HomeEdge home, int direction)
        {
            var clockwise = new[] { HomeEdge.LowRow, HomeEdge.HighColumn, HomeEdge.HighRow, HomeEdge.LowColumn };
            return clockwise[(Array.IndexOf(clockwise, home) + direction + 4) % 4];
        }

        private static (ArmyBattleForce Force, List<(Team, int, ScenarioUnitStart)> Starts) Opposition(LocalUnitDatabase units,
            CampaignState state, CampaignContract contract, ContractTrack track, MissionDefinition mission, ForceScaleDefinition limits)
        {
            int year = state.Month / 100;
            var available = units.Query(new UnitCatalogQuery { Year = year, FactionId = contract.Offer.Enemy,
                ApplyCutoff = false, PlayableOnly = true }).OrderBy(row => row.Id, StringComparer.Ordinal);
            var pool = new List<ForceRosterGenerator.Entry>();
            foreach (var row in available)
            {
                if (!units.TryCreateDefinition(row.Id, 4, out var profile, out _, applyCutoff: false)) continue;
                if (track.Mission == MissionKind.Pursuit && mission.Defender == Team.Enemy &&
                    Math.Max(profile.GroundMove, profile.JumpMove) > 16) continue;
                pool.Add(new ForceRosterGenerator.Entry(profile, 30));
            }
            var random = new Random(track.Seed ^ 0x4E1261);
            var purpose = mission.Attacker == Team.Enemy ? ForcePurpose.Raider : ForcePurpose.Garrison;
            ForceRosterGenerator.Result selected = null;
            for (int count = track.Scale * 4; count > 0; count--)
            {
                var candidate = ForceRosterGenerator.Generate(pool, count, limits.CapacityHalfUnits, limits.TrackPv, 4,
                    purpose, ForceExperience.Regular, ForceComposition.Random, default, random);
                if (candidate == null) continue;
                if (selected == null || selected.Pv < candidate.Pv) selected = candidate;
                if (candidate.Pv * 3 >= limits.TrackPv * 2) break;
            }
            if (selected == null || selected.Pv * 3 < limits.TrackPv * 2)
                throw new InvalidOperationException("The verified enemy catalog cannot field this Track Scale and mission.");
            var roster = selected.Units.Select(item => item.Definition).ToList();
            var reserves = new List<(Team, int, ScenarioUnitStart)>();
            for (int i = 0; i < track.OpposingInfantry; i++)
            {
                if (!units.TryCreateDefinition(LocalUnitDatabase.GenericInfantryId, 4, out var profile, out _, applyCutoff: false))
                    throw new InvalidOperationException("The prescribed rifle infantry profile is unavailable.");
                reserves.Add((Team.Enemy, roster.Count, new ScenarioUnitStart(turn: 2, freeEntry: true)));
                roster.Add(profile);
            }
            if (track.OpposingGroundSupportPv > 0)
            {
                var support = pool.Where(row => row.Definition.Profile.IsVehicle && !row.Definition.Profile.IsVtol ||
                    row.Definition.Profile.IsInfantry).ToArray();
                var extra = ForceRosterGenerator.Generate(support, track.Scale, track.Scale * 2, track.OpposingGroundSupportPv, 4,
                    ForcePurpose.Standard, ForceExperience.Regular, ForceComposition.Random, default, random);
                if (extra == null) throw new InvalidOperationException("The historical opposition has no legal ground-support reserve.");
                roster.AddRange(extra.Units.Select(row => row.Definition));
            }
            var pilots = roster.Select((unit, slot) => new BattlePilot(CampaignEconomy.LotId(state.Id, track.Month, track.Id + "/opposition/" + slot),
                "Opposition " + (slot + 1), "", unit.Profile.Skill, Array.Empty<AbilityTag>())).ToArray();
            return (new ArmyBattleForce(roster.ToArray(), pilots, 0, Array.Empty<int>(), Array.Empty<CommandAbility>(),
                limits.AvailableBsp(selected.Pv), new int[SupportRules.Count], Array.Empty<ForceGroup>(), new Guid?[roster.Count]), reserves);
        }

        private static MapBiome? Biome(string value) => value?.Trim().ToUpperInvariant() switch
        {
            "TEMPERATE" or "GRASSLAND" or "SAVANNAH" => MapBiome.Grassland,
            "FOREST" or "WOODED" => MapBiome.Forest, "TROPICAL" or "JUNGLE" => MapBiome.Jungle,
            "DESERT" or "BADLAND" or "BADLANDS" => MapBiome.Desert, "MOUNTAIN" or "MOUNTAINS" => MapBiome.Mountain,
            "ARCTIC" or "TUNDRA" => MapBiome.Arctic, "WETLAND" or "WETLANDS" => MapBiome.Wetlands,
            "VOLCANIC" => MapBiome.Volcanic, "URBAN" => MapBiome.Urban,
            "INDUSTRIAL" => MapBiome.Industrial, "BARREN" => MapBiome.Barren, _ => null
        };

        internal static CampaignWeather Weather(StrategicPlanetaryProfile planet) => new(
            planet.Temperature switch { < -15 => BattlefieldTemperature.Cold, > 35 => BattlefieldTemperature.Hot, _ => BattlefieldTemperature.Normal },
            planet.Atmosphere?.ToUpperInvariant() switch
            {
                "THIN" => BattlefieldAtmosphere.Thin, "THICK" => BattlefieldAtmosphere.Thick,
                "VERY_THICK" or "VERY THICK" => BattlefieldAtmosphere.VeryThick, _ => BattlefieldAtmosphere.Standard
            },
            planet.Gravity is > 0 and <= 100 ? (decimal)planet.Gravity.Value : 1);
    }
}
