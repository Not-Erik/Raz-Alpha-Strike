using System;

namespace AlphaStrike.Battlefield
{
    public sealed partial class BattleTurn
    {
        public BattlefieldEnvironment Environment => roster.Map.Environment;

        public bool CanSwitchSearchlight(UnitState unit) => Environment is { Enabled: true, Light: not BattlefieldLight.Daylight } &&
            Phase == TurnPhase.End && End == EndStep.Finish && unit != null && roster.Owns(unit) &&
            !unit.IsDestroyed && (unit.Definition.Profile?.Kind == UnitKind.BattleMech ||
                unit.Definition.Profile?.HasAbility("SRCH") == true);

        public bool SwitchSearchlight(UnitState unit)
        {
            if (!CanSwitchSearchlight(unit)) return false;
            unit.Searchlight = !unit.Searchlight;
            Environment.RefreshLighting();
            Log($"{BattleDamage.Name(unit)} searchlight {(unit.Searchlight ? "on" : "off")}.");
            return true;
        }

        private void StartEnvironmentTurn()
        {
            if (Environment is not { Enabled: true } conditions) return;
            if (Number == 1 && !conditions.IsNormal)
                Log($"Environment · {conditions.Light}, {conditions.Weather}, {conditions.Temperature}, {conditions.Gravity:0.##} G, " +
                    $"{conditions.Atmosphere} atmosphere, wind force {conditions.Wind}" +
                    (conditions.WindDirection is { } direction ? $" {direction}." : "."));
            foreach (var unit in roster.Units)
            {
                unit.WindMoveOnly = conditions.WindUnderMinimum(unit);
                unit.FireExposure = false;
                if (!unit.Airborne && !unit.OnBridgeDeck && (conditions.At(unit.Position) & EnvironmentalHex.CorrosivePool) != 0)
                    ApplyCorrosion(unit, unit.Position, 1);
            }
        }

        internal void ResolveEnvironmentMovement(MovementPlan plan)
        {
            if (Environment is not { Enabled: true } conditions || plan.CommittedMode == MovementMode.Standstill) return;
            var unit = plan.Unit;
            if (plan.Mode == MovementMode.Jump || plan.IsFlight)
            {
                if ((!plan.IsFlight || plan.FlightDestination?.Altitude == null) && !plan.DestinationBridgeLevel.HasValue)
                    ReadHazard(unit, plan.Destination, conditions.At(plan.Destination), 0, false);
            }
            else
            {
                for (int i = 1; i < plan.LockedPath.Count; i++)
                {
                    if (plan.HasBridgeRouting && !plan.IsSwimming && plan.LockedBridge[i].Altitude.HasValue) continue;
                    Hex from = plan.LockedPath[i - 1], to = plan.LockedPath[i];
                    var before = conditions.At(from);
                    int cost = 2;
                    if (!plan.IsSwimming) GroundMovement.TryUnitCost(roster.Map[from], roster.Map[to], unit, out cost);
                    ReadHazard(unit, to, conditions.At(to), cost, (before & EnvironmentalHex.CorrosivePool) != 0);
                }
            }
        }

        private void ReadHazard(UnitState unit, Hex point, EnvironmentalHex zone, int cost, bool fromPool)
        {
            if ((zone & EnvironmentalHex.CorrosivePool) != 0) ApplyCorrosion(unit, point, (fromPool ? 0 : 1) + cost / 2);
            if ((zone & EnvironmentalHex.Fire) == 0 || unit.FireExposure ||
                unit.Definition.Profile is not { } profile || profile.HasAbility("FR")) return;
            unit.FireExposure = true;
            Log($"{BattleDamage.Name(unit)} crosses fire at {point.ToOffset()} · " +
                (unit.TracksHeat ? "+1 heat in End." : "1 damage."));
            if (!unit.TracksHeat) damage.RecordHazard(unit, 1);
        }

        private void ResolveDismountHazard(UnitState passenger, Hex hex)
        {
            if (Environment is { Enabled: true } conditions) ReadHazard(passenger, hex, conditions.At(hex), 0, false);
        }

