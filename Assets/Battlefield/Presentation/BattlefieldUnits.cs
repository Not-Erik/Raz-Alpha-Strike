using System.Collections.Generic;
using UnityEngine;

namespace AlphaStrike.Battlefield
{
    internal enum BattlefieldFixture { Regular, MixedGround, AirSupport, Ammunition, PilotAbilities, BattlefieldSupport, Storm, LowGravity, Urban, UrbanFire, RiverBridges, UrbanOverpass, Streets, StreetShowcase, WaterBridgeShowcase, UrbanBridgeShowcase, OptionalRules, SplitFire, UiReview, RulesFollowup, Reactions, Compliance, CatalogHistorical, CatalogUnrestricted, ConstructedArmy, StaticTerrainShowcase, AiOpen, AiUrban, AiMixed, AiBridges, AiCombatPriority, AiCombatMixed, AiHeatCooling, AiHeatFinishing, AiCombinedArms, AiAirlift, Mission }

    internal sealed class BattlefieldUnits
    {
        // Water colors the board before opaque unit models without writing depth.
        private const int OpaqueUnitQueue = (int)UnityEngine.Rendering.RenderQueue.Geometry + 10;
        private readonly UnitDefinition atlas = PrototypeUnitData.Load();
        private readonly Mesh[] atlasMeshes = new Mesh[4];
        private readonly Mesh baseMesh, proxyBox;
        private readonly Material allied, enemy, body, front, selection, targetRim;
        private readonly Material ghostAllied, ghostEnemy, ghostBody, ghostFront;
        private readonly List<UnitPiece> visuals = new();
        private readonly Dictionary<UnitState, MissionGroup> missionGroups = new();
        private GameObject root;
        private UnitRoster roster;
        private UnitPiece selected;
        private int pickingLayerForUnits;

        internal BattlefieldUnits(Mesh baseMesh, Shader shader)
        {
            this.baseMesh = baseMesh;
            var primitive = GameObject.CreatePrimitive(PrimitiveType.Cube);
            primitive.SetActive(false);
            proxyBox = primitive.GetComponent<MeshFilter>().sharedMesh;
            Object.Destroy(primitive);
            allied = Paint(shader, new Color32(0x30, 0x5B, 0x91, 255));
            enemy = Paint(shader, new Color32(0x80, 0x2E, 0x35, 255));
            // Serialized keyword retains the Lit emission variant in the player.
            body = new Material(Resources.Load<Material>("UnitBodyHeat")) { renderQueue = OpaqueUnitQueue };
            body.SetColor("_BaseColor", new Color32(0x8C, 0x96, 0x9F, 255));
            front = Paint(shader, new Color32(0xEB, 0xE9, 0xE4, 255));
            selection = Paint(shader, PrototypeHud.Amber);
            targetRim = Paint(shader, HudWidgets.Damage);
            ghostAllied = GhostMaterial(allied);
            ghostEnemy = GhostMaterial(enemy);
            ghostBody = GhostMaterial(body);
            ghostBody.SetColor("_EmissionColor", Color.black);
            ghostFront = GhostMaterial(front);
            for (int i = 0; i < atlasMeshes.Length; i++)
            {
                atlasMeshes[i] = Resources.Load<Mesh>($"Units/{atlas.Id}/LOD{i}");
                if (atlasMeshes[i] == null) { atlasMeshes = null; break; }
            }
        }

        internal BattleTurn Turn { get; private set; }
        internal UnitRoster Roster => roster;

        internal bool HasModels => atlasMeshes != null;
        internal UnitPiece Selected => selected;
        internal IReadOnlyList<UnitPiece> Visuals => visuals;
        internal MissionGroup? MissionGroupFor(UnitState unit) =>
            missionGroups.TryGetValue(unit, out var group) ? group : null;

