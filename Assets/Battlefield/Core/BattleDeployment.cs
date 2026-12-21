using System;
using System.Collections.Generic;
using System.Linq;

namespace AlphaStrike.Battlefield
{
    public sealed class SimulationForce
    {
        public IReadOnlyList<UnitDefinition> Units { get; }
        public IReadOnlyList<BattlePilot> Pilots { get; }
        public IReadOnlyList<int> Deputies { get; }
        public IReadOnlyList<CommandAbility> Commands { get; }
        public IReadOnlyList<int> Support { get; }
        public IReadOnlyList<MissionGroup?> Groups { get; }
        public int Commander { get; }
        public int SupportBudget { get; }
        public CampaignBattleModifiers CampaignModifiers { get; }
        public BattlefieldSupport? CampaignStrike { get; }
        public int CampaignStrikeCount { get; }
        public CampaignEdgeTrack CampaignEdge { get; }

        public SimulationForce(IReadOnlyList<UnitDefinition> units, IReadOnlyList<BattlePilot> pilots = null,
            int commander = -1, IReadOnlyList<int> deputies = null, IReadOnlyList<CommandAbility> commands = null,
            int supportBudget = 0, IReadOnlyList<int> support = null, IReadOnlyList<MissionGroup?> groups = null,
            CampaignBattleModifiers campaign = default, BattlefieldSupport? campaignStrike = null, int campaignStrikeCount = 0,
            CampaignEdgeTrack campaignEdge = null)
        {
            Units = units ?? throw new ArgumentNullException(nameof(units));
            Pilots = pilots ?? new BattlePilot[units.Count];
            Commander = commander;
            Deputies = deputies ?? Array.Empty<int>();
            Commands = commands ?? Array.Empty<CommandAbility>();
            SupportBudget = supportBudget;
            (CampaignModifiers, CampaignStrike, CampaignStrikeCount) = (campaign, campaignStrike, campaignStrikeCount);
            CampaignEdge = campaignEdge;
            Support = support ?? new int[SupportRules.Count];
            Groups = groups ?? new MissionGroup?[units.Count];
            if (units.Count == 0 || Pilots.Count != units.Count || Groups.Count != units.Count ||
                commander < -1 || commander >= units.Count) throw new ArgumentException("Invalid force slots.");
        }
    }

    public static class BattleDeployment
    {
        public const int DeploymentRows = 4;

        public static Hex DeploymentHex(BattlefieldMap map, Team side, int slot, int count)
        {
            int rank = slot / map.Width;
            int width = Math.Min(map.Width, count - rank * map.Width);
            int column = (map.Width - width) / 2 + slot % map.Width;
            int row = side == Team.Allied ? DeploymentRows - 1 - rank : map.Height - DeploymentRows + rank;
            return Hex.FromOffset(column, row);
        }

        public static void Install(BattleTurn turn, SimulationForce allied, SimulationForce enemy,
            MissionDefinition mission = null, IReadOnlyList<MissionSite> sites = null,
            Action<UnitState, int> placed = null, Action<UnitState, MissionGroup> grouped = null,
            bool reserveSupport = true)
        {
            turn.InstallCampaignModifiers(allied.CampaignModifiers);
            turn.InstallCampaignEdge(allied.CampaignEdge);
            var roster = turn.Roster;
            var map = roster.Map;
            turn.SetHomeEdges(HomeEdge.LowRow, HomeEdge.HighRow);
            var objectiveBattle = mission == null ? null : turn.ConfigureMission(mission, sites);
            Deploy(allied, Team.Allied);
            Deploy(enemy, Team.Enemy);
            if (reserveSupport && turn.BattlefieldSupportEnabled && !turn.TryPreallocateSupport(allied.Support, enemy.Support))
                throw new InvalidOperationException("The battle rejected the reserved support plan.");
            if (allied.CampaignStrike.HasValue && allied.CampaignStrikeCount > 0)
                turn.GrantCampaignStrike(allied.CampaignStrike.Value, allied.CampaignStrikeCount);

            void Deploy(SimulationForce force, Team side)
            {
                int commander = force.Commander;
                if (commander < 0 && mission != null)
                {
                    commander = 0;
                    for (int i = 1; i < force.Units.Count; i++)
                        if (force.Units[i].Profile.Skill < force.Units[commander].Profile.Skill) commander = i;
                }
                int ordinal = 0;
                var slots = new UnitState[force.Units.Count];
                for (int i = 0; i < force.Units.Count; i++)
                {
                    int slot = i;
                    if (mission == null)
                    {
                        Place(DeploymentHex(map, side, slot, slots.Length), side == Team.Allied ? HexDirection.North : HexDirection.South);
                    }
                    else
                    {
                        var plan = mission.Deployment(side, slot == commander ? -1 : ordinal++, force.Units.Count);
                        var start = mission.Layout?.Start(side, slot) ?? default;
                        if (mission.Layout != null) plan = mission.Layout.Deployment(start, plan);
                        var facing = start.Facing ?? MissionBoard.EntryFacing(plan.Edge);
                        var cells = start.FreeEntry ? MissionPreparation.FreeEntryCells(map) : MissionBoard.DeploymentCells(map, mission, side, plan, sites);
                        if (mission.Layout != null) cells = mission.Layout.Candidates(side, plan, start, cells);
                        var readout = start.Readout(force.Units[slot]);
                        if (plan.Turn > 0)
                        {
                            if (!objectiveBattle.Queue(force.Units[slot], side, facing, force.Pilots[slot], plan,
                                slot == commander, Assign, mission.Layout == null ? null : cells.ToArray(), readout, slot, force.Groups[slot]))
                                throw new InvalidOperationException("Invalid mission reserve.");
                            continue;
                        }
                        foreach (var point in cells)
                            if (map.Contains(point) && map.BuildingAt(point) == null && Place(point, facing, readout)) break;
                        if (slots[slot] != null) objectiveBattle.RegisterStarting(slots[slot], slot == commander);
                    }
                    if (slots[slot] == null) throw new InvalidOperationException("No legal force deployment space.");

                    bool Place(Hex point, HexDirection facing, UnitReadout? readout = null)
                    {
                        var definition = force.Units[slot];
                        if (!roster.TryPlace(definition, side, point, facing, out var unit, snapshot: readout, pilot: force.Pilots[slot],
                            pilotName: definition.Profile.IsInfantry ? null : "Pilot")) return false;
                        Assign(unit);
                        return true;
                    }

                    void Assign(UnitState unit)
                    {
                        slots[slot] = unit;
                        unit.DeploymentSlot = slot;
                        unit.DeploymentGroup = force.Groups[slot];
                        if (force.Groups[slot] is { } group) grouped?.Invoke(unit, group);
                        placed?.Invoke(unit, 1000 + slot * 2 + (int)side);
                    }
                }
                if (commander < 0) return;
                if (objectiveBattle != null)
                    objectiveBattle.SetCommandAssignment(side, slots, commander, force.Deputies, force.Commands,
                        force.Units.Sum(unit => unit.Profile.Skill));
                else if (!turn.ConfigureCommand(side, slots[commander], force.Deputies.Select(slot => slots[slot]).ToArray(), force.Commands))
                    throw new InvalidOperationException("The battle rejected the force command assignment.");
            }
        }
    }
}
