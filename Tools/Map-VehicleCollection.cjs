// Generate a private cosmetic crosswalk from the immutable local MekBay snapshot.
const fs = require("node:fs");
const path = require("node:path");
const [catalogPath, preparedFolder, auditPath] = process.argv.slice(2);
if (!catalogPath || !preparedFolder || !auditPath) throw new Error("Usage: node Map-VehicleCollection.cjs catalog.json Prepared audit.json");
const catalog = JSON.parse(fs.readFileSync(catalogPath, "utf8"));
// Longest miniature span in tabletop mm. Tonnage and role inform substitutes.
const specs = [
    ["saladin", "h", 29, 35, "ac", /^saladin /],
    ["civilian-bus", "w", 32, 12, "civilian", /civilian.*bus|^bus$/, 1],
    ["hetzer", "w", 29, 40, "lrm", /^hetzer /, 0, true],
    ["bratzk-cargo-truck", "w", 28, 10, "cargo", /bratzk/, 1],
    ["car-transporter", "w", 37, 20, "cargo", /car transporter/, 1],
    ["manticore", "t", 34, 60, "", /^manticore /],
    ["srm-carrier", "t", 34, 60, "srm", /^(?:heavy )?srm carrier$/],
    ["mobile-hq", "w", 31, 12, "command", /^mobile headquarter|^mobile hq/],
    ["double-decker-bus", "w", 34, 16, "civilian", /double.decker bus/, 1],
    ["yellow-jacket", "v", 37, 30, "ac", /^yellow jacket/],
    ["schrek-ppc-carrier", "t", 37, 80, "ppc", /^schrek.*ppc carrier/],
    ["igor-gunship", "v", 37, 40, "ac", /^igor /],
    ["civilian-cargo-truck", "w", 33, 15, "cargo", /civilian cargo truck/, 1],
    ["lrm-carrier", "t", 34, 60, "lrm", /^(?:heavy )?lrm carrier$/],
    ["pegasus", "h", 29, 35, "srm", /^pegasus scout hover/, 0, true],
    ["epona", "h", 32, 50, "lrm", /^epona /],
    ["mars", "t", 38, 100, "lrm", /^mars assault vehicle/],
    ["maxim", "h", 34, 50, "transport", /^maxim /],
    ["reclaimer-recovery-transport", "w", 37, 40, "engineering", /reclaimer recovery/, 1],
    ["scorpion", "t", 28, 25, "ac", /^(?:desert )?scorpion light tank/],
    ["scimitar", "h", 29, 35, "lrm", /^scimitar /],
    ["bulldog", "t", 34, 60, "", /^bulldog medium tank/],
    ["tanker-truck", "w", 36, 20, "cargo", /tanker truck/, 1],
    ["saracen", "h", 29, 35, "lrm", /^saracen /],
    ["demolisher", "t", 38, 80, "ac", /^demolisher /],
    ["behemoth-overlord-proxy", "t", 39, 100, "ac", /^behemoth (?:ii )?heavy tank/, 0, true],
    ["vedette-ac-turret-proxy", "t", 32, 50, "ac", /^vedette /, 0, true],
    ["hover-ambulance", "h", 29, 20, "civilian", /hover ambulance/, 1],
    ["striker", "w", 28, 35, "srm", /^striker light tank/],
    ["partisan-aa-proxy", "t", 37, 80, "aa", /^partisan /, 0, true],
    ["drillson", "h", 31, 50, "srm", /^drillson /],
    ["savannah-master", "h", 16, 5, "", /^savannah master/],
    ["oro", "t", 33, 60, "ac", /^oro heavy tank/],
    ["buffel-engineering-tank", "t", 37, 60, "engineering", /buffel/, 1],
    ["warrior", "v", 31, 21, "", /^warrior /, 0, true],
    ["apc-hover-field-gun", "h", 26, 20, "transport", /^heavy hover apc$/],
    ["apc-tracked-field-gun", "t", 26, 20, "transport", /^heavy tracked apc$/],
    ["apc-wheeled-field-gun", "w", 26, 20, "transport", /^heavy wheeled apc$/],
    ["foot-infantry", "f", 17],
    ["jump-infantry", "j", 19],
    ["motorized-infantry", "m", 21],
    ["mechanized-infantry-hover-field-gun", "h", 28],
    ["mechanized-infantry-tracked-field-gun", "t", 28],
    ["mechanized-infantry-wheeled-field-gun", "w", 28],
    ["vtol-infantry", "v", 29],
    ["union-dropship", "p", 102, 0, "", /^union(?:-x| c)?$/, 7],
    ["leopard-dropship", "a", 84, 0, "", /^leopard(?: cv)?$/, 3],
    ["deployed-artillery", "", 27, 0, "", null, 1]
].map(([name, motive, spanMm, tons, role, exact, objectHexes = 0, proxy = false]) =>
    ({ key: "vehicle-pack-" + name, motive, spanMm, tons, role, exact, objectHexes, proxy,
        infantry: name.includes("infantry") }));

