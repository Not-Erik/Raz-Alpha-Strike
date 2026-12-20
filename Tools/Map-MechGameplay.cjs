#!/usr/bin/env node
"use strict";

const fs = require("node:fs");
const path = require("node:path");

const [catalogPath, geometryPath, mappingPath, reportPath, evidencePath] = process.argv.slice(2);
if (!reportPath) throw new Error("Usage: node Tools/Map-MechGameplay.cjs catalog.json geometry.json mapping.json report.csv [evidence.json]");
const json = file => JSON.parse(fs.readFileSync(file, "utf8").replace(/^\uFEFF/, ""));
const catalog = json(catalogPath);
const geometry = json(geometryPath).models;
const evidence = evidencePath ? json(evidencePath) : {};
const norm = s => String(s ?? "").normalize("NFKD").toLowerCase().replace(/[^a-z0-9]/g, "");
const weightClasses = ["Ultra Light", "Light", "Medium", "Heavy", "Assault", "Super Heavy"];
const mmPerUnit = 25.4 / 0.775;
const baseMm = .12 * mmPerUnit;
const median = a => {
    const values = a.filter(Number.isFinite).sort((x, y) => x - y);
    const middle = values.length >> 1;
    return values.length ? (values[middle] + values[(values.length - 1) >> 1]) / 2 : null;
};
const unique = a => Array.from(new Set(a.filter(Boolean)));
const classes = new Map(catalog.chassis.filter(c => c.unitClass === "BattleMech")
    .map(c => [c.id, { id: c.id, name: c.name, variants: [], exact: [], aliases: [] }]));
const byName = new Map();
const byCode = new Map();
function add(map, key, chassis) {
    if (!key) return;
    if (!map.has(key)) map.set(key, new Set());
    map.get(key).add(chassis);
}
for (const chassis of classes.values()) add(byName, norm(chassis.name), chassis);
for (const v of catalog.variants) {
    const chassis = classes.get(v.chassisId);
    if (!chassis) continue;
    chassis.variants.push(v);
    add(byName, norm(v.metadata.chassis), chassis);
    const code = norm(v.metadata.model);
    if (code.length >= 4 && /[a-z]/.test(code) && /[0-9]/.test(code)) add(byCode, code, chassis);
}

