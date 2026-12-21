using System;
using System.Collections.Generic;

namespace AlphaStrike.Battlefield
{
    public sealed partial class BattleTurn
    {
        [Flags]
        private enum MoraleCause { None = 0, Inferno = 1, CruiseMissile = 2, BattleMech = 4 }
        private readonly Dictionary<UnitState, MoraleCause> moraleCauses = new();
        private readonly Dictionary<UnitState, int> moraleOpeningHealth = new();
        private readonly Dictionary<UnitState, (int Number, int Turn)> brokenMorale = new();

        private static int Health(UnitState unit) => unit.Readout.Armor + unit.Readout.Structure;

        public bool RequiresWithdrawal(UnitState unit) => unit != null && homeEdges[(int)unit.Team].HasValue && !unit.Withdrawn && !unit.IsDestroyed &&
            !HasCommand(unit.Team, CommandAbility.EspritDeCorps) && (unit.Routed ||
                roster.Map.HasRule(OptionalBattleRules.ForcedWithdrawal) && Crippled(unit));

        public static bool Crippled(UnitState unit)
        {
            if (unit?.Definition.Profile == null || unit.IsDestroyed) return false;
            if (unit.MaxStructure > 0 && unit.Readout.Armor == 0 && unit.Readout.Structure <= (unit.MaxStructure + 1) / 2) return true;
            var definition = unit.Definition;
            if ((definition.PrintedWeaponDamage(WeaponRange.Medium).Present || definition.PrintedWeaponDamage(WeaponRange.Long).Present) &&
                !unit.PhysicalWeaponReference(WeaponRange.Medium).Present && !unit.PhysicalWeaponReference(WeaponRange.Long).Present) return true;
            return (definition.GroundMove > 0 || definition.JumpMove > 0 || definition.SwimMove > 0) &&
                unit.PermanentGroundMove == 0 && unit.JumpMove == 0 && unit.SwimMove == 0;
        }

        private void StartMoraleTurn()
        {
            moraleCauses.Clear();
            moraleOpeningHealth.Clear();
            if (!roster.Map.HasRule(OptionalBattleRules.Morale)) return;
            foreach (var unit in roster.AllUnits) moraleOpeningHealth[unit] = Health(unit);
        }

        private void NoteMorale(UnitState unit, int damage, bool heat, UnitState attacker, bool inferno = false, bool cruise = false)
        {
            if (!roster.Map.HasRule(OptionalBattleRules.Morale) || unit == null || damage <= 0 && !heat) return;
            MoraleCause cause = moraleCauses.GetValueOrDefault(unit);
            if (inferno) cause |= MoraleCause.Inferno;
            if (cruise && damage > 0) cause |= MoraleCause.CruiseMissile;
            if (attacker?.Definition.Profile.Kind == UnitKind.BattleMech && (damage > 0 || inferno && heat)) cause |= MoraleCause.BattleMech;
            moraleCauses[unit] = cause;
        }

        private void ResolveMorale()
        {
            if (!roster.Map.HasRule(OptionalBattleRules.Morale)) return;
            // Recovery modifiers use the same snapshot for both sides.
            var updates = new List<(UnitState Unit, bool Routed, int Base)>();
            foreach (var unit in roster.Units)
            {
                var profile = unit.Definition.Profile;
                if (profile == null || !homeEdges[(int)unit.Team].HasValue || unit.IsDestroyed || unit.Withdrawn || unit.Carrier != null || unit.Airborne ||
                    HasCommand(unit.Team, CommandAbility.EspritDeCorps) || profile.HasAnyAbility("LG", "VLG", "SLG", "DRO", "RBT", "SDCS") ||
                    unit.Definition.GroundMove == 0 && unit.Definition.JumpMove == 0 && unit.Definition.SwimMove == 0) continue;
                if (unit.Routed && brokenMorale.TryGetValue(unit, out var broken))
                {
                    if (broken.Turn < Number)
                    {
                        var terms = new List<string> { $"original TN {broken.Number}", "routed +3" };
                        int number = broken.Number + 3 + RecoveryModifiers(unit, terms);
                        updates.Add((unit, !CheckMorale(unit, number, terms, recovery: true), broken.Number));
                    }
                    continue;
                }

                var cause = moraleCauses.GetValueOrDefault(unit);
                bool tookDamage = moraleOpeningHealth.TryGetValue(unit, out int before) && Health(unit) < before;
                bool triggered = (cause & (MoraleCause.Inferno | MoraleCause.CruiseMissile)) != 0 || tookDamage &&
                    (profile.IsInfantry ? 2L * Health(unit) <= unit.MaxArmor + unit.MaxStructure : Crippled(unit));
                if (!triggered) continue;
                var summary = new List<string> { $"Skill {profile.Skill}" };
                int tn = profile.Skill;
                void Add(string source, int change)
                {
                    if (change == 0) return;
                    tn += change;
                    summary.Add($"{source} {change:+0;-0}");
                }
                Add(profile.Kind.ToString(), profile.Kind switch
                {
                    UnitKind.BattleMech => -2, UnitKind.SupportVehicle => 3,
                    UnitKind.BattleArmor => -1, UnitKind.ConventionalInfantry => 2, _ => 0
                });
                if ((cause & MoraleCause.Inferno) != 0) Add("Inferno", 1);
                if ((cause & MoraleCause.CruiseMissile) != 0) Add("cruise missile", 2);
                if (unit.HasSpa(PilotAbility.IronWill)) Add("Iron Will", -2);
                if (profile.IsInfantry && (cause & MoraleCause.BattleMech) != 0) Add("BattleMech attacker", 1);
                if (profile.IsInfantry && unit.BuildingPosition == BuildingPosition.Interior) Add("building interior", -2);
                if (HasCommand(unit.Team, CommandAbility.RegionalSpecialization) && commands[(int)unit.Team].PreferredRegion)
                    Add("Regional Specialization", -1);
                if (!CheckMorale(unit, tn, summary, recovery: false)) updates.Add((unit, true, tn));
            }

            foreach (var change in updates)
            {
                if (change.Routed && !change.Unit.Routed) brokenMorale[change.Unit] = (change.Base, Number);
                if (!change.Routed) brokenMorale.Remove(change.Unit);
                change.Unit.Routed = change.Routed;
            }
        }

