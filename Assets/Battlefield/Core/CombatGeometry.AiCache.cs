using System;
using System.Collections.Generic;

namespace AlphaStrike.Battlefield
{
    public static partial class CombatGeometry
    {
        [ThreadStatic] private static BattlefieldMap sightMap;
        [ThreadStatic] private static Dictionary<(Hex From, Hex To, bool Building, UnitProfile Attacker, UnitProfile Target,
            int? AttackAltitude, int? TargetAltitude, bool Torpedo, bool TargetPoint, bool AttackHullDown, bool TargetHullDown), Sight> sights;

        // Only called around a read-only evaluation. The first caller owns the cache lifetime.
        internal static SightScope CacheSight(BattlefieldMap map, bool enabled = true)
        {
            if (sightMap != null || !enabled) return default;
            sightMap = map;
            sights ??= new();
            return new SightScope(true);
        }

        internal readonly struct SightScope : IDisposable
        {
            private readonly bool owns;
            internal SightScope(bool owns) => this.owns = owns;
            public void Dispose()
            {
                if (!owns) return;
                sightMap = null;
                sights.Clear();
            }
        }
    }
}
