using System;
using System.Collections.Generic;

namespace AlphaStrike.Battlefield
{
    public enum ForcePurpose { Random, Raider, Standard, Garrison }
    public enum ForceExperience { Random, Militia, Regular, Veteran }
    public enum ForceComposition { Random, BattleMechOnly, CombinedArms, Conventional }
    public enum ForceDoctrine { Flexible, Mobile, Defensive, CombinedArms, MechLed }

    [Serializable]
    public sealed class ForceCohesionWeights
    {
        public float roles = 25, movement = 20, range = 20, synergy = 15, doctrine = 10, pv = 10;
    }

    public readonly struct ForceUnitTraits
    {
        public readonly TacticalRole Role;
        public readonly int Speed, Capacity, Coverage;
        public readonly GroundMotive Motive;
        public readonly bool BattleMech, Indirect, Spotter, Offense, Defense;
        public readonly UnitKind Kind;
        public readonly TransportCapacity Transport;
        public readonly bool ExternalBay, Omni, Mec, Xmec;

        public ForceUnitTraits(UnitDefinition definition)
        {
            var profile = definition.Profile;
            Role = profile.HasRatedAbility("IF") ? TacticalRole.Support : MovementUtilityAi.InferRole(definition);
            Speed = definition.GroundMove > 0 ? definition.GroundMove : definition.JumpMove;
            Capacity = ForceScaleDefinition.UnitCapacity(profile);
            Kind = profile.Kind;
            Motive = profile.Motive;
            BattleMech = Kind == UnitKind.BattleMech;
            Coverage = (definition.PrintedWeaponDamage(WeaponRange.Short).Present ? 1 : 0) |
                (definition.PrintedWeaponDamage(WeaponRange.Medium).Present ? 2 : 0) |
                (definition.PrintedWeaponDamage(WeaponRange.Long).Present ? 4 : 0);
            Indirect = profile.HasRatedAbility("IF") || definition.Artillery.Count > 0;
            Spotter = profile.HasAnyAbility("TAG", "LTAG", "PRB", "LPRB", "BH") || Role == TacticalRole.Scout;
            Offense = profile.HasAbility("MEL") || profile.HasRatedAbility("HT") || profile.HasRatedAbility("FLK") ||
                profile.HasRatedAbility("AC") || profile.HasRatedAbility("LRM") || profile.HasRatedAbility("SRM");
            Defense = profile.HasAnyAbility("AMS", "RAMS", "ECM", "AECM", "SHLD", "PNT") ||
                profile.HasAnyAbility("BRA", "RCA", "RFA") || profile.HasRatedAbility("PNT");
            Transport = definition.Transport;
            ExternalBay = profile.IsMech || profile.IsVehicle;
            Omni = profile.HasAbility("OMNI");
            Mec = Kind == UnitKind.BattleArmor && profile.HasAbility("MEC");
            Xmec = Kind == UnitKind.BattleArmor && profile.HasAbility("XMEC");
        }
    }

    public static class ForceCohesion
    {
        public static double Movement(ForceUnitTraits a, ForceUnitTraits b)
        {
            if (Carries(a, b) || Carries(b, a)) return 1;
            double pace = 1 - Math.Min(1, Math.Abs((long)a.Speed - b.Speed) / 12.0);
            bool rollsA = a.Motive is GroundMotive.Tracked or GroundMotive.Wheeled;
            bool rollsB = b.Motive is GroundMotive.Tracked or GroundMotive.Wheeled;
            double terrain = a.Motive == b.Motive ? 1 : rollsA && rollsB ? 0.85 :
                (a.Motive == GroundMotive.Vtol || b.Motive == GroundMotive.Vtol ? 0.60 : 0.72);
            return (pace + terrain) / 2;
        }