// Designation prefixes for local filenames labelled with sculpt revisions.
// A prefix only binds when the named chassis exists uniquely in the source catalog.
const namedCodes = {
    ach:"Hankyu", adr:"Puma", anv:"Anvil", arc:"Archer", arw:"Arctic Wolf", bj:"Blackjack",
    bkl:"Black Lanner", bkp:"Viper", bkx:"BattleAxe", bl6:"Black Knight", cda:"Cicada",
    cgr:"Charger", cjr:"Hellhound", cln:"Chameleon", clnt:"Clint", cog:"Cougar", com:"Commando",
    crd:"Crusader", cts:"Cestus", drg:"Dragon", dwf:"Daishi", ebj:"Cauldron-Born",
    exe:"Gladiator", gar:"Man O' War", gdl:"Grendel", hbr:"Loki", hlf:"Hellfire",
    hnt:"Nobori-nin", icf:"Fenris", inc:"Vixen", jvn:"Javelin", kdk:"Kodiak", ktf:"Kingfisher",
    lbk:"Linebacker", lnc25:"Lancelot", mdd:"Vulture", mlx:"Koshi", nct:"Nova Cat", ntg:"Night Gyr",
    nva:"Black Hawk", osp:"Osprey", piranha:"Piranha", scr:"Ryoken", sdc:"Sunder", smn:"Thor",
    snv:"Supernova", stn:"Sentinel", twf:"Mad Cat", vlk:"Valkyrie", vpe:"Goshawk", vpr:"Dragonfly",
    whk:"Masakari", wlf:"Wolfhound", wsp:"Wasp"
};
const manualNames = {
    behemothstonerhinofreestandingrepaired:"Stone Rhino", behemothstonerhinoposedrepaired:"Stone Rhino",
    bloodaspdvariantposed:"Star Adder", championcfreestanding:"Champion", championcposed:"Champion",
    novabhkuofreestanding:"Black Hawk-KU", urbanmechiicumiichashkefreestanding:"UrbanMech IIC"
};
function single(values) { return values?.size === 1 ? [...values][0] : null; }
const iic = value => norm(value).includes("iic");
function matchModel(model) {
    const stem = path.posix.basename(model.modelPath), key = norm(stem);
    const selected = evidence.assets?.[stem]?.chassis;
    if (selected) return [classes.get(selected) ?? single(byName.get(norm(selected))), "manual asset evidence"];
    const specific = {
        as7d4:"Atlas", hbk4g10:"Hunchback", kgc0104:"King Crab", lct1e:"Locust", hlfprime4:"Hellfire",
        twfprime5:"Mad Cat", madiic5:"Marauder IIC", mad5a:"Marauder II",
        hbkiic4:"Hunchback IIC", hgniic4:"Highlander IIC", jr7iic4:"Jenner IIC",
        on1iic4:"Orion IIC", rfliic14:"Rifleman IIC", whmiic14:"Warhammer IIC",
        urbanmechiicumiichashkefreestanding:"UrbanMech IIC", urbanmechiicumiichashkeposed:"UrbanMech IIC"
    }[key] ?? manualNames[key];
    if (specific) {
        const known = single(byName.get(norm(specific)));
        if (known) return [known, "explicit sculpt designation"];
    }
    const prefix = norm(stem.split("-")[0]);
    const alias = single(byName.get(norm(namedCodes[prefix])));
    if (alias && iic(stem) === iic(alias.name)) return [alias, "chassis designation alias"];
    const direct = [...byName].filter(([name, set]) => name.length > 3 && key.startsWith(name) &&
        single(set) && iic(stem) === iic(single(set).name))
        .sort(([a], [b]) => b.length - a.length)[0];
    const suffix = [...byCode].filter(([code]) => key.startsWith(code) && /^\d*$/.test(key.slice(code.length)))
        .sort(([a], [b]) => b.length - a.length)[0];
    const code = suffix && single(suffix[1]);
    if (code && iic(stem) === iic(code.name)) return [code, "unique MekBay variant designation"];
    if (direct) return [single(direct[1]), "chassis name in source filename"];
    return [null, "no unambiguous chassis evidence"];
}

function distribution(variants, key) {
    const values = {};
    let total = 0;
    for (const variant of variants)
        for (const weapon of variant.metadata.comp ?? []) {
            if (!weapon.l || weapon.d == null || !["E", "M", "B", "A"].includes(weapon.t)) continue;
            const label = key(weapon);
            const quantity = Math.max(1, weapon.q || 1);
            values[label] = (values[label] ?? 0) + quantity;
            total += quantity;
        }
    return total ? Object.fromEntries(Object.entries(values).map(([k, n]) => [k, n / total])) : null;
}
const movement = v => [v.metadata.walk, v.metadata.run, v.metadata.jump, v.metadata.umu];
function profile(chassis, variants = chassis.variants) {
    const config = unique(variants.map(v => v.metadata.moveType).sort((a, b) =>
        variants.filter(v => v.metadata.moveType === b).length - variants.filter(v => v.metadata.moveType === a).length))[0];
    const weight = unique(variants.map(v => v.metadata.weightClass))[0];
    return {
        config, weight, tons: median(variants.map(v => v.metadata.tons)),
        placement: distribution(variants, weapon => weapon.l),
        weapons: distribution(variants, weapon => weapon.t),
        movement: [0, 1, 2, 3].map(i => median(variants.map(v => movement(v)[i]))),
        silhouette: evidence.chassis?.[chassis.id]?.silhouette
    };
}
const assets = [];
const unmatched = [];
for (const model of geometry) {
    const [chassis, reason] = matchModel(model);
    if (!chassis) { unmatched.push({ model: model.modelPath, reason }); continue; }
    let variants = chassis.variants.filter(v => {
        const key = norm(v.metadata.model);
        const stem = norm(path.posix.basename(model.modelPath));
        return key.length > 3 && stem.startsWith(key) && /^\d*$/.test(stem.slice(key.length));
    });
    if (!variants.length) variants = chassis.variants;
    const candidate = { ...model, chassis, reason, profile: profile(chassis, variants) };
    chassis.exact.push(candidate);
    assets.push(candidate);
}
if (!assets.length) throw new Error("No model bindings could be established.");
const ordered = (a, b) => (a.modelPath.includes("/Collection/") - b.modelPath.includes("/Collection/")) ||
    (a.chassis.name.localeCompare(b.chassis.name)) || a.modelPath.localeCompare(b.modelPath);