        internal void Reset(Transform parent, BattlefieldMap map, float elevationStep, int benchmarkCount, int pickingLayer, int elevationTestStart,
            AttackMethod method = AttackMethod.Standard, BattlefieldFixture fixture = BattlefieldFixture.Regular,
            bool alternateAmmunition = true, bool pilotAbilities = true, bool battlefieldSupport = true, int bspBudget = 0, OptionalBattleRules optionalRules = OptionalBattleRules.All,
            IReadOnlyList<UnitDefinition> catalogLineup = null, ArmyBattleSetup army = null,
            IReadOnlyList<MissionSite> sites = null)
        {
            if (root != null)
            {
                root.SetActive(false);
                Object.Destroy(root);
            }
            root = new GameObject("Units");
            root.transform.SetParent(parent, false);
            pickingLayerForUnits = pickingLayer;
            roster = new UnitRoster(map);
            int bsp = fixture is BattlefieldFixture.BattlefieldSupport or BattlefieldFixture.UiReview ? bspBudget : 0;
            Turn = new BattleTurn(roster, 1u, sprintingEnabled: true, method: method,
                alternateAmmunition: alternateAmmunition, pilotAbilities: pilotAbilities,
                battlefieldSupport: battlefieldSupport, alliedBsp: army?.Force(Team.Allied).SupportBudget ?? bsp,
                enemyBsp: army?.Force(Team.Enemy).SupportBudget ?? bsp, optionalRules: optionalRules);
            visuals.Clear();
            missionGroups.Clear();
            selected = null;
            Turn.SetHomeEdges(HomeEdge.LowRow, HomeEdge.HighRow);

            if (army != null)
            {
                if (army.Mission == null)
                {
                    DeployArmy(army, Team.Allied, map, elevationStep);
                    DeployArmy(army, Team.Enemy, map, elevationStep);
                }
                else DeployMission(army, map, elevationStep, sites);
                if (fixture != BattlefieldFixture.Mission &&
                    !Turn.TryPreallocateSupport(army.Force(Team.Allied).Support, army.Force(Team.Enemy).Support))
                    throw new System.InvalidOperationException("The battle rejected the reserved support plan.");
                return;
            }

            if (catalogLineup != null)
            {
                for (int slot = 0; slot < catalogLineup.Count; slot++)
                    Place(5 + slot / 2, slot % 2 == 0 ? 7 : 10, 100 + slot, map, elevationStep,
                        slot % 2 == 0 ? HexDirection.North : HexDirection.South, catalogLineup[slot]);
                return;
            }

            if (fixture == BattlefieldFixture.AiOpen)
            {
                Place(5, 6, 0, map, elevationStep, HexDirection.North);
                Place(8, 7, 2, map, elevationStep, HexDirection.North, PrototypeUnitData.Load("PrototypeTracked"));
                Place(5, 12, 1, map, elevationStep, HexDirection.South);
                Place(8, 13, 3, map, elevationStep, HexDirection.South, PrototypeUnitData.Load("PrototypeHover"));
                return;
            }

            if (fixture is BattlefieldFixture.AiHeatCooling or BattlefieldFixture.AiHeatFinishing)
            {
                bool cooling = fixture == BattlefieldFixture.AiHeatCooling;
                var shooter = new UnitDefinition("heat-shooter", cooling ? "Heat-stressed Jumper" : "Finishing Mech", 10,
                    new UnitProfile("AI-OV", UnitKind.BattleMech, true, 0, 3, 2, 2, "2", "2", "1", 2, 5, 4),
                    jumpMove: cooling ? 10 : 0);
                Place(5, 9, 11, map, elevationStep, HexDirection.South, shooter, heat: HeatStage.Two,
                    initialReadout: (cooling ? 5 : 2, 4));
                if (cooling)
                {
                    var pressure = new UnitDefinition("heat-pressure", "Allied Heat Pressure", 8,
                        new UnitProfile("AI-HT", UnitKind.BattleMech, true, 0, 4, 2, 1, "2", "2", "1", 0, 5, 4,
                            new[] { new AbilityTag("HT1/1/0", "") }));
                    Place(5, 6, 10, map, elevationStep, HexDirection.North, pressure);
                    var damaged = new UnitDefinition("heat-retreat", "Damaged Retreat Mech", 10, shooter.Profile, jumpMove: 10);
                    var stopped = new UnitDefinition("heat-restart", "Shutdown Restart Mech", 10, shooter.Profile, jumpMove: 10);
                    Place(7, 10, 13, map, elevationStep, HexDirection.South, damaged, heat: HeatStage.Three, initialReadout: (0, 2));
                    Place(10, 12, 15, map, elevationStep, HexDirection.South, stopped, heat: HeatStage.Shutdown, initialReadout: (5, 4));
                    Place(8, 6, 14, map, elevationStep, HexDirection.North, PrototypeUnitData.Load("PrototypeTracked"));
                }
                else
                {
                    Place(5, 6, 10, map, elevationStep, HexDirection.North,
                        PrototypeUnitData.Load("PrototypeTracked"), initialReadout: (1, 3));
                    Place(8, 6, 12, map, elevationStep, HexDirection.North);
                    Place(9, 10, 13, map, elevationStep, HexDirection.South, shooter, initialReadout: (5, 4));
                }
                return;
            }

            if (fixture is BattlefieldFixture.AiCombatPriority or BattlefieldFixture.AiCombatMixed)
            {
                Place(5, 6, 10, map, elevationStep, HexDirection.North,
                    PrototypeUnitData.Load("PrototypeTracked"), initialReadout: (0, 1));
                Place(7, 6, 12, map, elevationStep, HexDirection.North);
                var meleeFixture = fixture == BattlefieldFixture.AiCombatMixed;
                var brawler = meleeFixture ? new UnitDefinition("ai-melee-test", "AI Melee Test", 10,
                    new UnitProfile("AI-MEL", UnitKind.BattleMech, true, 0, 2, 3, 2, "0", "0", "0", 0, 6, 3)) : null;
                Place(5, 10, 11, map, elevationStep, HexDirection.South, brawler);
                Place(7, 10, 13, map, elevationStep, HexDirection.South, PrototypeUnitData.Load("PrototypeTracked"));
                if (meleeFixture)
                {
                    Place(5, 9, 14, map, elevationStep, HexDirection.North, PrototypeUnitData.Load("PrototypeHover"));
                    Place(8, 6, 16, map, elevationStep, HexDirection.North, PrototypeUnitData.Load("PrototypeBattleArmor"));
                    Place(9, 11, 15, map, elevationStep, HexDirection.South, PrototypeUnitData.Load("PrototypeVtol"), altitude: 3);
                    Place(8, 10, 17, map, elevationStep, HexDirection.South, PrototypeUnitData.Load("PrototypeInfantry"));
                }
                return;
            }

            if (fixture == BattlefieldFixture.AiAirlift)
            {
                Place(8, 7, 0, map, elevationStep, HexDirection.NorthEast, PrototypeUnitData.Load("PrototypeTracked"));
                Place(7, 9, 2, map, elevationStep, HexDirection.NorthEast);
                Place(9, 11, 4, map, elevationStep, HexDirection.NorthEast, PrototypeUnitData.Load("PrototypeBattleArmor"));
                Place(19, 8, 1, map, elevationStep, HexDirection.SouthWest, PrototypeUnitData.Load("PrototypeVtolTransport"));
                Place(19, 9, 3, map, elevationStep, HexDirection.SouthWest, PrototypeUnitData.Load("PrototypeVtolPassenger"));
                Place(20, 8, 5, map, elevationStep, HexDirection.SouthWest, PrototypeUnitData.Load("PrototypeVtolBattleArmor"));
                Place(17, 6, 7, map, elevationStep, HexDirection.SouthWest, PrototypeUnitData.Load("PrototypeOmni"));
                Place(18, 11, 9, map, elevationStep, HexDirection.SouthWest, PrototypeUnitData.Load("PrototypeVtolSupport"), altitude: 3);
                return;
            }

            if (fixture == BattlefieldFixture.AiCombinedArms)
            {
                Place(2, 5, 0, map, elevationStep, HexDirection.NorthEast);
                Place(4, 9, 2, map, elevationStep, HexDirection.NorthEast, PrototypeUnitData.Load("PrototypeTracked"));
                Place(7, 13, 4, map, elevationStep, HexDirection.NorthEast, PrototypeUnitData.Load("PrototypeInfantry"));
                Place(6, 13, 6, map, elevationStep, HexDirection.NorthEast, PrototypeUnitData.Load("PrototypeBattleArmor"));
                Place(7, 8, 8, map, elevationStep, HexDirection.NorthEast, PrototypeUnitData.Load("PrototypeVtol"), altitude: 3);
                Place(10, 10, 10, map, elevationStep, HexDirection.NorthEast);
                Place(29, 6, 11, map, elevationStep, HexDirection.SouthWest, PrototypeUnitData.Load("PrototypeArrowIv"));
                Place(28, 8, 13, map, elevationStep, HexDirection.SouthWest, PrototypeUnitData.Load("PrototypeLongTom"));
                Place(12, 8, 15, map, elevationStep, HexDirection.SouthWest, PrototypeUnitData.Load("PrototypeArtilleryObserver"));
                var missile = new UnitProfile("AI-IF", UnitKind.CombatVehicle, true, 0, 3, 2, 1, "2", "3", "3", 0, 6, 4,
                    new[] { new AbilityTag("IF3", ""), new AbilityTag("LRM2/3/3", ""), new AbilityTag("ECM", "") }, motive: GroundMotive.Tracked);
                Place(15, 6, 17, map, elevationStep, HexDirection.SouthWest, new UnitDefinition("ai-if", "AI Missile and ECM Support", 8,
                    missile, munitions: SpecialMunitions.SemiGuided));
                Place(19, 13, 19, map, elevationStep, HexDirection.SouthWest, PrototypeUnitData.Load("PrototypeVtolTransport"));
                Place(19, 14, 21, map, elevationStep, HexDirection.SouthWest, PrototypeUnitData.Load("PrototypeVtolPassenger"));
                Place(20, 13, 23, map, elevationStep, HexDirection.SouthWest, PrototypeUnitData.Load("PrototypeVtolBattleArmor"));
                Place(12, 11, 25, map, elevationStep, HexDirection.SouthWest);
                return;
            }

            if (fixture == BattlefieldFixture.Compliance)
            {
                PlaceComplianceUnits(map, elevationStep);
                return;
            }

            if (fixture == BattlefieldFixture.Reactions)
            {
                var shooter = new UnitProfile("LRM-RX", UnitKind.BattleMech, true, 0, 2, 2, 2, "4", "3", "2", 1, 8, 5,
                    new[] { new AbilityTag("LRM3/3/2", ""), new AbilityTag("ART-AIS1", "") },
                    new[] { PilotRules.Tag("Lucky"), PilotRules.Tag("Weapon Specialist") });
                var defender = new UnitProfile("PNT-RX", UnitKind.BattleMech, true, 0, 2, 2, 1, "3", "2", "1", 0, 8, 5,
                    new[] { new AbilityTag("PNT2", "") }, new[] { PilotRules.Tag("Float Like a Butterfly (2)") });
                var escort = new UnitProfile("RAMS-RX", UnitKind.CombatVehicle, true, 0, 4, 2, 1, "2", "2", "1", 0, 6, 4,
                    new[] { new AbilityTag("RAMS", "") }, motive: GroundMotive.Tracked);
                Place(6, 7, 70, map, elevationStep, HexDirection.North, new UnitDefinition("missile-reaction", "Reaction Missile Mech", 10, shooter,
                    munitions: SpecialMunitions.SemiGuided));
                Place(6, 12, 71, map, elevationStep, HexDirection.South, new UnitDefinition("pnt-reaction", "Point Defense Test Mech", 8, defender));
                Place(7, 12, 73, map, elevationStep, HexDirection.SouthWest, new UnitDefinition("rams-reaction", "RAMS Test Escort", 10, escort));
                Place(5, 9, 72, map, elevationStep, HexDirection.NorthEast, PrototypeUnitData.Load("PrototypeArtilleryObserver"));
                return;
            }

            if (fixture == BattlefieldFixture.RulesFollowup)
            {
                var vehicle = new UnitProfile("ROAD-TST", UnitKind.CombatVehicle, true, 0, 4, 2, 2,
                    "2", "2", "1", 0, 6, 4, motive: GroundMotive.Tracked);
                var swimmer = new UnitProfile("UMU-TST", UnitKind.BattleArmor, true, 0, 4, 1, 1,
                    "2", "1", "0", 0, 5, 3, new[] { new AbilityTag("UMU", "Submersible movement through water.") }, motive: GroundMotive.Foot);
                var mech = new UnitProfile("STL-TST", UnitKind.BattleMech, true, 0, 3, 2, 2,
                    "3", "3", "2", 2, 8, 5, new[] { new AbilityTag("STL", "Toggle this stealth system in End."),
                        new AbilityTag("AECM", ""), new AbilityTag("TSM", "") });
                Place(3, 4, 60, map, elevationStep, HexDirection.North, new UnitDefinition("road-test", "Pavement Test Tank", 8, vehicle));
                Place(7, 4, 62, map, elevationStep, HexDirection.NorthEast, new UnitDefinition("swim-test", "UMU Test Squad", 6, swimmer, swimMove: 8));
                Place(6, 9, 64, map, elevationStep, HexDirection.NorthEast, new UnitDefinition("stealth-test", "Stealth Heat Test Mech", 10, mech));
                Place(13, 9, 65, map, elevationStep, HexDirection.SouthWest);
                return;
            }

            if (fixture == BattlefieldFixture.OptionalRules)
            {
                Place(3, 7, 0, map, elevationStep, HexDirection.NorthEast);
                Place(26, 7, 1, map, elevationStep, HexDirection.NorthWest);
                Place(36, 8, 3, map, elevationStep, HexDirection.NorthWest);
                Place(29, 4, 4, map, elevationStep, HexDirection.NorthEast);
                Place(34, 5, 6, map, elevationStep, HexDirection.NorthEast);
                Place(4, 6, 2, map, elevationStep, definition: PrototypeUnitData.Load("PrototypeInfantry"));
                Place(6, 6, 5, map, elevationStep, definition: PrototypeUnitData.Load("PrototypeBattleArmor"));
                return;
            }

            if (fixture == BattlefieldFixture.SplitFire)
            {
                PlaceSplitFixture(map, elevationStep);
                return;
            }

            if (fixture == BattlefieldFixture.Ammunition)
            {
                PlaceAmmunitionFixtures(map, elevationStep);
                return;
            }
            if (fixture is BattlefieldFixture.PilotAbilities or BattlefieldFixture.BattlefieldSupport)
            {
                PlacePilotFixtures(map, elevationStep);
                return;
            }

            if (fixture is BattlefieldFixture.StreetShowcase or BattlefieldFixture.WaterBridgeShowcase or BattlefieldFixture.UrbanBridgeShowcase)
            {
                PlaceShowcaseUnits(map, elevationStep, fixture);
                return;
            }

            if (fixture == BattlefieldFixture.StaticTerrainShowcase)
            {
                Place(9, 7, 0, map, elevationStep, HexDirection.NorthEast);
                Place(16, 10, 2, map, elevationStep, HexDirection.NorthEast);
                Place(27, 7, 1, map, elevationStep, HexDirection.NorthWest);
                Place(38, 10, 3, map, elevationStep, HexDirection.NorthWest);
                return;
            }

            if (fixture is not (BattlefieldFixture.Regular or BattlefieldFixture.Streets))
            {
                var atlasStart = fixture switch
                {
                    BattlefieldFixture.RiverBridges => (11, 7),
                    BattlefieldFixture.UrbanOverpass => (6, 7),
                    _ => (5, 9)
                };
                Place(atlasStart.Item1, atlasStart.Item2, 0, map, elevationStep, HexDirection.NorthEast);
                bool urban = fixture is BattlefieldFixture.Urban or BattlefieldFixture.UrbanFire or BattlefieldFixture.UrbanOverpass;
                if (urban)
                    Place(5, 10, 64, map, elevationStep, definition: PrototypeUnitData.Load("PrototypeInfantry"));
                Place(5, 6, 2, map, elevationStep, HexDirection.SouthEast, PrototypeUnitData.Load("PrototypeIndustrial"));
                Place(5, 11, 4, map, elevationStep, HexDirection.SouthEast, PrototypeUnitData.Load("PrototypeTracked"));
                Place(10, 8, 3, map, elevationStep, HexDirection.NorthWest);
                Place(10, 7, 5, map, elevationStep, HexDirection.NorthWest, PrototypeUnitData.Load("PrototypeHover"));
                Place(10, 10, 7, map, elevationStep, HexDirection.NorthWest, PrototypeUnitData.Load("PrototypeWheeled"));
                Place(5, 4, 6, map, elevationStep, HexDirection.SouthEast, PrototypeUnitData.Load("PrototypeVtol"));
                if (fixture == BattlefieldFixture.AirSupport)
                    Place(29, 15, 9, map, elevationStep, HexDirection.SouthWest, PrototypeUnitData.Load("PrototypeVtolArtillery"), altitude: 3);
                else
                    Place(10, 3, 9, map, elevationStep, HexDirection.SouthWest, PrototypeUnitData.Load("PrototypeVtolSupport"), altitude: 3);
                Place(9, 8, 8, map, elevationStep, definition: PrototypeUnitData.Load("PrototypeInfantry"));
                Place(9, 10, 11, map, elevationStep, definition: PrototypeUnitData.Load("PrototypeBattleArmor"));
                Place(urban ? 10 : 9, 9, 10, map, elevationStep, definition: PrototypeUnitData.Load("PrototypeTransport"));
                Place(10, 11, 13, map, elevationStep, definition: PrototypeUnitData.Load("PrototypeOmni"));
                Place(3, 3, 14, map, elevationStep, definition: PrototypeUnitData.Load("PrototypeVtolTransport"), altitude: 2);
                Place(3, 2, 16, map, elevationStep, definition: PrototypeUnitData.Load("PrototypeVtolPassenger"));
                Place(4, 3, 18, map, elevationStep, definition: PrototypeUnitData.Load("PrototypeVtolBattleArmor"));
                Place(4, 13, 20, map, elevationStep, HexDirection.NorthEast, PrototypeUnitData.Load("PrototypeLongTom"));
                Place(5, 15, 22, map, elevationStep, HexDirection.NorthEast, PrototypeUnitData.Load("PrototypeArrowIv"));
                Place(24, 12, 24, map, elevationStep, HexDirection.NorthEast, PrototypeUnitData.Load("PrototypeArtilleryObserver"));
                Place(urban ? 15 : 16, 12, 15, map, elevationStep, HexDirection.SouthWest, PrototypeUnitData.Load("PrototypeArtilleryTarget"));
                Place(17, 13, 17, map, elevationStep, HexDirection.SouthWest, PrototypeUnitData.Load("PrototypeArtilleryTarget"));
                Place(27, 12, 19, map, elevationStep, HexDirection.SouthWest, PrototypeUnitData.Load("PrototypeArtilleryTarget"));
                if (fixture == BattlefieldFixture.UiReview)
                {
                    var profile = new UnitProfile("UI-REAR", UnitKind.BattleMech, true, 0, 2, 3, 1, "4", "3", "2", 2, 8, 5,
                        new[] { new AbilityTag("REAR1/1/1", ""), new AbilityTag("AC2/2/1", "") },
                        new[] { PilotRules.Tag("Human TRO") });
                    Place(17, 12, 60, map, elevationStep, HexDirection.North,
                        new UnitDefinition("hud-review", "HUD Review Test Mech", 12, profile), pilotName: "Review");
                    var amphibious = new UnitProfile("UI-AMP", UnitKind.CombatVehicle, true, 0, 4, 2, 2,
                        "2", "2", "1", 0, 5, 3, new[] { new AbilityTag("AMP", "Crosses water at surface elevation.") },
                        motive: GroundMotive.Tracked);
                    Place(5, 5, 62, map, elevationStep, HexDirection.NorthEast,
                        new UnitDefinition("hud-amphibious", "Amphibious Test Vehicle", 12, amphibious));
                }
                return;
            }

            if (benchmarkCount == 0)
            {
                int alliedColumn = elevationTestStart == 0 ? map.Width / 2 - 2 : 9 + elevationTestStart;
                Place(alliedColumn, 7, 0, map, elevationStep);
                Place(map.Width / 2 + 2, 9, 3, map, elevationStep);
                if (map.Width == (int)MapSize.Small)
                {
                    Place(14, 8, 2, map, elevationStep, HexDirection.NorthWest);
                    Place(14, 7, 5, map, elevationStep, HexDirection.SouthWest);
                }
                return;
            }

            for (int i = 0; i < benchmarkCount; i++)
            {
                // Keep the camera and distribution fixed across all benchmark runs.
                Place(4 + 2 * (i % 20), 2 + 3 * (i / 20), i, map, elevationStep);
            }
        }

