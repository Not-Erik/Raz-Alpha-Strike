using System;
using System.Collections.Generic;
using System.Linq;

namespace AlphaStrike.Battlefield
{
    public enum ElectronicMode { Ecm, Eccm, Split }

    public static class ElectronicRules
    {
        internal static bool Online(UnitState unit) => unit != null && unit.Carrier == null && !unit.IsDestroyed &&
            unit.Readout.Heat != HeatStage.Shutdown;

        public static int SuiteCount(UnitState unit)
        {
            if (!Online(unit)) return 0;
            var profile = unit.Definition.Profile;
            if (unit.SelfJammed) return profile.HasAbility("AECM") ? 1 : 0;
            return profile?.HasAbility("AECM") == true ? 2 :
                profile?.HasAnyAbility("ECM", "LECM", "WAT", "NOVA") == true ? 1 : 0;
        }

        public static int CoverageRadius(UnitState unit)
        {
            if (SuiteCount(unit) == 0) return 0;
            var profile = unit.Definition.Profile;
            int radius = profile.HasAbility("LECM") && !profile.HasAnyAbility("AECM", "ECM", "WAT", "NOVA") ? 1 : 6;
            return unit.Environment?.EmiAt(unit.Position) == true ? radius * 2 : radius;
        }

        public static bool Covers(UnitState unit, Hex hex) =>
            CoverageRadius(unit) is var radius && radius > 0 && unit.Position.Distance(hex) <= radius;

        internal static int Jamming(UnitRoster roster, Team team, Hex hex, bool angelOnly) =>
            Jamming(roster.Units, team, hex, angelOnly);

        private static int Jamming(IEnumerable<UnitState> units, Team team, Hex hex, bool angelOnly)
        {
            int hostileEcm = 0, hostileEccm = 0, friendlyEcm = 0, friendlyEccm = 0;
            bool fullAngel = false;
            foreach (var unit in units)
            {
                if (!Covers(unit, hex)) continue;
                int count = SuiteCount(unit);
                int ecm = unit.SelfJammed || unit.ElectronicMode == ElectronicMode.Eccm ? 0 :
                    unit.ElectronicMode == ElectronicMode.Split ? 1 : count;
                if (unit.Team == team)
                {
                    friendlyEcm += ecm;
                    friendlyEccm += count - ecm;
                }
                else
                {
                    hostileEcm += ecm;
                    hostileEccm += count - ecm;
                    fullAngel |= count == 2 && ecm == 2;
                }
            }
            if (angelOnly && !fullAngel) return 0;
            if (hostileEcm + hostileEccm <= friendlyEcm + friendlyEccm) return 0;
            return Math.Max(0, hostileEcm - friendlyEccm);
        }

        public static int ProbeRadius(UnitState unit)
        {
            if (!Online(unit) || unit.CrewStunned || unit.Movement == MovementMode.Sprint ||
                unit.Environment?.EmiAt(unit.Position) == true) return 0;
            var profile = unit.Definition.Profile;
            if (unit.SelfJammed && profile?.HasAbility("BH") != true) return 0;
            return profile?.HasAbility("BH") == true ? 13 : profile?.HasAbility("PRB") == true ? 9 :
                profile?.HasAnyAbility("LPRB", "WAT") == true ? 6 : 0;
        }

        internal static bool CanScan(UnitRoster roster, UnitState source, UnitState target)
        {
            int range = ProbeRadius(source);
            if (range == 0 || target == null || target.IsDestroyed || target.Carrier != null ||
                source.Team == target.Team || source.Position.Distance(target.Position) > range) return false;
            return CanExtendSensorRange(roster.Map, source, target.Position);
        }

        internal static bool CanExtendSensorRange(BattlefieldMap map, UnitState source, Hex target) =>
            source.Position.Distance(target) <= ProbeRadius(source) &&
            !CombatGeometry.AnyOnLine(map, source.Position, target,
                hex => Jamming(map.EnvironmentUnits, source.Team, hex, source.Definition.Profile.HasAbility("BH")) > 0);

        private static int NetworkType(UnitProfile profile) => profile?.HasAbility("C3I") == true ? 2 :
            profile?.HasAnyAbility("C3M", "C3M1", "C3S", "C3BSM", "C3BSM1", "C3BSS") == true ? 1 : 0;

        private static bool Master(UnitState unit) =>
            unit.Definition.Profile.HasAnyAbility("C3M", "C3M1", "C3BSM", "C3BSM1");

        private static bool Boosted(UnitState unit) =>
            unit.Definition.Profile.HasAnyAbility("C3BSM", "C3BSM1", "C3BSS");

        internal static WeaponRange TargetingRange(UnitRoster roster, UnitState source, UnitState target, WeaponRange actual)
        {
            var definition = source.Definition;
            int kind = NetworkType(definition.Profile);
            if (actual == WeaponRange.Short || kind == 0 || string.IsNullOrEmpty(definition.Network)) return actual;
            var configured = roster.AllUnits.Where(unit => unit.Team == source.Team && unit.Definition.Network == definition.Network &&
                NetworkType(unit.Definition.Profile) == kind).ToArray();
            if (configured.Length < 2 || configured.Length > (kind == 1 ? 4 : 6)) return actual;
            UnitState master = kind == 1 ? Array.Find(configured, Master) : null;
            if (kind == 1 && !Online(master)) return actual;

            bool Linked(UnitState a, UnitState b) => Online(a) && Online(b) &&
                (!a.SelfJammed || Boosted(a) && Boosted(b)) && (!b.SelfJammed || Boosted(a) && Boosted(b)) &&
                !CombatGeometry.AnyOnLine(roster.Map, a.Position, b.Position,
                    hex => Jamming(roster, source.Team, hex, Boosted(a) && Boosted(b)) > 0);

            var connected = new HashSet<UnitState>();
            if (kind == 1)
            {
                if (!Linked(source, master)) return actual;
                foreach (var unit in configured)
                    if (Linked(unit, master)) connected.Add(unit);
            }
            else
            {
                var queue = new Queue<UnitState>();
                connected.Add(source);
                queue.Enqueue(source);
                while (queue.TryDequeue(out var node))
                    foreach (var unit in configured)
                        if (!connected.Contains(unit) && Linked(node, unit) && connected.Add(unit)) queue.Enqueue(unit);
            }

            foreach (var unit in connected)
            {
                var range = CombatGeometry.RangeOf(unit.Position.Distance(target.Position));
                if (range >= actual) continue;
                var sight = CombatGeometry.Trace(roster.Map, unit.Position, target.Position,
                    attackerProfile: unit.Definition.Profile, targetProfile: target.Definition.Profile,
                    attackerAltitude: CombatGeometry.SightAltitude(roster.Map, unit),
                    targetAltitude: CombatGeometry.SightAltitude(roster.Map, target));
                if (sight.BlockedBy == null && !sight.Underwater) actual = range;
            }
            return actual;
        }
    }
}
