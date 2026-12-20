using System;
using System.Collections.Generic;
using System.Linq;

namespace AlphaStrike.Battlefield
{
    public enum MissionKind { Assault, Breakthrough, Defend, Flank, MeetingEngagement, ObjectiveRaid, Pursuit,
        Pushback, Recon, Retreat, Strike, Escort, ConvoyInterception, AssetCapture, FacilityProtection,
        Assassination, IndividualDuel, TeamDuel }
    public enum ObjectiveKind { Eliminate, Damage, Reach, Hold, Extract, Survive, Scan, RecoverCargo, DeliverCargo,
        ProtectAsset, CaptureUnit, Engage, DestroyAsset, Commander, Deny }
    public enum ObjectiveMeasure { Count, StartingCountPercent, StartingPvPercent, SurvivingCountPercent, SurvivingPvPercent }
    public enum ObjectiveStatus { Pending, Complete, Failed }
    public enum MissionRace { None, NeitherOnTie, BothOnTie }

    public sealed class MissionObjective
    {
        public string Id { get; }
        public string Name { get; }
        public Team Side { get; }
        public ObjectiveKind Kind { get; }
        public ObjectiveMeasure Measure { get; }
        public int Required { get; }
        public int Vp { get; }
        public int FirstTurn { get; }
        public int Deadline { get; }
        public int ConsecutiveTurns { get; }
        public bool Hidden { get; }
        public bool Repeatable { get; }
        public string Site { get; }
        public int Radius { get; }
        public string Dependency { get; }
        public string Alternative { get; }
        public MissionRace Race { get; }
        public string RaceGroup { get; }
        public UnitKind? UnitType { get; }
        public IReadOnlyList<Guid> EligiblePilots { get; }
        public bool AtDeadline { get; }
        public bool CountsOpponents => Kind is ObjectiveKind.Eliminate or ObjectiveKind.Damage or ObjectiveKind.Scan or ObjectiveKind.CaptureUnit or ObjectiveKind.Commander ||
            Kind == ObjectiveKind.Engage && Site == "targets";

        public MissionObjective(string id, string name, Team side, ObjectiveKind kind, int required, int vp,
            ObjectiveMeasure measure = ObjectiveMeasure.Count, int firstTurn = 1, int deadline = 0, int consecutive = 1,
            bool hidden = false, bool repeatable = false, string site = null, int radius = 0, string dependency = null,
            MissionRace race = MissionRace.None, string raceGroup = null, UnitKind? unitType = null,
            bool atDeadline = false, string alternative = null, IEnumerable<Guid> eligiblePilots = null)
        {
            if (string.IsNullOrWhiteSpace(id) || string.IsNullOrWhiteSpace(name) || required < 1 || vp < 0 ||
                firstTurn < 1 || deadline < 0 || deadline > 0 && deadline < firstTurn || consecutive < 1 || radius < 0 ||
                race != MissionRace.None && string.IsNullOrWhiteSpace(raceGroup))
                throw new ArgumentException("Invalid mission objective.");
            Id = id; Name = name; Side = side; Kind = kind; Required = required; Vp = vp; Measure = measure;
            FirstTurn = firstTurn; Deadline = deadline; ConsecutiveTurns = consecutive; Hidden = hidden;
            Repeatable = repeatable; Site = site; Radius = radius; Dependency = dependency; Race = race;
            RaceGroup = raceGroup; UnitType = unitType; AtDeadline = atDeadline; Alternative = alternative;
            EligiblePilots = Array.AsReadOnly((eligiblePilots ?? Array.Empty<Guid>()).Distinct().ToArray());
            if (EligiblePilots.Contains(Guid.Empty)) throw new ArgumentException("An eligible roster identity is invalid.");
        }

        public bool Includes(UnitKind? kind, Guid? pilot) =>
            (!UnitType.HasValue || kind == UnitType.Value) &&
            (EligiblePilots.Count == 0 || pilot.HasValue && EligiblePilots.Contains(pilot.Value));
    }

    public sealed class MissionSite
    {
        public string Id { get; }
        public string Name { get; }
        public Hex Hex { get; }
        public BattlefieldBuilding Structure { get; }
        public bool Hidden { get; }
        public bool Cargo { get; }
        public int Components { get; }

        public MissionSite(string id, string name, Hex hex, BattlefieldBuilding structure = null,
            bool hidden = false, bool cargo = false, int components = 1)
        { Id = id; Name = name; Hex = hex; Structure = structure; Hidden = hidden; Cargo = cargo; Components = cargo ? Math.Max(1, components) : 0; }
    }