        private void PlaceComplianceUnits(BattlefieldMap map, float step)
        {
            UnitDefinition Mech(string model, string label, int move, int jump = 0, AbilityTag[] sua = null, AbilityTag[] spa = null) =>
                new(model, label, move, new UnitProfile(model, UnitKind.BattleMech, true, 0, 3, 2, 2,
                    "3", "2", "1", 1, 5, 4, sua, spa), jumpMove: jump);
            var tank = new UnitDefinition("SKID-TST", "Traction Test", 10,
                new UnitProfile("SKID-TST", UnitKind.CombatVehicle, true, 0, 4, 2, 2, "2", "2", "1", 0, 6, 4,
                    motive: GroundMotive.Tracked));
            var infantry = new UnitDefinition("MOR-TST", "Morale Test Infantry", 6,
                new UnitProfile("MOR-TST", UnitKind.ConventionalInfantry, true, 0, 4, 1, 1, "1", "1", "0", 0, 2, 4));
            Place(4, 5, 90, map, step, HexDirection.South, Mech("RET-TST", "Crippled Retreat Test", 8),
                initialReadout: (0, 2));
            Place(8, 8, 92, map, step, HexDirection.NorthEast, Mech("CMD-TST", "Command and DFA Test", 10, 10,
                new[] { new AbilityTag("ENG", "Engineering woods clearance.") }));
            Place(11, 4, 94, map, step, HexDirection.North, tank);
            Place(9, 12, 91, map, step, HexDirection.South, Mech("CMD-OPF", "Opposing Commander", 10, spa: new[] { PilotRules.Tag("Tactical Genius") }));
            Place(10, 11, 93, map, step, HexDirection.South, infantry, initialReadout: (0, 4));
            Place(12, 10, 95, map, step, HexDirection.South, Mech("RAP-TST", "Rapids Test", 10));
            roster.TryGet(Hex.FromOffset(8, 8), out var commander);
            roster.TryGet(Hex.FromOffset(9, 12), out var opponent);
            Turn.ConfigureCommand(Team.Allied, commander, null, new[] { CommandAbility.Berserkers, CommandAbility.HighlanderBurial });
            Turn.ConfigureCommand(Team.Enemy, opponent, null, new[] { CommandAbility.SmallUnitActions, CommandAbility.FastWithdrawal });
        }