const models = specs.filter(s => fs.existsSync(path.join(preparedFolder, s.key, "Prepared.json")));
const unmapped = [];
const entries = [];
const utility = new Set(["engineering", "civilian", "transport", "cargo", "command"]);
for (const v of catalog.variants) {
    const unit = v.metadata;
    const chassis = unit.chassis.toLowerCase();
    const motive = v.movement?.find(mode => mode.primary)?.mode;
    const type = v.unitClass;
    const add = (model, confidence, reason) => entries.push({
        id: v.id, chassis: unit.chassis, variant: unit.model, type, motive,
        key: model.key, confidence, reason, implementationBlock: v.implementationBlock ?? null
    });
    const missing = reason => unmapped.push({id: v.id, chassis: unit.chassis, variant: unit.model, type, motive, reason});
    if (type === "ConventionalInfantry") {
        const model = !/^beast infantry/.test(chassis) && models.find(s => s.infantry && s.motive === motive);
        if (model) add(model, "formation", "Compatible infantry movement and formation");
        else missing("No corresponding infantry formation");
        continue;
    }
    if (type === "SpheroidDropShip" || type === "AerodyneDropShip") {
        const model = models.find(s => s.motive === motive && s.exact?.test(chassis));
        if (model) add(model, unit.model ? "review" : "exact", "Matched DropShip family for display and scenario props");
        else missing("No matching DropShip prop");
        continue;
    }
    if (type === "BattleArmor" || type === "IndustrialMech") {
        missing("Neither pack contains the correct unit silhouette");
        continue;
    }
    if (!["CombatVehicle", "SupportVehicle", "Vtol"].includes(type)) continue;
    const candidates = models.filter(s => !s.infantry && s.tons && s.motive === motive &&
        v.movement.every(move => move.mode === motive));
    const exact = candidates.find(s => s.exact?.test(chassis));
    const has = pattern => v.card?.specials?.some(ability => pattern.test(ability));
    const equipment = (unit.comp ?? []).map(item => String(item.n ?? "").toLowerCase());
    const weapon = pattern => equipment.some(item => pattern.test(item) && !item.includes("ammo"));
    if (exact) {
        const mismatchedWeapon = exact.role === "lrm" && !has(/^(LRM|IF)/) && !weapon(/lrm/) ||
            exact.role === "ac" && !has(/^AC/) && !weapon(/autocannon|ac\//) ||
            exact.role === "ppc" && !weapon(/ppc/);
        add(exact, exact.proxy || mismatchedWeapon ? "review" : "exact",
            exact.proxy ? "Chassis-family sculpt uses documented proxy or assembly" :
                mismatchedWeapon ? "Matching family with a differing weapon configuration" : "Exact family and motive");
        continue;
    }
    if (!candidates.length || !Number.isFinite(unit.tons) || unit.tons <= 0) {
        missing("No model for primary/secondary movement combination or no tonnage");
        continue;
    }
    const role = /engineer|recovery|repair|bulldozer/.test(chassis) || has(/^(ENG|RLG)/) ? "engineering" :
        /ambulance|bus|passenger|civilian/.test(chassis) || has(/^MASH/) ? "civilian" :
        /apc|infantry transport|infantry fighting/.test(chassis) || has(/^IT[0-9]/) ? "transport" :
        /cargo|tanker|tractor|trailer/.test(chassis) || has(/^CT[0-9]/) && type === "SupportVehicle" ? "cargo" :
        /headquarters|command/.test(chassis) || has(/^MHQ/) ? "command" :
        /aa |anti.air|air defense/.test(chassis) || has(/^FLK/) ? "aa" :
        has(/^LRM/) || weapon(/lrm/) ? "lrm" :
        has(/^SRM/) || weapon(/srm/) ? "srm" :
        weapon(/ppc/) ? "ppc" : has(/^AC/) || weapon(/autocannon|ac\//) ? "ac" : "";
    const compatible = candidates.filter(s => utility.has(role) ? s.role === role : !utility.has(s.role))
        .filter(s => Math.abs(Math.log(s.tons / unit.tons)) <= Math.log(2.7));
    const score = s => Math.abs(Math.log(s.tons / unit.tons)) * 3 + (s.role === role ? 0 : 1) +
        (s.proxy ? .08 : 0) + (unit.role === "Scout" && s.tons > 35 ? .5 : 0) +
        (unit.role === "Juggernaut" && s.tons < 50 ? .5 : 0);
    compatible.sort((a, b) => score(a) - score(b) || a.key.localeCompare(b.key, "en"));
    if (!compatible.length) { missing("No compatible weight and silhouette with the same motive"); continue; }
    const best = compatible[0];
    add(best, score(best) > 1.45 ? "review" : "substitute", "Same motive. " + unit.tons + "t vs " + best.tons +
        "t reference. " + (role || "general") + " to " + (best.role || "general") + ".");
}
const generic = models.find(s => s.key === "vehicle-pack-foot-infantry");
if (generic) entries.push({id: "alphastrike:generic-rifle-infantry", key: generic.key,
    type: "ConventionalInfantry", motive: "f", confidence: "formation", reason: "Generic playable rifle formation"});
const write = (file, data) => fs.writeFileSync(file, JSON.stringify(data, null, 2) + "\n");
write(path.join(preparedFolder, "VehicleModels.json"), {entries: models.map(({key, motive, spanMm, objectHexes}) =>
    ({key, motive, spanMm, objectHexes}))});
write(path.join(preparedFolder, "VehicleMappings.json"), {version: 1, entries: entries.map(({id, key}) => ({id, key}))});
write(auditPath, {availableModels: models.length, entries, unmapped});
console.log("Prepared " + models.length + "/48 models, mapped " + entries.length + " variants; " + unmapped.length +
    " have no compatible representation.");
