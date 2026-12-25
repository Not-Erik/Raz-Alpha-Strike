"use strict";

// Reviewed visual relatives. The catalog records the donor chassis separately.
// A missing entry stays unresolved. Do not infer a silhouette from tonnage alone.
const relatives = {
    "Grand Dragon": "Dragon", "Dragon II": "Dragon", "Catapult II": "Catapult", "Daboku": "Mauler", "Katana (Crockett)": "Crockett",
    "Black Hawk (Standard)": "Black Hawk", "Koshi (Standard)": "Koshi",
    "Super-Wasp": "Wasp", "Super-Griffin": "Griffin", "SuburbanMech": "UrbanMech",
    "Locust IIC": "Locust", "Wolfhound IIC": "Wolfhound", "Commando IIC": "Commando",
    "Stinger IIC": "Stinger", "Clint IIC": "Clint", "Shadow Hawk IIC": "Shadow Hawk",
    "Guillotine IIC": "Guillotine", "Thunderbolt IIC": "Thunderbolt",
    "Hollander II": "Hollander", "Hollander III": "Hollander", "Rifleman II": "Rifleman",
    "Atlas II": "Atlas", "Atlas III": "Atlas", "Arctic Wolf II": "Arctic Wolf",
    "Raven II": "Raven", "Raven X": "Raven", "Stalker II": "Stalker",
    "OmniMarauder": "Marauder", "Phoenix Hawk 'Hammer Hawk'": "Phoenix Hawk",
    "Phoenix Hawk L 'Fenikkusu Taka'": "Phoenix Hawk", "Goshawk II": "Goshawk",
    "Incubus II": "Vixen", "Vulture Mk III": "Vulture", "Vulture Mk IV": "Vulture",
    "Mad Cat Mk II": "Mad Cat", "Mad Cat III": "Mad Cat", "Mad Cat Mk IV": "Mad Cat",
    "Mad Cat Mk IV PR": "Mad Cat", "Loki Mk II": "Loki", "Thor II": "Thor",
    "Ryoken II": "Ryoken", "Ryoken III": "Ryoken", "Ryoken III-XP": "Ryoken",
    "Wolverine II": "Wolverine", "Enforcer III": "Enforcer", "JagerMech III": "JagerMech",
    "Viking IIC": "Viking", "Hellhound II-P": "Hellhound", "Kodiak II": "Kodiak",
    "Hatamoto-Godai": "Hatamoto-Chi", "Hatamoto-Hi": "Hatamoto-Chi",
    "Hatamoto-Kaeru": "Hatamoto-Chi", "Hatamoto-Kaze": "Hatamoto-Chi",
    "Hatamoto-Ku": "Hatamoto-Chi", "Hatamoto-Mizo": "Hatamoto-Chi", "Hatamoto-Suna": "Hatamoto-Chi"
};

// Distinct chassis with comparable outlines and hardpoints. Check the candidate's
// own movement configuration and the weapon layout before using a donor.
const silhouettes = {
    "Axman": ["Hatchetman", /hatchet/i],
    "Nightsky": ["Hatchetman", /hatchet/i],
    "Mercury": ["Stinger", /laser/i],
    "Venom": ["Spider", /laser/i],
    "Falcon": ["Stinger", /laser/i],
    "Whitworth": ["Trebuchet", /lrm|srm/i],
    "Hammerhands": ["Rifleman", /ac\/|autocannon/i],
    "Mongoose": ["Stinger", /laser/i],
    "Talon": ["Panther", /ppc/i],
    "Salamander": ["Longbow", /lrm/i],
    "Bombardier": ["Archer", /lrm/i],
    "Gunslinger": ["Devastator", /gauss/i],
    "Apollo": ["Catapult", /lrm/i],
    "Hellstar": ["Warhammer IIC", /ppc/i]
};

function visualFor(row, variants, exact) {
    if (row.exact) return row;
    const donor = exact.get(relatives[row.chassis] ?? silhouettes[row.chassis]?.[0]);
    const biped = variants.every(v => v.metadata.moveType === "Biped");
    const close = donor && row.tons > 0 && Math.max(row.tons, donor.tons) / Math.min(row.tons, donor.tons) <= 1.5;
    const weapons = variants.flatMap(v => v.metadata.comp ?? []).filter(w => w.l && w.d != null);
    const plausible = !silhouettes[row.chassis] || weapons.some(w => silhouettes[row.chassis][1].test(w.n));
    const candidate = biped && close && plausible ? donor : null;
    const reason = !biped ? "No matching non-biped miniature" : candidate ?
        (relatives[row.chassis] ? "Related chassis with compatible silhouette" : "Reviewed silhouette and weapon layout") :
        "No verified matching chassis or suitable silhouette";
    const result = { ...row, assetId: candidate?.assetId ?? null, assetChassis: candidate?.chassis ?? null,
        assetPath: candidate?.assetPath ?? null, exact: false, exactAssetIds: [], reason,
        confidence: candidate ? "moderate" : "unresolved" };
    // Geometry measurements from the old donor cannot be applied to a different sculpt.
    for (const key of ["scale", "ground", "supportRadius", "footprintRadius"]) delete result[key];
    return result;
}