        private void PlaceShowcaseUnits(BattlefieldMap map, float step, BattlefieldFixture fixture)
        {
            switch (fixture)
            {
                case BattlefieldFixture.StreetShowcase:
                    Place(10, 7, 0, map, step, HexDirection.NorthEast);
                    Place(16, 7, 3, map, step, HexDirection.NorthWest);
                    break;
                case BattlefieldFixture.WaterBridgeShowcase:
                    Place(11, 5, 0, map, step, HexDirection.NorthEast);
                    Place(17, 5, 3, map, step, HexDirection.NorthWest);
                    Place(11, 9, 4, map, step, HexDirection.NorthEast, PrototypeUnitData.Load("PrototypeHover"));
                    Place(17, 10, 5, map, step, HexDirection.NorthWest, PrototypeUnitData.Load("PrototypeTracked"));
                    break;
                case BattlefieldFixture.UrbanBridgeShowcase:
                    Place(6, 7, 0, map, step, HexDirection.NorthEast);
                    Place(10, 7, 3, map, step, HexDirection.NorthWest);
                    Place(7, 8, 4, map, step, definition: PrototypeUnitData.Load("PrototypeBattleArmor"));
                    Place(8, 8, 8, map, step, HexDirection.South);
                    Place(15, 4, 6, map, step, HexDirection.NorthEast, PrototypeUnitData.Load("PrototypeTracked"));
                    Place(20, 6, 7, map, step, HexDirection.NorthWest, PrototypeUnitData.Load("PrototypeWheeled"));
                    break;
            }
        }