    public readonly struct MissionDeployment
    {
        public readonly HomeEdge Edge;
        public readonly int Turn, ZoneDepth;
        public readonly bool Standstill;
        public readonly bool StartingForce;
        public MissionDeployment(HomeEdge edge, int turn, int zoneDepth = 1, bool standstill = false,
            bool startingForce = false)
        { Edge = edge; Turn = turn; ZoneDepth = zoneDepth; Standstill = standstill; StartingForce = turn <= 1 || startingForce; }
    }

    public sealed class MissionDefinition
    {
        public MissionKind Kind { get; }
        public Team Attacker { get; }
        public Team Defender => BattleTurn.Other(Attacker);
        public ForceScale Scale { get; }
        public int TurnLimit { get; }
        public int Seed { get; }
        public bool Duel => Layout?.Victory == ScenarioVictory.Elimination ||
            Layout?.Victory is (null or ScenarioVictory.Template) && Kind is (MissionKind.IndividualDuel or MissionKind.TeamDuel);
        public string Title => title ?? MissionTemplates.Title(Kind);
        private readonly string title;
        public IReadOnlyList<MissionObjective> Objectives { get; }
        public ScenarioLayout Layout { get; }

        public MissionDefinition(MissionKind kind, Team attacker, ForceScale scale, int turns,
            IEnumerable<MissionObjective> objectives, int seed = 1, ScenarioLayout layout = null, string title = null)
        {
            if (turns is < 1 or > 50) throw new ArgumentOutOfRangeException(nameof(turns));
            Kind = kind; Attacker = attacker; Scale = scale; TurnLimit = turns; Seed = seed;
            Layout = layout;
            this.title = title;
            var list = objectives.ToArray();
            var ids = new HashSet<string>(StringComparer.Ordinal);
            if (list.Length == 0 || list.Any(objective => !ids.Add(objective.Id)))
                throw new ArgumentException("Mission objectives must have unique IDs.");
            foreach (var objective in list)
            {
                var chain = new HashSet<string> { objective.Id };
                for (string next = objective.Dependency; next != null;)
                {
                    var dependency = list.FirstOrDefault(item => item.Id == next && item.Side == objective.Side);
                    if (dependency == null || !chain.Add(next)) throw new ArgumentException("Invalid objective dependency.");
                    next = dependency.Dependency;
                }
                if (objective.Alternative != null && !list.Any(item => item.Id == objective.Alternative &&
                    item.Side == (objective.Kind == ObjectiveKind.Deny ? BattleTurn.Other(objective.Side) : objective.Side) &&
                    item.Alternative == null)) throw new ArgumentException("Invalid objective alternative.");
            }
            Objectives = Array.AsReadOnly(list);
        }

        public HomeEdge Home(Team side)
        {
            var authored = side == Team.Allied ? Layout?.AlliedHome : Layout?.EnemyHome;
            if (authored.HasValue) return authored.Value;
            bool shortEdges = Kind is MissionKind.Defend or MissionKind.MeetingEngagement or MissionKind.ObjectiveRaid or
                MissionKind.Pursuit or MissionKind.Pushback or MissionKind.Retreat or MissionKind.Escort or MissionKind.ConvoyInterception;
            return shortEdges ? side == Attacker ? HomeEdge.LowColumn : HomeEdge.HighColumn :
                side == Attacker ? HomeEdge.LowRow : HomeEdge.HighRow;
        }

        public MissionDeployment Deployment(Team side, int nonCommandSlot, int count)
        {
            var edge = Home(side);
            bool trailing = Kind is MissionKind.Pursuit or MissionKind.Retreat;
            if (trailing) return new MissionDeployment(Home(Attacker), side == Attacker ? 2 : 1, startingForce: true);
            if (Kind == MissionKind.Flank && side == Attacker && nonCommandSlot >= Math.Max(1, count / 3))
                return new MissionDeployment(HomeEdge.LowColumn, 2);
            if (Kind == MissionKind.Defend && side == Defender && nonCommandSlot >= 0 &&
                nonCommandSlot >= count - 1 - count / 3) return new MissionDeployment(edge, 1, 4, standstill: true);
            if (Kind == MissionKind.Pushback && side == Attacker && nonCommandSlot >= Math.Max(1, count / 2))
                return new MissionDeployment(HomeEdge.HighRow, 1);
            return new MissionDeployment(edge, side == Defender && Kind != MissionKind.MeetingEngagement ? 0 : 1,
                side == Defender && Kind != MissionKind.MeetingEngagement ? 3 : 1);
        }