function review(rows, catalog, assets) {
    const exact = new Map(rows.filter(row => row.exact).map(row => [row.chassis, row]));
    const byId = new Map(assets.map(asset => [asset.assetId, asset]));
    const units = new Map(catalog.variants.map(v => [v.id, v]));
    const covered = new Set();
    const industrial = new Map();
    for (const variant of catalog.variants) {
        if (variant.unitClass !== "IndustrialMech") continue;
        if (!industrial.has(variant.chassisId)) industrial.set(variant.chassisId, {
            chassisId: variant.chassisId, chassis: variant.metadata.chassis,
            weightClass: variant.metadata.weightClass, tons: variant.metadata.tons, variants: []
        });
        industrial.get(variant.chassisId).variants.push(variant.id);
    }
    const reviewed = [...rows.filter(row => !industrial.has(row.chassisId)), ...industrial.values()].map(row => {
        const variants = row.variants.map(id => units.get(id));
        if (variants.some(v => !v || v.chassisId !== row.chassisId || covered.has(v.id)))
            throw new Error("Stale or duplicate mech mapping: " + row.chassis);
        for (const variant of variants) covered.add(variant.id);
        const result = variants[0].unitClass === "IndustrialMech" ? { ...row, exact: false } :
            visualFor(row, variants, exact);
        if (result.assetId && !byId.has(result.assetId)) throw new Error("Missing sculpt: " + row.chassis);
        const choices = (row.exactAssetIds ?? []).map(id => byId.get(id)).filter(Boolean);
        const alternate = choices.find(a => /cplt-k2|lct-1v/i.test(a.modelPath));
        if (alternate) {
            const usesAlternate = row.chassis === "Catapult"
                ? v => (v.metadata.comp ?? []).some(w => /PPC/.test(w.n) && /^(LA|RA)$/.test(w.l))
                : v => (v.metadata.comp ?? []).some(w => /Machine Gun|LRM|SRM|Magshot|Rocket Launcher/.test(w.n) && /^(LA|RA)$/.test(w.l));
            result.variantAssets = variants.filter(usesAlternate).map(v => ({ id: v.id, assetId: alternate.assetId }));
        }
        return result;
    });
    if (catalog.variants.some(v => v.unitClass === "BattleMech" && !covered.has(v.id)))
        throw new Error("Incomplete chassis index. Refresh the source mapping first.");
    // Keep reviewed matches. Additional donors must be installed, exact BattleMech sculpts.
    const donors = reviewed.filter(row => row.exact && byId.get(row.assetId)?.spanMm === 0);
    if (!donors.length) throw new Error("No installed BattleMech donors");
    for (const row of reviewed) {
        if (row.assetId) continue;
        const target = units.get(row.variants[0]);
        const rank = donor => {
            const sample = units.get(donor.variants[0]);
            return [Math.abs(target.card.SZ - sample.card.SZ),
                Number(target.metadata.techBase !== sample.metadata.techBase),
                Number(target.metadata.moveType !== sample.metadata.moveType),
                Number(target.metadata.role !== sample.metadata.role),
                Math.abs(target.metadata.tons - sample.metadata.tons)];
        };
        const choice = donors.slice().sort((left, right) => {
            const a = rank(left), b = rank(right);
            for (let i = 0; i < a.length; i++) if (a[i] !== b[i]) return a[i] - b[i];
            return left.chassisId < right.chassisId ? -1 : left.chassisId > right.chassisId ? 1 : 0;
        })[0];
        row.assetId = choice.assetId;
        row.assetChassis = choice.chassis;
        row.confidence = "substitute";
        row.reason = "Shared BattleMech sculpt by size, technology base, stance, role and tonnage";
    }
    return reviewed;
}

module.exports = review;

if (require.main === module) {
    const fs = require("node:fs");
    const [source, catalogPath, painterPath, destination] = process.argv.slice(2);
    if (!destination) throw new Error("Usage: node Review-MechMappings.cjs GameplayMappings.json catalog.json PaintingChassis.json output.json");
    const read = file => JSON.parse(fs.readFileSync(file, "utf8").replace(/^\uFEFF/, ""));
    const rows = review(read(source).entries, read(catalogPath), read(painterPath).entries);
    const entries = rows.map(({chassisId, chassis, weightClass, assetId, assetChassis, exact, confidence, variants,
        exactAssetIds, variantAssets, reason}) => ({chassisId, chassis, weightClass, assetId, assetChassis, exact,
        confidence, variants, exactAssetIds, variantAssets, reason}));
    fs.writeFileSync(destination, JSON.stringify({version: 1, entries}, null, 2) + "\n");
}