        private const int fixtureOverheat = 2;

        private void PlaceSplitFixture(BattlefieldMap map, float step)
        {
            var profile = new UnitProfile("MAR-TST-1", UnitKind.BattleMech, true, 0, 2, 3, 1,
                "4", "3", "2", 0, 8, 5, new[] { new AbilityTag("HT1/0/0", "") });
            var definition = new UnitDefinition("mar-test", "Split-fire Test Mech", 12, profile);
            Place(6, 8, 60, map, step, HexDirection.NorthEast, definition);
            Place(7, 9, 61, map, step, HexDirection.SouthWest, Target("MAR-NEAR"));
            Place(10, 10, 63, map, step, HexDirection.SouthWest, Target("MAR-MID"));
            Place(15, 12, 65, map, step, HexDirection.SouthWest, Target("MAR-LONG"));

            static UnitDefinition Target(string variant) => new UnitDefinition(variant, variant, 10,
                new UnitProfile(variant, UnitKind.CombatVehicle, true, 0, 4, 2, 1,
                    "2", "2", "1", 0, 8, 5, motive: GroundMotive.Tracked));
        }

        private void PlacePilotFixtures(BattlefieldMap map, float step)
        {
            void Pilot(int x, int y, int index, string name, string[] abilities, string[] specials = null,
                UnitKind kind = UnitKind.BattleMech, GroundMotive motive = GroundMotive.Mech, int skill = 3, int jump = 0)
            {
                var profile = new UnitProfile($"SPA-{index:00}", kind, true, 0, skill, 2, 2, "4", "4", "3", 1, 8, 5,
                    specials == null ? null : System.Array.ConvertAll(specials, code => new AbilityTag(code, "")),
                    System.Array.ConvertAll(abilities, PilotRules.Tag), motive);
                var definition = new UnitDefinition("spa-" + index, name + " Test", 10, profile, jumpMove: jump);
                Place(x, y, index, map, step, HexDirection.SouthEast, definition, pilotName: name);
            }

            Pilot(5, 10, 40, "Keel", new[] { "Human TRO", "Sniper" });
            Pilot(7, 10, 42, "Edge", new[] { "Melee Specialist", "Swordsman" }, new[] { "MEL" });
            Pilot(5, 7, 44, "Kite", new[] { "Jumping Jack", "Speed Demon" }, jump: 10);
            Pilot(5, 13, 46, "Flint", new[] { "Marksman", "Sandblaster" }, new[] { "AC2/2/1" });
            Pilot(6, 13, 48, "Lens", new[] { "Sharpshooter" });
            Pilot(5, 8, 50, "Moss", new[] { "Foot Cavalry" }, kind: UnitKind.ConventionalInfantry, motive: GroundMotive.Foot);
            Pilot(6, 15, 52, "Spanner", new[] { "Forward Observer", "Oblique Artilleryman" },
                new[] { "ART-LT", "TAG" }, kind: UnitKind.CombatVehicle, motive: GroundMotive.Tracked);
            Pilot(7, 13, 54, "Pike", new[] { "Range Master (Long)", "Multi-Tasker" });
            Pilot(4, 12, 56, "Vector", new[] { "Oblique Attacker" }, new[] { "IF2" });
            Pilot(8, 10, 55, "Aegis", new[] { "Dodge", "Hopper" });
            Pilot(10, 8, 57, "Lynx", new[] { "Melee Master", "Fist Fire" });
            Pilot(11, 11, 59, "Glade", new[] { "Maneuvering Ace", "Zweihander" });
            Pilot(12, 12, 61, "Crag", new[] { "Mountaineer", "Cluster Hitter" }, new[] { "LRM2/2/2" }, skill: 1);
            Pilot(13, 12, 63, "Orbit", new[] { "Natural Grace", "Range Master (Medium)" }, skill: 1);
            Place(18, 10, 65, map, step, HexDirection.NorthWest, PrototypeUnitData.Load("PrototypeArtilleryTarget"));
            Place(22, 10, 67, map, step, HexDirection.NorthWest, PrototypeUnitData.Load("PrototypeArtilleryTarget"));
        }