for (const chassis of classes.values()) {
    chassis.exact.sort(ordered);
    chassis.profile = profile(chassis);
    chassis.aliases = unique([chassis.name, ...chassis.variants.map(v => v.metadata.chassis),
        ...chassis.variants.map(v => v.metadata.model).filter(code => single(byCode.get(norm(code))) === chassis)]);
}
function vectorDistance(a, b) {
    if (!a || !b) return null;
    return unique([...Object.keys(a), ...Object.keys(b)]).reduce((sum, i) => sum + Math.abs((a[i] || 0) - (b[i] || 0)), 0);
}
function score(target, model) {
    const p = model.profile;
    const silhouette = model.widths.concat(model.depths);
    const moves = target.movement.map((v, i) => v != null && p.movement[i] != null ? Math.abs(v - p.movement[i]) : null);
    return [
        target.config && p.config ? Number(target.config !== p.config) : null,
        target.silhouette ? vectorDistance(target.silhouette, silhouette) : null,
        vectorDistance(target.placement, p.placement),
        target.tons != null && p.tons != null ? Math.abs(target.tons - p.tons) : null,
        target.weight && p.weight && weightClasses.includes(target.weight) && weightClasses.includes(p.weight)
            ? Math.abs(weightClasses.indexOf(target.weight) - weightClasses.indexOf(p.weight)) : null,
        vectorDistance(target.weapons, p.weapons),
        moves.some(v => v != null) ? moves.reduce((x, y) => x + (y ?? 0), 0) : null
    ];
}
const compareEvidence = (a, b) => {
    for (let i = 0; i < a.length; i++) {
        if (a[i] === b[i]) continue;
        if (a[i] == null || b[i] == null) return a[i] == null ? 1 : -1;
        return a[i] - b[i];
    }
    return 0;
};
const fallbackTons = median([...classes.values()].map(c => c.profile.tons));
const documentaryHeights = { Atlas: [15.4, "BattleTech Universe p. 77 (reported on the BattleTech forum)"] };
const atlas = assets.find(asset => norm(asset.chassis.name) === "atlas");
const atlasHeight = atlas?.bodyHeight;
const heights = new Map();
for (const ch of classes.values()) {
    const supplied = evidence.chassis?.[ch.id];
    const documented = supplied?.meters > 0 && supplied?.source ? [supplied.meters, supplied.source] : documentaryHeights[ch.name];
    const tons = ch.profile.tons ?? median([...classes.values()].filter(c => c.profile.weight === ch.profile.weight).map(c => c.profile.tons)) ?? fallbackTons;
    const massHeight = 15.4 * Math.cbrt(tons / 100);
    const source = ch.exact[0];
    const configurationShapes = assets.filter(a => a.profile.config === ch.profile.config);
    const typicalRatio = median(configurationShapes.map(a => a.lod0Height / Math.cbrt(a.lod0Height * a.width * a.depth)));
    const atlasRatio = atlas ? atlas.lod0Height / Math.cbrt(atlas.lod0Height * atlas.width * atlas.depth) : null;
    const configFactor = typicalRatio && atlasRatio ? Math.max(.8, Math.min(1.2, typicalRatio / atlasRatio)) : 1;
    const estimate = source && atlasHeight ? .8 * massHeight + .2 * (15.4 * source.bodyHeight / atlasHeight)
        : massHeight * (.75 + .25 * configFactor);
    const estimation = source && atlasHeight ? "model height ratio and catalog tonnage"
        : "catalog tonnage and available configuration proportions";
    heights.set(ch.id, { meters: documented?.[0] ?? estimate,
        source: documented?.[1] ?? ("Estimated from " + (ch.profile.tons == null ?
            "catalog median tonnage and available configuration proportions" : estimation)),
        documented: !!documented });
}
const range = [...heights.values()].map(x => x.meters);
const smallest = Math.min(...range), tallest = Math.max(...range);
const anchors = [[smallest, 26]];
for (const [classification, mm] of [["Light", 29.5], ["Medium", 35.5], ["Heavy", 41.5], ["Assault", 46.5]]) {
    const meters = median([...classes.values()].filter(ch => ch.profile.weight === classification)
        .map(ch => heights.get(ch.id).meters));
    if (meters != null && meters > anchors.at(-1)[0] && meters < tallest) anchors.push([meters, mm]);
}
anchors.push([tallest, 50.8]);
function normalizeHeight(meters) {
    if (meters <= smallest) return 26;
    if (meters >= tallest) return 50.8;
    const next = anchors.findIndex(([reference]) => reference >= meters);
    const [low, lowMm] = anchors[next - 1];
    const [high, highMm] = anchors[next];
    return lowMm + (highMm - lowMm) * (meters - low) / (high - low);
}
const rows = [...classes.values()].map(chassis => {
    const height = heights.get(chassis.id);
    const totalMm = normalizeHeight(height.meters);
    const family = name => norm(name).replace(/iic$/, "");
    const alternatives = assets.filter(asset => family(asset.chassis.name) !== family(chassis.name));
    const ranked = (alternatives.length ? alternatives : assets).map(model => ({ model, score: score(chassis.profile, model) }))
        .sort((a, b) => compareEvidence(a.score, b.score) || ordered(a.model, b.model));
    const exact = chassis.exact[0];
    const model = exact ?? ranked[0].model;
    const measured = ranked[0].score;
    const names = ["body configuration", "silhouette", "weapon placement", "tonnage", "weight class", "armament", "movement"];
    const reasons = names.flatMap((name, i) => measured[i] == null ? [] : [name + "=" + Number(measured[i].toFixed(3))]);
    const missing = names.filter((_, i) => measured[i] == null);
    const confidence = exact ? "high" : measured[0] === 0 && measured[2] != null && measured[2] < .45 ? "moderate" : "low";
    const scale = (totalMm - baseMm) / mmPerUnit / model.bodyHeight;
    return {
        chassisId: chassis.id, chassis: chassis.name, weightClass: chassis.profile.weight ?? "",
        tons: chassis.profile.tons, assetId: model.assetId, assetChassis: model.chassis.name,
        assetPath: model.modelPath, exact: !!exact, confidence, totalMm, scale, aliases: chassis.aliases,
        variants: chassis.variants.map(v => v.id), heightSource: height.source, referenceMeters: height.meters,
        documentedHeight: height.documented, ground: model.ground, supportRadius: model.supportRadius * scale,
        footprintRadius: model.radius * scale,
        reason: exact ? model.reason : `Ranked by ordered differences (${reasons.join(", ")}). Missing evidence: ${missing.join(", ") || "none"}.`,
        exactAssetIds: chassis.exact.map(item => item.assetId)
    };
});
const id = name => single(byName.get(norm(name)))?.id ?? "";
const prototypes = { atlas: id("Atlas") };
const output = { version: 1, entries: rows, prototypes, unmatched };
fs.mkdirSync(path.dirname(mappingPath), { recursive:true });
const temp = mappingPath + ".tmp";
fs.writeFileSync(temp, JSON.stringify(output, null, 2) + "\n");
fs.renameSync(temp, mappingPath);
const columns = ["chassisId","chassis","weightClass","tons","assetChassis","assetId","assetPath","exact","confidence",
    "reason","heightSource","referenceMeters","totalMm","scale","supportRadius","footprintRadius"];
const csv = value => '"' + String(value ?? "").replace(/"/g, '""') + '"';
fs.writeFileSync(reportPath, [columns.join(","), ...rows.map(row => columns.map(k => csv(row[k])).join(","))].join("\n") + "\n");
console.log(JSON.stringify({ chassis:rows.length, exact:rows.filter(r=>r.exact).length,
    substitutes:rows.filter(r=>!r.exact).length, low:rows.filter(r=>r.confidence==="low").length,
    matchedAssets:assets.length, unmatched }, null, 2));
