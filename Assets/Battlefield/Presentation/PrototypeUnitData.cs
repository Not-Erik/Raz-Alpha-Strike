using System;
using UnityEngine;

namespace AlphaStrike.Battlefield
{
    [Serializable]
    internal sealed class PrototypeUnitData
    {
        [Serializable] private sealed class Tag
        {
            public string code;
            public string explanation;
        }

        [SerializeField] private string id, name, variant, shortDamage, mediumDamage, longDamage;
        [SerializeField] private int groundMove, pv, skill, size, tmm, overheat, armor, structure;
        [SerializeField] private bool jumpCapable;
        [SerializeField] private Tag[] sua, spa;

        internal static UnitDefinition Load()
        {
            var asset = Resources.Load<TextAsset>("PrototypeAtlas");
            if (asset == null) throw new InvalidOperationException("Missing prototype Atlas definition.");
            var data = JsonUtility.FromJson<PrototypeUnitData>(asset.text);
            var profile = new UnitProfile(data.variant, UnitKind.BattleMech, true, data.pv, data.skill, data.size, data.tmm,
                data.shortDamage, data.mediumDamage, data.longDamage, data.overheat, data.armor, data.structure,
                Convert(data.sua), Convert(data.spa));
            return new UnitDefinition(data.id, data.name, data.groundMove, profile, jumpMove: data.jumpCapable ? data.groundMove : 0);
        }

        private static AbilityTag[] Convert(Tag[] tags) =>
            tags == null ? Array.Empty<AbilityTag>() : Array.ConvertAll(tags, tag => new AbilityTag(tag.code, tag.explanation));
    }
}
