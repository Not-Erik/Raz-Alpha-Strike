using System;
using System.Collections.Generic;
using System.Linq;

namespace AlphaStrike.Battlefield
{
    public sealed partial class MissionBattle
    {
        internal int TacticalRevision { get; private set; }
        private void TacticalChanged() => TacticalRevision++;
        internal int CompletedObjectives(Team side) => objectives.Count(entry => entry.Rule.Side == side && entry.Awards > 0);

        internal IEnumerable<(MissionObjective Rule, int Remaining)> KnownGoals(Team side)
        {
            foreach (var entry in objectives)
            {
                var rule = entry.Rule;
                if (rule.Side != side || entry.Status == ObjectiveStatus.Failed ||
                    entry.Status == ObjectiveStatus.Complete && !rule.Repeatable || rule.Hidden &&
                    !Sites(rule.Site).Any(site => revealed.Contains((side, site)))) continue;
                if (rule.Dependency != null && !objectives.Any(dependency =>
                    dependency.Rule.Id == rule.Dependency && dependency.Awards > 0)) continue;
                yield return (rule, Math.Max(1, entry.Required - entry.Current));
            }
        }

        internal IEnumerable<Hex> KnownGoalSites(Team side, string key) =>
            Sites(key).Where(site => !site.Hidden || side == Definition.Defender || revealed.Contains((side, site)))
                .Where(site => site.Structure?.Collapsed != true).Select(site => site.Hex);

        // Search the public battlefield buildings. Their mission identities are deliberately not part of this view.
        internal IEnumerable<Hex> KnownScanBuildings(Team side) => map.Buildings
            .Where(building => !building.Collapsed && !revealed.Any(entry => entry.Item1 == side && entry.Item2.Structure == building))
            .SelectMany(building => building.Footprint);

        internal bool AlreadyScanned(Team side, UnitState target) => scannedUnits.Contains((side, target));
        internal Hex? DeliverySiteFor(Team side) => VisibleSites(side).FirstOrDefault(site => site.Id == "delivery")?.Hex;

        internal bool ProjectedScan(UnitState scanner, UnitState target, Hex point)
        {
            if (target != null) return ScanContact(scanner, target, null, out _, projected: true);
            var building = map.BuildingAt(point);
            return building != null && ScanContact(scanner, null,
                new MissionSite("contact", "Facility", point, building), out _, projected: true);
        }
        internal bool ScanReserved(Team side, UnitState target, Hex? hex = null) =>
            scans.Any(scan => scan.Scanner.Team == side && (target != null ? scan.Target == target :
                scan.Site != null && hex.HasValue && scan.Site.Hex.Equals(hex.Value)));

        internal bool ContinuingScan(UnitState unit, out Hex point, out UnitState target)
        {
            foreach (var scan in scans)
            {
                if (scan.Scanner != unit) continue;
                point = scan.Target?.Position ?? scan.Site.Hex;
                target = scan.Target;
                return true;
            }
            point = default;
            target = null;
            return false;
        }

        internal int ScanRange(UnitState unit) => Math.Max(2, Math.Min(ElectronicRules.ProbeRadius(unit), TrackProbeRange(unit)));

        internal IEnumerable<HomeEdge> FriendlyArrivals(Team side, int byTurn) => reserves
            .Where(entry => entry.Team == side && entry.Deployment.Turn <= byTurn)
            .Select(entry => entry.Deployment.Edge).Distinct();

        internal IEnumerable<Hex> FriendlyArrivalCells(Team side, int byTurn) => reserves
            .Where(entry => entry.Team == side && entry.Deployment.Turn <= byTurn)
            .SelectMany(entry => entry.Cells ?? MissionBoard.DeploymentCells(map, Definition, side, entry.Deployment, sites).Take(3))
            .Distinct();

        internal bool ExitAt(Team side, Hex position, int turn) => Definition.CanExitAt(map, side, position, turn);

        private static int TrackProbeRange(UnitState unit)
        {
            var profile = unit.Definition.Profile;
            return profile.HasAbility("BH") ? 6 : profile.HasAbility("PRB") ? 3 :
                profile.HasAbility("LPRB") ? 4 : profile.HasAbility("WAT") ? 3 : 0;
        }
    }
}