        public static (double Roles, double Movement, double Range, double Synergy, double Doctrine, double Pv) Measure(
            IReadOnlyList<ForceUnitTraits> members, ForcePurpose purpose, ForceDoctrine doctrine, long usedPv, int targetPv)
        {
            if (members.Count == 0) return default;
            int roles = 0, coverage = 0, pairs = 0, mechs = 0, defenders = 0;
            double movement = 0, sharedRange = 0, purposeFit = 0;
            double mobility = 0;
            bool transport = false, spotting = false, protection = false;
            for (int i = 0; i < members.Count; i++)
            {
                var a = members[i];
                roles |= 1 << (int)a.Role;
                coverage |= a.Coverage;
                if (a.BattleMech) mechs++;
                if (a.Defense || a.Role is TacticalRole.Brawler or TacticalRole.Support) defenders++;
                mobility += Math.Clamp(a.Speed / 16.0, 0, 1);
                purposeFit += purpose switch
                {
                    ForcePurpose.Raider => Math.Clamp(a.Speed / 16.0, 0, 1),
                    ForcePurpose.Garrison => a.Defense || a.Role is TacticalRole.Brawler or TacticalRole.Support || a.Capacity == 1 ? 1 : 0.45,
                    _ => 0.75
                };
                for (int j = 0; j < i; j++)
                {
                    var b = members[j];
                    pairs++;
                    movement += Movement(a, b);
                    sharedRange += (a.Coverage & b.Coverage) != 0 ? 1 : 0;
                    transport |= Carries(a, b) || Carries(b, a);
                    spotting |= a.Indirect && b.Spotter || b.Indirect && a.Spotter;
                    protection |= a.Offense && b.Defense || b.Offense && a.Defense;
                }
            }
            double mechFraction = mechs / (double)members.Count;
            double doctrineFit = doctrine switch
            {
                ForceDoctrine.MechLed => Math.Clamp(mechFraction + 0.25, 0, 1),
                ForceDoctrine.CombinedArms => 1 - Math.Abs(mechFraction - 0.6),
                ForceDoctrine.Mobile => mobility / members.Count,
                ForceDoctrine.Defensive => defenders / (double)members.Count,
                _ => 0.75
            };
            return (Math.Min(1, Bits(roles) / (double)Math.Min(3, members.Count)), pairs == 0 ? 1 : movement / pairs,
                (Bits(coverage) / 3.0 + (pairs == 0 ? 1 : sharedRange / pairs)) / 2,
                ((transport ? 1 : 0) + (spotting ? 1 : 0) + (protection ? 1 : 0)) / 3.0,
                (doctrineFit + purposeFit / members.Count) / 2, Math.Clamp(usedPv / (double)Math.Max(1, targetPv), 0, 1));
        }

        public static double Score((double Roles, double Movement, double Range, double Synergy, double Doctrine, double Pv) terms,
            ForceCohesionWeights weights)
        {
            double a = Weight(weights.roles), b = Weight(weights.movement), c = Weight(weights.range);
            double d = Weight(weights.synergy), e = Weight(weights.doctrine), f = Weight(weights.pv);
            double total = a + b + c + d + e + f;
            return total <= 0 ? 0 : (Math.Clamp(terms.Roles, 0, 1) * a + terms.Movement * b + terms.Range * c +
                terms.Synergy * d + terms.Doctrine * e + terms.Pv * f) / total;
        }

        public static bool Carries(ForceUnitTraits carrier, ForceUnitTraits passenger) =>
            passenger.Capacity == 1 && (passenger.Transport.CargoRequirement > 0 &&
                carrier.Transport.Infantry >= passenger.Transport.CargoRequirement ||
                carrier.ExternalBay && (passenger.Xmec || passenger.Mec && carrier.Omni));

        private static double Weight(float value) => float.IsFinite(value) ? Math.Max(0, value) : 0;

        private static int Bits(int mask)
        {
            int count = 0;
            for (; mask != 0; mask &= mask - 1) count++;
            return count;
        }
    }
}