        private void ApplyCorrosion(UnitState unit, Hex point, int amount)
        {
            if (amount <= 0 || unit.Lethal || unit.Definition.Profile is not { } profile) return;
            int damagePoints = amount * (profile.Kind == UnitKind.BattleMech || profile.HasAbility("SEAL") ? 1 : 2);
            Log($"{BattleDamage.Name(unit)} corrosive pool at {point.ToOffset()} · {amount} exposure, {damagePoints} damage.");
            damage.RecordHazard(unit, damagePoints, System.Math.Min(2, GroundMovement.WaterDepth(roster.Map[point], profile)));
        }

        internal void ApplyGravityMovement(MovementPlan plan, int normal)
        {
            var unit = plan.Unit;
            if (Environment is not { Enabled: true, Gravity: < 1 } || unit.Definition.Profile?.IsInfantry != false) return;
            if (plan.LockedCost <= normal)
            {
                unit.GravityOveruse = 0;
                return;
            }
            unit.GravityOveruse++;
            Log($"{BattleDamage.Name(unit)} low gravity · {plan.LockedCost}″ vs normal {normal}″ · consecutive overload {unit.GravityOveruse}.");
            if (unit.GravityOveruse != 3) return;
            unit.UpdateReadout(unit.Readout.Armor, unit.Readout.Structure, critical: CriticalKind.Movement);
            Log($"{BattleDamage.Name(unit)} suffers an automatic MP hit from gravity stress.");
        }

        private void EndEnvironmentDamage()
        {
            if (Environment is not { Enabled: true } conditions) return;
            foreach (var unit in roster.Units)
            {
                if (unit.StationaryThisTurn) unit.GravityOveruse = 0;
                if (unit.Definition.Profile is not { IsInfantry: true } profile || unit.Airborne) continue;
                bool storm = conditions.Wind == 4 && !conditions.Sheltered(unit, roster.Map[unit.Position]);
                bool temperature = profile.Kind == UnitKind.ConventionalInfantry && Number % 5 == 0 &&
                    conditions.Temperature != BattlefieldTemperature.Normal;
                if (!storm && !temperature) continue;
                int points = (storm ? 1 : 0) + (temperature ? 1 : 0);
                Log($"{BattleDamage.Name(unit)} environment damage {points} (storm {(storm ? 1 : 0)}, extreme temperature {(temperature ? 1 : 0)}).");
                damage.RecordHazard(unit, points);
            }
        }

        private void EnvironmentalBlast(Hex point, int radius, int points, int outer = 0)
        {
            if (Environment is not { Enabled: true, FireRules: true } conditions) return;
            var map = roster.Map;
            for (int row = 0; row < map.Height; row++)
            for (int column = 0; column < map.Width; column++)
            {
                var cell = Hex.FromOffset(column, row);
                int distance = point.Distance(cell);
                if (distance > radius) continue;
                int damagePoints = distance <= 1 ? points : outer;
                if (damagePoints >= 4 && conditions.Extinguish(cell))
                    Log($"Blast extinguished fire at {cell.ToOffset()}.");
                else if (damagePoints > 0)
                    conditions.AttackTerrain(map, cell, Number, CombatD6, (message, detail) => Log(message, detail: detail));
            }
        }

        private void ResolveEnvironmentalAttack(AttackResult result)
        {
            if (Environment is not { Enabled: true, FireRules: true } conditions || result.Declaration.Physical.HasValue ||
                result.Declaration.Target is not { } target || target.Airborne) return;
            var shot = result.Declaration.Weapon;
            if (shot.Mode == WeaponMode.Inferno && result.Hits > 0 && !shot.SubmergedTarget)
                conditions.AttackTerrain(roster.Map, target.Position, Number, CombatD6, (message, detail) => Log(message, detail: detail), inferno: true);
            if (shot.CoverHex is not { } cover) return;
            foreach (var roll in result.Rolls)
            {
                if (roll.Hit || roll.TargetNumber - roll.First - roll.Second is not (1 or 2)) continue;
                int indirect = shot.Mode is WeaponMode.Indirect or WeaponMode.SemiGuidedIndirect ? 1 : 0;
                int ht = shot.HeatRating.Present ? -2 : 0;
                conditions.AttackTerrain(roster.Map, cover, Number, CombatD6, (message, detail) => Log(message, detail: detail),
                    modifier: indirect + ht, modifierSource: $"weapon (IF {indirect:+0;-0;0}, HT {ht:+0;-0;0})");
                break;
            }
        }
    }
}