        private bool CheckMorale(UnitState unit, int number, List<string> terms, bool recovery)
        {
            int first = CombatD6(), second = CombatD6();
            bool passed = first + second >= number;
            string action = recovery ? "nerve recovery" : "morale";
            string result = passed ? recovery ? "recovered" : "held" : recovery ? "still routed" : "routed";
            Log($"{BattleDamage.Name(unit)} {action}: {first}+{second} vs {number} → {result}.",
                detail: $"{string.Join(", ", terms)} = TN {number}. {first}+{second} = {first + second}.");
            return passed;
        }

        private int RecoveryModifiers(UnitState unit, List<string> terms)
        {
            int total = 0;
            void Add(string name, int amount) { total += amount; terms.Add($"{name} {amount:+0;-0}"); }
            var command = commands[(int)unit.Team];
            if (command != null)
            {
                if (OfficerVisible(command.Commander)) Add("commander in LOS", -2);
                foreach (var officer in command.Officers)
                    if (officer != command.Commander && OfficerVisible(officer)) { Add("sub-commander in LOS", -1); break; }
            }
            if (!unit.Definition.Profile.IsInfantry) return total;
            bool routed = false, mech = false, vehicle = false;
            foreach (var other in roster.Units)
            {
                if (other == unit || other.Team != unit.Team || other.IsDestroyed || other.Carrier != null || !MoraleLos(unit, other)) continue;
                if (other.Routed) routed = true;
                else if (other.Definition.Profile?.IsMech == true) mech = true;
                else if (other.Definition.Profile?.IsVehicle == true) vehicle = true;
            }
            if (routed) Add("friendly routed units in LOS", 1);
            if (mech) Add("friendly Mech in LOS", -2);
            if (vehicle) Add("friendly vehicle in LOS", -1);
            if (Environment is { Enabled: true } conditions)
            {
                var map = roster.Map;
                for (int i = 0; i < map.Count; i++)
                {
                    var hex = Hex.FromOffset(i % map.Width, i / map.Width);
                    if ((conditions.At(hex) & EnvironmentalHex.Fire) != 0 &&
                        CombatGeometry.Trace(map, unit.Position, hex, attackerProfile: unit.Definition.Profile,
                            attackerAltitude: CombatGeometry.SightAltitude(map, unit), targetPoint: true).BlockedBy == null)
                    {
                        Add("fire in LOS", 2);
                        break;
                    }
                }
            }
            return total;

            bool OfficerVisible(UnitState officer) => officer != unit && IsPresent(officer) && officer.CanAttack &&
                unit.Position.Distance(officer.Position) <= 17 && MoraleLos(unit, officer);
        }

        private bool MoraleLos(UnitState unit, UnitState other) => CombatGeometry.Trace(roster.Map,
            unit.Position, other.Position, attackerProfile: unit.Definition.Profile, targetProfile: other.Definition.Profile,
            attackerAltitude: CombatGeometry.SightAltitude(roster.Map, unit),
            targetAltitude: CombatGeometry.SightAltitude(roster.Map, other)).BlockedBy == null;
    }
}