        private void PlaceAmmunitionFixtures(BattlefieldMap map, float step)
        {
            (SpecialMunitions Loadout, string Name, string Rating)[] launchers =
            {
                (SpecialMunitions.Precision, "Precision", "AC3/3/2"),
                (SpecialMunitions.ArmorPiercing, "Armor-piercing", "AC3/3/2"),
                (SpecialMunitions.AcFlak, "Flak", "AC3/3/2"),
                (SpecialMunitions.Flechette, "Flechette", "AC3/3/2"),
                (SpecialMunitions.HeatSeeker, "Heat-seeker", "LRM3/3/2"),
                (SpecialMunitions.Inferno, "Inferno", "SRM3/3"),
                (SpecialMunitions.SemiGuided, "Semi-guided", "LRM3/3/2"),
                (SpecialMunitions.DeadFire, "Dead-fire", "LRM3/3/2"),
                (SpecialMunitions.ListenKill, "Listen-kill", "LRM3/3/2"),
                (SpecialMunitions.TandemCharge, "Tandem-charge", "SRM3/3"),
                (SpecialMunitions.MagneticPulse, "Magnetic-pulse", "LRM3/3/2"),
                (SpecialMunitions.Tracer, "Tracer", "AC3/3/2"),
                (SpecialMunitions.Swarm, "Swarm", "LRM2/2/2"),
                (SpecialMunitions.SwarmI, "Swarm-I", "LRM2/2/2")
            };
            for (int i = 0; i < launchers.Length; i++)
            {
                var (loadout, name, rating) = launchers[i];
                var missile = rating.StartsWith("LRM", System.StringComparison.Ordinal);
                var complementary = missile ? new AbilityTag("SRM3/3", "") : new AbilityTag("IF2", "");
                var profile = new UnitProfile($"AMMO-{i + 1:00}", UnitKind.CombatVehicle, true, 0, 3, 2, 2,
                    "4", "4", "3", 0, 8, 5, new[] { new AbilityTag(rating, ""), complementary }, motive: GroundMotive.Tracked);
                var definition = new UnitDefinition($"ammo-{loadout}", $"{name} Test", 10, profile, munitions: loadout);
                bool swarm = loadout is SpecialMunitions.Swarm or SpecialMunitions.SwarmI;
                int column = swarm ? 5 : 7 - i % 2 * 2;
                Place(column, 2 + i, 40 + 2 * i, map, step, swarm ? HexDirection.NorthEast : HexDirection.SouthEast, definition);
            }

            var artillery = new[] { (ArtilleryAmmo.Cluster, "ART-AIS"), (ArtilleryAmmo.Copperhead, "ART-LT"), (ArtilleryAmmo.Flechette, "ART-LT"),
                (ArtilleryAmmo.Illumination, "ART-S") };
            for (int i = 0; i < artillery.Length; i++)
            {
                var (round, code) = artillery[i];
                var profile = new UnitProfile($"ART-{round}", UnitKind.CombatVehicle, true, 0, 2, 2, 1, "1", "0", "0",
                    0, 8, 4, new[] { new AbilityTag(code, "") }, motive: GroundMotive.Tracked);
                var definition = new UnitDefinition($"ammo-art-{round}", $"{round} Artillery Test", 8, profile, artilleryAmmunition: round);
                Place(6 + i, 14, 64 + 2 * i, map, step, HexDirection.NorthEast, definition);
            }

            Place(9, 12, 70, map, step, HexDirection.NorthEast, PrototypeUnitData.Load("PrototypeArtilleryObserver"));
            Place(10, 5, 71, map, step, HexDirection.NorthWest, PrototypeUnitData.Load("PrototypeVtolSupport"), altitude: 2);
            Place(10, 7, 73, map, step, HexDirection.NorthWest, heat: HeatStage.One);
            Place(10, 9, 75, map, step, HexDirection.NorthWest, PrototypeUnitData.Load("PrototypeInfantry"));
            Place(10, 11, 77, map, step, HexDirection.NorthWest, PrototypeUnitData.Load("PrototypeArtilleryTarget"));
            Place(11, 12, 79, map, step, HexDirection.NorthWest, PrototypeUnitData.Load("PrototypeArtilleryTarget"));
            Place(12, 13, 81, map, step, HexDirection.NorthWest, PrototypeUnitData.Load("PrototypeInfantry"));
            Place(27, 12, 83, map, step, HexDirection.NorthWest, PrototypeUnitData.Load("PrototypeArtilleryTarget"));
        }

