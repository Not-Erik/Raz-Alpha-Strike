using System;

namespace AlphaStrike.Battlefield
{
    public sealed partial class BattleTurn
    {
        public event Action<BattlefieldBridge> BridgeChanged;

        private bool ReduceConstruction(BattlefieldStructure structure, int points, string source)
        {
            if (structure == null || structure.Collapsed || points <= 0) return false;
            int prior = structure.Cf;
            structure.Cf = Math.Max(0, prior - points);
            Log($"{structure.Name} CF {prior} → {structure.Cf}.",
                detail: $"{source}: {prior} CF − {points} structural damage → {structure.Cf}; excess {Math.Max(0, points - prior)}.");
            return true;
        }

        internal void ResolveBridgeMovement(MovementPlan plan)
        {
            if (!plan.Unit.OnBridgeDeck || plan.CommittedMode == MovementMode.Standstill ||
                roster.Map.LiveBridgeAt(plan.Unit.Position) is not { } bridge) return;
            var unit = plan.Unit;
            int size = unit.Definition.Profile?.Size ?? 1;
            Log(null, detail: $"{BattleDamage.Name(unit)} on {bridge.Name}: size {size}, deck level {bridge.DeckLevel}, CF {bridge.Cf} supports size {bridge.MaximumSize}.");
            if (size <= bridge.MaximumSize) return;
            DamageBridge(bridge, bridge.Cf, $"overload: size {size} exceeds capacity {bridge.MaximumSize}", immediate: true);
            FlushStructuralEffects();
        }

        private void DamageBridge(BattlefieldBridge bridge, int points, string source, bool immediate = false)
        {
            if (!ReduceConstruction(bridge, points, source)) return;
            if (bridge.Collapsed)
            {
                Log($"{bridge.Name} deck collapses.", detail: "Underlying terrain and water depth remain unchanged.");
                var effects = immediate ? immediateStructuralDamage : damage;
                foreach (var unit in roster.Units)
                {
                    if (!unit.OnBridgeDeck || roster.Map.BridgeAt(unit.Position) != bridge) continue;
                    var tile = roster.Map[unit.Position];
                    unit.BridgeDeckLevel = null;
                    int landing = GroundMovement.Level(tile, unit.Definition.Profile);
                    if (!GroundMovement.CanOccupy(tile, unit.Definition.Profile))
                    {
                        Log($"{BattleDamage.Name(unit)} falls from {bridge.Name} into prohibited terrain.",
                            detail: $"Deck {bridge.DeckLevel} → underlying {landing}; automatic destruction.");
                        effects.QueueStructuralDestruction(unit);
                    }
                    else
                    {
                        int height = Math.Max(0, bridge.DeckLevel - landing);
                        int fall = (height + 2) / 3;
                        Log($"{BattleDamage.Name(unit)} falls from {bridge.Name} for {fall} damage.",
                            detail: $"Deck {bridge.DeckLevel} → landing {landing}; {height} vertical inches ÷ 3, rounded up = {fall}.");
                        effects.RecordHazard(unit, fall, Math.Min(2, unit.WaterDepthOn(tile)));
                    }
                }
                roster.BuildingCollapsed();
            }
            BridgeChanged?.Invoke(bridge);
        }
    }
}
