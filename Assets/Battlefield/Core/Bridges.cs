using System;
using System.Collections.Generic;

namespace AlphaStrike.Battlefield
{
    public enum BridgeRoutePreference { Auto, Deck, Below }

    public readonly struct BridgeAccess
    {
        public Hex Deck { get; }
        public Hex Approach { get; }
        public bool Roof { get; }

        public BridgeAccess(Hex deck, Hex approach, bool roof = false)
        {
            Deck = deck;
            Approach = approach;
            Roof = roof;
        }
    }

    public sealed class BattlefieldBridge : BattlefieldStructure
    {
        public int DeckLevel { get; }
        public int MaximumSize => Math.Min(Cf, 4);
        public IReadOnlyList<BridgeAccess> Accesses { get; }

        public BattlefieldBridge(string name, int construction, int deckLevel, IReadOnlyList<Hex> footprint,
            params BridgeAccess[] accesses) : base(name, footprint, construction, 1, 10)
        {
            if (accesses == null || accesses.Length == 0)
                throw new ArgumentException("A bridge needs at least one authored entrance.", nameof(accesses));
            DeckLevel = deckLevel;
            Accesses = Array.AsReadOnly((BridgeAccess[])accesses.Clone());
        }

        public bool HasClearance(int baseLevel, int unitHeight) => Collapsed || baseLevel >= DeckLevel ||
            (long)baseLevel + unitHeight <= DeckLevel;

        internal bool Connects(Hex deck, Hex approach, bool roof)
        {
            foreach (var access in Accesses)
                if (access.Deck.Equals(deck) && access.Approach.Equals(approach) && access.Roof == roof) return true;
            return false;
        }
    }
}