        public bool CanExit(Team side, HomeEdge edge, int turn)
        {
            if (Kind == MissionKind.Pushback && side == Defender && (turn < 6 || turn > 8)) return false;
            if (Kind == MissionKind.Recon && side == Attacker && turn < 5) return false;
            if (Kind == MissionKind.Breakthrough && side == Attacker) return edge == Home(Defender);
            return edge == Home(side) && Kind is (MissionKind.ObjectiveRaid or MissionKind.Pursuit or MissionKind.Pushback or
                MissionKind.Recon or MissionKind.Retreat or MissionKind.Flank or MissionKind.Escort or MissionKind.ConvoyInterception);
        }

        public bool CanExitAt(BattlefieldMap map, Team side, Hex hex, int turn)
        {
            if (Layout?.HasExtractions(side) == true) return Layout.Exits(side, turn, turn).Contains(hex);
            foreach (var edge in ExitEdges)
                if (CanExit(side, edge, turn) && MissionBoard.EdgeDistance(map, hex, edge) == 0) return true;
            return false;
        }

        public IEnumerable<Hex> ExitCells(BattlefieldMap map, Team side, int first, int last)
        {
            if (Layout?.HasExtractions(side) == true) return Layout.Exits(side, first, last);
            return ExitEdges.Where(edge => Enumerable.Range(first, Math.Max(0, last - first + 1)).Any(turn => CanExit(side, edge, turn)))
                .SelectMany(edge => MissionBattle.DeploymentCells(map, new MissionDeployment(edge, 1))).Distinct();
        }

        private static readonly HomeEdge[] ExitEdges = (HomeEdge[])Enum.GetValues(typeof(HomeEdge));

        internal bool AllowsCargo(Team side) => Layout?.CustomObjectives == true
            ? Objectives.Any(rule => rule.Side == side && rule.Kind is ObjectiveKind.RecoverCargo or ObjectiveKind.DeliverCargo)
            : side == (Kind == MissionKind.ConvoyInterception ? Defender : Attacker) &&
                Kind is MissionKind.ObjectiveRaid or MissionKind.Escort or MissionKind.ConvoyInterception;

        internal bool AllowsCapture(Team side) => Layout?.CustomObjectives == true
            ? Objectives.Any(rule => rule.Side == side && rule.Kind == ObjectiveKind.CaptureUnit)
            : Kind == MissionKind.AssetCapture && side == Attacker;

        public bool AllowsSupport(Team side, BattlefieldSupport kind)
        {
            if (Duel) return false;
            if (Kind == MissionKind.Defend && side == Defender && SupportRules.AirAttack(kind)) return false;
            if (SupportRules.Profile(kind).Target != SupportTarget.Minefield) return true;
            return Kind != MissionKind.MeetingEngagement && (side != Attacker ||
                Kind is MissionKind.Escort or MissionKind.ConvoyInterception or MissionKind.AssetCapture or MissionKind.FacilityProtection or MissionKind.Assassination);
        }

        public ForcePurpose Purpose(Team side) => Kind switch
        {
            MissionKind.Pursuit => ForcePurpose.Raider,
            MissionKind.Retreat or MissionKind.MeetingEngagement or MissionKind.IndividualDuel or MissionKind.TeamDuel
                => ForcePurpose.Standard,
            MissionKind.ConvoyInterception => side == Attacker ? ForcePurpose.Raider : ForcePurpose.Standard,
            MissionKind.Escort => side == Attacker ? ForcePurpose.Standard : ForcePurpose.Raider,
            MissionKind.Breakthrough or MissionKind.Flank or MissionKind.ObjectiveRaid or MissionKind.Recon or MissionKind.Strike
                => side == Attacker ? ForcePurpose.Raider : ForcePurpose.Garrison,
            _ => side == Attacker ? ForcePurpose.Standard : ForcePurpose.Garrison
        };
    }

    public static class MissionTemplates
    {
        public static IReadOnlyList<MissionKind> All { get; } = Array.AsReadOnly((MissionKind[])Enum.GetValues(typeof(MissionKind)));

        public static string Title(MissionKind kind) => kind switch
        {
            MissionKind.MeetingEngagement => "Meeting Engagement",
            MissionKind.ObjectiveRaid => "Objective Raid",
            MissionKind.ConvoyInterception => "Convoy Interception",
            MissionKind.AssetCapture => "Asset Capture",
            MissionKind.FacilityProtection => "Facility Protection",
            MissionKind.IndividualDuel => "Individual Duel",
            MissionKind.TeamDuel => "Team Duel",
            _ => kind.ToString()
        };

