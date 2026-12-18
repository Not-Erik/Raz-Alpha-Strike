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

        [SerializeField] private string id, name, variant, shortDamage, mediumDamage, longDamage, network;
        [SerializeField] private int groundMove, jumpMove, swimMove, pv, skill, size, tmm, overheat, armor, structure;
        [SerializeField] private bool jumpCapable;
        [SerializeField] private float cargoConvertedToInfantry;
        [SerializeField] private UnitKind kind;
        [SerializeField] private GroundMotive motive;
        [SerializeField] private SpecialMunitions munitions;
        [SerializeField] private Tag[] sua, spa;

        internal static UnitDefinition Load(string resource = "PrototypeAtlas")
        {
            var asset = Resources.Load<TextAsset>(resource);
            if (asset == null) throw new InvalidOperationException($"Missing prototype unit definition {resource}.");
            var data = JsonUtility.FromJson<PrototypeUnitData>(asset.text);
            var profile = new UnitProfile(data.variant, data.kind, true, data.pv, data.skill, data.size, data.tmm,
                data.shortDamage, data.mediumDamage, data.longDamage, data.overheat, data.armor, data.structure,
                Convert(data.sua), Convert(data.spa), data.motive);
            return new UnitDefinition(data.id, data.name, data.groundMove, profile, jumpMove: data.jumpCapable ? data.groundMove : data.jumpMove,
                cargoConvertedToInfantry: (decimal)data.cargoConvertedToInfantry, munitions: data.munitions, network: data.network, swimMove: data.swimMove > 0 ? data.swimMove : null);
        }

        private static AbilityTag[] Convert(Tag[] tags) =>
            tags == null ? Array.Empty<AbilityTag>() : Array.ConvertAll(tags, tag => new AbilityTag(tag.code, tag.explanation));
    }
}