        internal void RemoveDestroyed(UnitState state, PlaybackSpeed speed, Material ink)
        {
            for (int i = 0; i < visuals.Count; i++)
            {
                var piece = visuals[i];
                if (piece.State != state) continue;
                if (selected == piece) selected = null;
                visuals.RemoveAt(i);
                bool visible = piece.gameObject.activeSelf;
                piece.gameObject.SetActive(false);
                if (!visible || speed == PlaybackSpeed.Instant) Object.Destroy(piece.gameObject);
                else
                {
                    float rate = speed == PlaybackSpeed.Double ? 2 : speed == PlaybackSpeed.Quadruple ? 4 : 1;
                    var effect = new GameObject("Unit explosion");
                    effect.transform.SetParent(root.transform);
                    effect.transform.position = piece.FocusPoint + Vector3.up * 0.6f;
                    Burst(effect.transform, ink, new Color(1, 0.95f, 0.7f), 2, 0.13f, 1, 0.4f, rate);
                    Burst(effect.transform, ink, new Color(1, 0.28f, 0.05f), 16, 0.35f, 0.4f, 2.1f, rate);
                    Burst(effect.transform, ink, new Color(1, 0.72f, 0.18f), 24, 0.42f, 0.09f, 4.5f, rate);
                    Burst(effect.transform, ink, new Color(0.28f, 0.28f, 0.29f, 0.52f), 14, 0.75f, 0.46f, 1.3f, rate);
                    Object.Destroy(effect, 0.85f / rate);
                    Object.Destroy(piece.gameObject, 0.85f / rate);
                }
                return;
            }
        }

        private static void Burst(Transform parent, Material ink, Color color, int count, float life, float size, float speed, float rate)
        {
            var emitter = new GameObject("Explosion particles");
            emitter.transform.SetParent(parent, false);
            var particles = emitter.AddComponent<ParticleSystem>();
            particles.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            var main = particles.main;
            main.loop = false;
            main.playOnAwake = false;
            main.simulationSpeed = rate;
            main.startLifetime = life;
            main.startSize = new ParticleSystem.MinMaxCurve(size * 0.5f, size);
            main.startSpeed = new ParticleSystem.MinMaxCurve(speed * 0.3f, speed);
            main.startColor = color;
            var emission = particles.emission;
            emission.enabled = false;
            var shape = particles.shape;
            shape.shapeType = ParticleSystemShapeType.Sphere;
            shape.radius = 0.2f;
            var fade = particles.colorOverLifetime;
            fade.enabled = true;
            var gradient = new Gradient();
            gradient.SetKeys(new[] { new GradientColorKey(Color.white, 0), new GradientColorKey(Color.white, 1) },
                new[] { new GradientAlphaKey(1, 0), new GradientAlphaKey(0, 1) });
            fade.color = gradient;
            emitter.GetComponent<ParticleSystemRenderer>().sharedMaterial = ink;
            particles.Play();
            particles.Emit(count);
        }

        private void DeployArmy(ArmyBattleSetup army, Team side, BattlefieldMap map, float step)
        {
            var force = army.Force(side);
            var placed = new UnitState[force.Units.Count];
            for (int slot = 0; slot < force.Units.Count; slot++)
            {
                var (column, row) = ArmyBattleSetup.DeploymentHex(map, side, slot, force.Units.Count).ToOffset();
                placed[slot] = Place(column, row, 1000 + slot * 2 + (int)side, map, step,
                    side == Team.Allied ? HexDirection.North : HexDirection.South, force.Units[slot], battlePilot: force.Pilots[slot]);
            }

            if (force.Commander < 0) return;
            var deputies = new UnitState[force.Deputies.Count];
            for (int i = 0; i < deputies.Length; i++) deputies[i] = placed[force.Deputies[i]];
            if (!Turn.ConfigureCommand(side, placed[force.Commander], deputies, force.Commands))
                throw new System.InvalidOperationException("The battle rejected the force command assignment.");
        }

        private void DeployMission(ArmyBattleSetup army, BattlefieldMap map, float step, IReadOnlyList<MissionSite> sites)
        {
            var mission = Turn.ConfigureMission(army.Mission, sites);
            mission.Arrived += unit => CreatePiece(unit, 2000 + visuals.Count, map, step);
            foreach (var side in new[] { Team.Allied, Team.Enemy })
            {
                var force = army.Force(side);
                int commander = force.Commander;
                if (commander < 0)
                {
                    commander = 0;
                    for (int i = 1; i < force.Units.Count; i++)
                        if (force.Units[i].Profile.Skill < force.Units[commander].Profile.Skill) commander = i;
                }
                int ordinal = 0;
                var slots = new UnitState[force.Units.Count];
                for (int slot = 0; slot < force.Units.Count; slot++)
                {
                    var plan = army.Mission.Deployment(side, slot == commander ? -1 : ordinal++, force.Units.Count);
                    var facing = plan.Edge switch
                    {
                        HomeEdge.LowColumn => HexDirection.NorthEast, HomeEdge.HighColumn => HexDirection.SouthWest,
                        HomeEdge.LowRow => HexDirection.North, _ => HexDirection.South
                    };
                    if (plan.Turn > 0)
                    {
                        int arrivingSlot = slot;
                        mission.Queue(force.Units[slot], side, facing, force.Pilots[slot], plan, slot == commander,
                            unit => AssignGroup(arrivingSlot, unit));
                        continue;
                    }
                    foreach (var hex in MissionBattle.DeploymentCells(map, plan))
                    {
                        if (!roster.TryPlace(force.Units[slot], side, hex, facing, out var unit, pilot: force.Pilots[slot])) continue;
                        AssignGroup(slot, unit);
                        mission.RegisterStarting(unit, slot == commander);
                        CreatePiece(unit, 1000 + slot * 2 + (int)side, map, step);
                        break;
                    }
                    if (slots[slot] == null) throw new System.InvalidOperationException("No legal mission deployment space.");
                }
                mission.SetCommandAssignment(side, slots, commander, force.Deputies, force.Commands,
                    System.Linq.Enumerable.Sum(force.Units, unit => unit.Profile.Skill));

                void AssignGroup(int slot, UnitState unit)
                {
                    slots[slot] = unit;
                    if (force.Membership[slot] is not { } id) return;
                    foreach (var group in force.Groups)
                    {
                        if (group.Id != id) continue;
                        missionGroups[unit] = new MissionGroup(group.Id, group.Role);
                        break;
                    }
                }

            }
        }