        public static MissionDefinition Create(MissionKind kind, Team attacker, ForceScale scale, int seed = 1,
            int? turns = null, IReadOnlyDictionary<string, int> vp = null)
        {
            Team defender = BattleTurn.Other(attacker);
            bool large = scale is ForceScale.Scale2 or ForceScale.Scale3;
            int limit = turns ?? (kind switch
            {
                MissionKind.Defend => large ? 8 : 6,
                MissionKind.MeetingEngagement => 6,
                MissionKind.ObjectiveRaid or MissionKind.Pursuit or MissionKind.Retreat => 10,
                _ => 8
            });
            int scaleNumber = scale is ForceScale.Scale2 ? 2 : scale is ForceScale.Scale3 ? 3 : 1;
            const ObjectiveMeasure startPv = ObjectiveMeasure.StartingPvPercent;
            const ObjectiveMeasure startCount = ObjectiveMeasure.StartingCountPercent;
            const ObjectiveMeasure liveCount = ObjectiveMeasure.SurvivingCountPercent;
            const ObjectiveMeasure livePv = ObjectiveMeasure.SurvivingPvPercent;
            var orders = new List<MissionObjective>();
            switch (kind)
            {
                case MissionKind.Assault:
                    Add(attacker, "pressure", "Maintain contact", ObjectiveKind.Engage, 50, 50, startCount, consecutive: 2, radius: 12);
                    Add(defender, "stand", "Stay in the field", ObjectiveKind.Survive, 100, 50, startCount, deadline: 3, fixedTurn: true);
                    Both("conquer", "Cripple or destroy half the opposing PV first", ObjectiveKind.Eliminate, 50, 200, startPv, MissionRace.NeitherOnTie);
                    Both("field", "Clear the field", ObjectiveKind.Eliminate, 100, 100, startCount);
                    break;
                case MissionKind.Breakthrough:
                    Add(attacker, "cross", "Cross the center line", ObjectiveKind.Reach, 50, 50, startPv, "enemyHalf");
                    Add(attacker, "exit", "Exit through the defending edge", ObjectiveKind.Extract, 50, 300, startPv);
                    Add(defender, "fire", "Sustain defensive fire", ObjectiveKind.Engage, 50, 50, liveCount, consecutive: 2);
                    Add(defender, "stop", "Stop half the attacking PV", ObjectiveKind.Eliminate, 50, 300, startPv);
                    Both("damage", "Damage every opposing unit", ObjectiveKind.Damage, 100, 100, startCount);
                    break;
                case MissionKind.Defend:
                    foreach (var side in new[] { attacker, defender })
                    {
                        Add(side, "line", "Reach the center line", ObjectiveKind.Reach, 50, 50, liveCount,
                            "centerLine", large ? 6 : 4, deadline: large ? 4 : 3, fixedTurn: true);
                        Add(side, "overpower", "Control the center line by operational PV", ObjectiveKind.Hold, 1, 250,
                            site: "centerLine", radius: 4, fixedTurn: true);
                    }
                    Both("commander", "Cripple or destroy the opposing commander", ObjectiveKind.Commander, 1, 150, ObjectiveMeasure.Count);
                    break;
                case MissionKind.Flank:
                    Add(attacker, "flank", "Advance into the defending half", ObjectiveKind.Reach, 50, 50, liveCount, "enemyHalf");
                    Add(attacker, "cut", "Hold contact near the defending edge", ObjectiveKind.Reach, scaleNumber, 150,
                        site: "farEdge", radius: 3, consecutive: 2);
                    Add(attacker, "sites", "Destroy the defensive outposts", ObjectiveKind.DestroyAsset, 2, 150, site: "outposts");
                    Add(defender, "fire", "Sustain covering attacks", ObjectiveKind.Engage, 50, 50, startCount, consecutive: 2);
                    Both("crush", "Disable half the opposing PV", ObjectiveKind.Eliminate, 50, 150, startPv);
                    Add(defender, "fallback", "Extract half the starting PV after disabling the attackers", ObjectiveKind.Extract, 50,
                        150, startPv, dependency: "Dcrush");
                    break;
                case MissionKind.MeetingEngagement:
                    Both("engage", "Engage the opposing force", ObjectiveKind.Engage, 50, 50, startCount, radius: 12, consecutive: 2);
                    Both("first", "Disable one third of the opposing PV first", ObjectiveKind.Eliminate, 33, 200, startPv, MissionRace.NeitherOnTie);
                    Both("suppress", "Damage every opposing unit's structure", ObjectiveKind.Damage, 100, 100,
                        startCount, site: "structure");
                    break;
                case MissionKind.ObjectiveRaid:
                    Add(attacker, "cross", "Advance across the center line", ObjectiveKind.Reach, scaleNumber, 50, site: "enemyHalf");
                    Add(attacker, "haul", "Extract recovered components", ObjectiveKind.DeliverCargo, 1, 100, repeatable: true);
                    Add(defender, "guard", "Guard the cargo area through turn 2", ObjectiveKind.Reach, 100, 50,
                        liveCount, "cargo", 3, deadline: 2, consecutive: 2);
                    Add(defender, "damage", "Disable attacking units", ObjectiveKind.Eliminate, 1, 100, repeatable: true);
                    break;
                case MissionKind.Pursuit:
                    Add(attacker, "engage", "Attack half the defending units", ObjectiveKind.Engage, 50, 50, startCount, site: "targets");
                    Add(attacker, "prevent", "Prevent extraction of three quarters of the defending PV", ObjectiveKind.Deny,
                        1, 300, fixedTurn: true, alternative: "Descape75");
                    Add(attacker, "quarter", "Disable the entire defending force", ObjectiveKind.Eliminate, 100, 100, startPv);
                    Add(defender, "cross", "Cross the center line toward safety", ObjectiveKind.Reach, 50, 50, startPv, "ownHalf");
                    Add(defender, "escape", "Extract half the starting PV", ObjectiveKind.Extract, 50, 200, startPv);
                    Add(defender, "escape75", "Extract three quarters of the starting PV with eligible movement", ObjectiveKind.Extract,
                        75, 100, startPv, site: "slow");
                    break;
                case MissionKind.Pushback:
                    Add(attacker, "push", "Push three quarters of surviving PV across the center", ObjectiveKind.Reach, 75, 200,
                        livePv, "enemyHalf", deadline: 4, fixedTurn: true);
                    Add(attacker, "crush", "Disable one third of opposing PV", ObjectiveKind.Eliminate, 33, 400, startPv);
                    Add(attacker, "gutted", "Disable three quarters of opposing PV", ObjectiveKind.Eliminate, 75, 150, startPv);
                    Add(defender, "rear", "Extract half the starting PV during turns 6–8", ObjectiveKind.Extract, 50, 200, startPv, first: 6);
                    Add(defender, "fire", "Sustain defensive fire", ObjectiveKind.Engage, 50, 50, liveCount, consecutive: 2);
                    Add(defender, "hurt", "Disable half the attacking PV", ObjectiveKind.Eliminate, 50, 400, startPv);
                    Add(defender, "lead", "Withdraw or survive with the commander", ObjectiveKind.Survive, 1, 150,
                        site: "commander", dependency: "Drear", fixedTurn: true);
                    break;
                case MissionKind.Recon:
                    Add(attacker, "sample", "Scan a defending unit per scale", ObjectiveKind.Scan, scaleNumber, 50);
                    Add(attacker, "identify", "Scan two thirds of defending units", ObjectiveKind.Scan, 67, 100, startCount);
                    Add(attacker, "strike", "Disable a quarter of defending PV", ObjectiveKind.Eliminate, 25, 100, startPv);
                    Add(attacker, "report", "Extract half the starting PV after turn 4", ObjectiveKind.Extract, 50, 100, startPv, first: 5);
                    Add(defender, "survive", "Keep half the force in play for two turns", ObjectiveKind.Survive, 50, 50,
                        startCount, deadline: 2, fixedTurn: true);
                    foreach (var target in orders.Where(o => o.Side == attacker).ToArray())
                        Add(defender, "deny-" + target.Id, "Deny " + target.Name.ToLowerInvariant(), ObjectiveKind.Deny,
                            1, target.Vp, fixedTurn: true, alternative: target.Id);
                    break;
                case MissionKind.Retreat:
                    Add(attacker, "scan", "Identify a withdrawing unit or reach the defending half", ObjectiveKind.Scan, 1, 50,
                        site: "units-or-line");
                    Add(attacker, "weak", "Scan two thirds of withdrawing units", ObjectiveKind.Scan, 67, 200, startCount);
                    Add(defender, "exit", "Extract a unit", ObjectiveKind.Extract, 1, 50);
                    Add(defender, "gauntlet", "Extract half the starting units", ObjectiveKind.Extract, 50, 200, startCount);
                    Both("hammer", "Disable a quarter of opposing PV first", ObjectiveKind.Eliminate, 25, 100, startPv, MissionRace.BothOnTie);
                    break;
                case MissionKind.Strike:
                    Add(attacker, "scan", "Identify two sites or the command site", ObjectiveKind.Scan, 2, 50, site: "sites");
                    Add(attacker, "hid", "Destroy the identified command site", ObjectiveKind.DestroyAsset, 1, 200, site: "hq", hidden: true);
                    Add(defender, "guard", "Keep half the force near the facilities", ObjectiveKind.Reach, 50, 50,
                        liveCount, "sites", 6, deadline: 4, fixedTurn: true);
                    Add(defender, "protect", "Protect the command site", ObjectiveKind.ProtectAsset, 1, 200, site: "hq", fixedTurn: true);
                    Both("disable", "Disable a quarter of opposing PV", ObjectiveKind.Eliminate, 25, 100, startPv);
                    break;
                case MissionKind.Escort:
                case MissionKind.ConvoyInterception:
                    Team courier = kind == MissionKind.Escort ? attacker : defender;
                    Add(courier, "recover", "Recover cargo from the depot", ObjectiveKind.RecoverCargo, 1, 50);
                    Add(courier, "deliver", "Deliver cargo to the exit", ObjectiveKind.DeliverCargo, 1, 150, repeatable: true);
                    Add(BattleTurn.Other(courier), "intercept", "Prevent cargo delivery", ObjectiveKind.Deny, 1, 150,
                        fixedTurn: true, alternative: courier == attacker ? "Adeliver" : "Ddeliver");
                    break;
                case MissionKind.AssetCapture:
                    Add(attacker, "secure", "Control the objective site", ObjectiveKind.Hold, 1, 100, site: "asset", consecutive: 2);
                    Add(attacker, "capture", "Capture a crippled enemy", ObjectiveKind.CaptureUnit, 1, 100);
                    Add(defender, "deny", "Keep the site under defensive control", ObjectiveKind.Hold, 1, 150, site: "asset", fixedTurn: true);
                    break;
                case MissionKind.FacilityProtection:
                    Add(attacker, "destroy", "Destroy the facility", ObjectiveKind.DestroyAsset, 1, 200, site: "asset");
                    Add(defender, "protect", "Keep the facility intact", ObjectiveKind.ProtectAsset, 1, 200, site: "asset", fixedTurn: true);
                    break;
                case MissionKind.Assassination:
                    Add(attacker, "target", "Destroy the defending commander", ObjectiveKind.Commander, 1, 200, site: "destroyed");
                    Add(defender, "protect", "Keep the commander alive", ObjectiveKind.Survive, 1, 200, site: "commander", fixedTurn: true);
                    break;
                default:
                    Both("duel", "Defeat the opposing duelist force", ObjectiveKind.Eliminate, 100, 100, startCount);
                    break;
            }
            return new MissionDefinition(kind, attacker, scale, limit, orders, seed);

            void Both(string key, string label, ObjectiveKind type, int required, int value, ObjectiveMeasure measure,
                MissionRace race = MissionRace.None, string site = null, int radius = 0, int consecutive = 1)
            {
                Add(attacker, key, label, type, required, value, measure, site, radius, consecutive: consecutive, race: race);
                Add(defender, key, label, type, required, value, measure, site, radius, consecutive: consecutive, race: race);
            }

            void Add(Team side, string key, string name, ObjectiveKind type, int required, int value,
                ObjectiveMeasure measure = ObjectiveMeasure.Count, string site = null, int radius = 0, int first = 1,
                int deadline = 0, int consecutive = 1, bool hidden = false, bool repeatable = false, string dependency = null,
                MissionRace race = MissionRace.None, bool fixedTurn = false, string alternative = null)
            {
                var id = (side == attacker ? "A" : "D") + key;
                orders.Add(new MissionObjective(id, name, side, type, required, vp != null && vp.TryGetValue(id, out var points) ? points : value,
                    measure, Math.Min(first, limit), deadline == 0 ? 0 : Math.Min(deadline, limit), consecutive,
                    hidden, repeatable, site, radius, dependency, race, race == MissionRace.None ? null : key,
                    atDeadline: fixedTurn, alternative: alternative));
            }
        }
    }
}