        private UnitState Place(int column, int row, int index, BattlefieldMap map, float elevationStep, HexDirection? facing = null,
            UnitDefinition definition = null, int? altitude = null, HeatStage heat = HeatStage.Cool, string pilotName = null, (int Armor, int Structure)? initialReadout = null,
            BattlePilot battlePilot = null)
        {
            definition ??= atlas;
            var hex = Hex.FromOffset(column, row);
            Team team = index % 2 == 0 ? Team.Allied : Team.Enemy;
            string pilot = index switch { 0 => "Vale", 2 => "Reed", 3 => "Kestrel", 5 => "Quinn", _ => "Pilot" };
            UnitReadout? snapshot = heat == HeatStage.Cool ? null : new UnitReadout(definition.Profile, 4, 4, heat,
                maxArmor: 4, maxStructure: 4);
            if (initialReadout is { } initial)
                snapshot = new UnitReadout(definition.Profile, initial.Armor, initial.Structure, heat,
                    maxArmor: definition.Profile.Armor, maxStructure: definition.Profile.Structure);
            if (!roster.TryPlace(definition, team, hex, facing ?? (HexDirection)(index % 6),
                out var state, pilotName: definition.Profile.IsInfantry ? null : pilotName ?? pilot, overheatOverride: definition == atlas ? fixtureOverheat : null,
                durabilityOverride: definition == atlas ? (4, 4) : null, altitude: altitude, snapshot: snapshot, pilot: battlePilot))
                throw new System.InvalidOperationException($"Could not place test unit at {column},{row}.");
            CreatePiece(state, index, map, elevationStep);
            return state;
        }

        private void CreatePiece(UnitState state, int index, BattlefieldMap map, float elevationStep)
        {
            var definition = state.Definition;
            var hex = state.Position;
            var team = state.Team;
            var piece = new GameObject(index == 0 || index == 3 ? $"{team} Atlas" : $"{team} {definition.DisplayName} {index}").AddComponent<UnitPiece>();
            piece.gameObject.layer = pickingLayerForUnits;
            piece.transform.SetParent(root.transform, false);
            var (x, z) = hex.ToPlane();
            piece.transform.localPosition = new Vector3((float)x,
                (definition.Profile.IsVtol ? map[hex].Elevation : state.LevelOn(map[hex])) * elevationStep, (float)z);
            piece.Initialize(state, definition == atlas ? atlasMeshes : null, baseMesh, team == Team.Allied ? allied : enemy, body, front, selection, proxyBox: proxyBox);
            if (definition.Profile.IsVtol) piece.SetFlightHeight((state.Altitude ?? GroundMovement.Level(map[hex], definition.Profile)) * elevationStep);
            visuals.Add(piece);
        }

        internal void ShowVtolCrash(UnitState state, BattlefieldMap map, PlaybackSpeed speed, bool duringMovement)
        {
            var piece = Find(state);
            if (piece == null) return;
            var tile = map[state.Position];
            float height = GroundMovement.Level(tile, state.Definition.Profile) * BattlefieldView.ElevationStep;
            if (duringMovement && !state.IsDestroyed) return; // The locked route already includes the descent.
            if (state.IsDestroyed)
                piece.transform.localPosition = MovementOverlay.Position(map, state.Position, BattlefieldView.ElevationStep);
            piece.FallTo(height, state.IsDestroyed ? PlaybackSpeed.Instant : speed);
        }

        internal void ShowPassengerChange(UnitState state, BattlefieldMap map)
        {
            var piece = Find(state);
            if (piece == null) return;
            if (state.Carrier != null)
            {
                if (selected == piece) selected = null;
                piece.SetSelected(false);
                piece.gameObject.SetActive(false);
                return;
            }
            piece.transform.localPosition = MovementOverlay.Position(map, state.Position, BattlefieldView.ElevationStep, state.Definition.Profile);
            piece.Face(state.Facing);
            piece.gameObject.SetActive(true);
            Physics.SyncTransforms();
        }

        internal void SetHeatPlayback(PlaybackSpeed speed)
        {
            foreach (var piece in visuals) piece.HeatPlayback = speed;
        }

        internal UnitPiece Find(UnitState state)
        {
            foreach (var piece in visuals)
                if (piece.State == state) return piece;
            return null;
        }

        internal void Select(UnitPiece unit)
        {
            if (!roster.Select(unit != null ? unit.State : null)) return;
            if (selected != null) selected.SetSelected(false);
            selected = unit;
            if (selected != null) selected.SetSelected(true);
        }

        internal void MarkTarget(UnitPiece piece, bool marked)
        {
            if (piece != null) piece.SetTargeted(marked ? targetRim : null);
        }

        internal string MovementReason(MovementMode mode) => roster.MovementReason(selected != null ? selected.State : null, mode);
        internal MovementPlan BeginMovement(MovementMode mode, bool verticalOnly) => roster.BeginMovement(selected?.State, mode, verticalOnly);

        internal UnitPiece CreateGhost(Transform parent, UnitState unit)
        {
            var ghost = new GameObject("Destination preview").AddComponent<UnitPiece>();
            ghost.transform.SetParent(parent, false);
            ghost.Initialize(unit, unit.Definition == atlas ? atlasMeshes : null, baseMesh, unit.Team == Team.Allied ? ghostAllied : ghostEnemy, ghostBody, ghostFront, selection, ghost: true, proxyBox: proxyBox);
            return ghost;
        }

        internal void Dispose()
        {
            foreach (var material in new[] { allied, enemy, body, front, selection, targetRim, ghostAllied, ghostEnemy, ghostBody, ghostFront })
                Object.Destroy(material);
        }

        private static Material GhostMaterial(Material source)
        {
            var material = new Material(source) { renderQueue = (int)UnityEngine.Rendering.RenderQueue.Transparent + 2 };
            Color color = source.GetColor("_BaseColor");
            color.a = 0.5f;
            material.SetColor("_BaseColor", color);
            material.SetOverrideTag("RenderType", "Transparent");
            material.SetFloat("_Surface", 1);
            material.SetInt("_SrcBlend", (int)UnityEngine.Rendering.BlendMode.SrcAlpha);
            material.SetInt("_DstBlend", (int)UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha);
            material.SetInt("_ZWrite", 0);
            material.DisableKeyword("_ALPHAPREMULTIPLY_ON");
            material.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
            material.SetShaderPassEnabled("ShadowCaster", false);
            return material;
        }

        private static Material Paint(Shader shader, Color color)
        {
            var material = new Material(shader) { enableInstancing = true, renderQueue = OpaqueUnitQueue };
            material.SetColor("_BaseColor", color);
            material.SetFloat("_Smoothness", 0.15f);
            return material;
        }
    }
}
