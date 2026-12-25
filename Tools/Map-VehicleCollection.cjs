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

const installed = fs.existsSync(path.join(preparedFolder, "PaintingChassis.json")) ?
    new Set(JSON.parse(fs.readFileSync(path.join(preparedFolder, "PaintingChassis.json"), "utf8")).entries.map(a => a.chassisId)) : null;
const models = specs.filter(s => installed ? installed.has(s.key) : fs.existsSync(path.join(preparedFolder, s.key, "Prepared.json")));
// The imported shells have fixed hardpoints. A named hull can represent a refit,
// but a visible fixed gun, launcher rack or turret must make sense for that refit.
const approved = {
    "Hunter Light Support Tank": ["lrm-carrier", "lrm"],
    "Myrmidon Medium Tank": ["manticore", "ppc"],
    "Brutus Assault Tank": ["manticore", "ppc"],
    "Burke Defense Tank": ["manticore", "ppc"],
    "Auxiliary Defense Tank": ["scorpion", "gun"],
    "Po Heavy Tank": ["vedette-ac-turret-proxy", "gun"],
    "Marsden MBT": ["vedette-ac-turret-proxy", "gun"],
    "Patton Tank": ["vedette-ac-turret-proxy", "gun"],
    "Rommel Tank": ["vedette-ac-turret-proxy", "gun"],
    "Tokugawa Heavy Tank": ["vedette-ac-turret-proxy", "gun"],
    "Tiger Medium Tank": ["vedette-ac-turret-proxy", "gun"],
    "Schrek II-X PPC Carrier": ["schrek-ppc-carrier", "ppc"],
    "Desert Scorpion Light Tank": ["scorpion", "laser"],
    "Manticore II Heavy Tank": ["manticore", "ppc"],
    "Demolisher II Heavy Tank": ["demolisher", "gun"],
    "Behemoth II Heavy Tank": ["behemoth-overlord-proxy", "gun"],
    "Gladius Medium Hover Tank": ["saladin", "gun"],
    "Plainsman Medium Hovertank": ["pegasus", "srm"],
    "Harasser Missile Platform": ["pegasus", "srm"],
    "J. Edgar Light Hover Tank": ["pegasus", "srm"],
    "Condor Heavy Hover Tank": ["scimitar", "gun"],
    "Saracen Mk II HCV": ["saracen", "lrm"],
    "Winterhawk APC": ["apc", "small"],
    "Giggins APC": ["apc", "small"],
    "Anat APC": ["apc", "small"],
    "JI2A1 Attack APC": ["apc", "small"],
    "Blizzard Hover Transport": ["apc", "small"],
    "Saxon APC": ["apc", "small"],
    "Musketeer Hover Tank": ["scimitar", "gun"],
    "Falcon Hover Tank": ["drillson", "laser"],
    "Fulcrum Heavy Hovertank": ["drillson", "laser"],
    "Fulcrum Heavy HoverTank": ["drillson", "laser"],
    "Tyr Infantry Support Tank": ["drillson", "laser"],
    "Hipparch Cavalry Tank": ["drillson", "laser"],
    "Zephyr Hovertank": ["drillson", "laser"],
    "Maxim (I) Heavy Hover Transport": ["maxim", "srm"],
    "Maxim Mk II Transport": ["maxim", "srm"],
    "Maxim Flanker": ["maxim", "srm"],
    "Bandit Hovercraft": ["maxim", "srm"],
    "Bandit (C) Hovercraft": ["maxim", "srm"],
    "Svantovit Infantry Fighting Vehicle": ["maxim", "srm"],
    "Armored Personnel Carrier": ["apc", "small"],
    "Chi-Ha Infantry Combat Vehicle": ["apc", "small"],
    "Badger Tracked Transport": ["apc", "small"],
    "Badger (C) Tracked Transport": ["apc", "small"],
    "Maultier Hover APC": ["apc", "small"],
    "Browning Mobile HQ": ["mobile-hq", "command"],
    "Dunning Mobile Tactical Command Post": ["mobile-hq", "command"],
    "Büffel Engineering Support Vehicle VII": ["buffel-engineering-tank", "engineering"],
    "Büffel Engineering Support Vehicle VIII": ["buffel-engineering-tank", "engineering"],
    "Engineering Vehicle": ["buffel-engineering-tank", "engineering"],
    "BattleMech Recovery Vehicle": ["reclaimer-recovery-transport", "recovery"],
    "Heavy BattleMech Recovery Vehicle": ["reclaimer-recovery-transport", "recovery"],
    "RR-3 Recovery Vehicle": ["reclaimer-recovery-transport", "recovery"],
    "Hawk Moth Gunship": ["yellow-jacket", "gun"],
    "Pinto Attack VTOL": ["warrior", "lrm"],
    "Cavalry Attack Helicopter": ["warrior", "srm"],
    "Warrior Stealth Helicopter": ["warrior", "lrm"],
    "Donar Assault Helicopter": ["warrior", "srm"],
    "Strike Falcon Attack VTOL": ["warrior", "srm"],
    "Peregrine Attack VTOL": ["warrior", "srm"],
    "Yasha VTOL": ["yellow-jacket", "ppc"]
};

const families = {
    "Saladin Assault Hover Tank": ["saladin", "gun"],
    "Hetzer Wheeled Assault Gun": ["hetzer", "lrm"],
    "Manticore Heavy Tank": ["manticore", "ppc"],
    "SRM Carrier": ["srm-carrier", "srm"],
    "Mobile Headquarters": ["mobile-hq", "command"],
    "Yellow Jacket Gunship": ["yellow-jacket", "gun"],
    "Schrek PPC Carrier": ["schrek-ppc-carrier", "ppc"],
    "LRM Carrier": ["lrm-carrier", "lrm"],
    "Pegasus Scout Hover Tank": ["pegasus", "srm"],
    "Epona Pursuit Tank": ["epona", "srm"],
    "Mars Assault Vehicle": ["mars", "gun"],
    "Maxim Heavy Hover Transport": ["maxim", "srm"],
    "Scorpion Light Tank": ["scorpion", "gun"],
    "Scimitar Medium Hover Tank": ["scimitar", "gun"],
    "Bulldog Medium Tank": ["bulldog", "laser"],
    "Saracen Medium Hover Tank": ["saracen", "lrm"],
    "Demolisher Heavy Tank": ["demolisher", "gun"],
    "Behemoth Heavy Tank": ["behemoth-overlord-proxy", "gun"],
    "Vedette Medium Tank": ["vedette-ac-turret-proxy", "gun"],
    "Striker Light Tank": ["striker", "lrm"],
    "Partisan Heavy Tank": ["partisan-aa-proxy", "gun"],
    "Partisan Air Defense Tank": ["partisan-aa-proxy", "gun"],
    "Drillson Heavy Hover Tank": ["drillson", "laser"],
    "Savannah Master Hovercraft": ["savannah-master", "laser"],
    "Oro Heavy Tank": ["oro", "gun"],
    "Warrior Attack Helicopter": ["warrior", "gun"],
    "Heavy Hover APC": ["apc", "small"],
    "Heavy Tracked APC": ["apc", "small"],
    "Heavy Wheeled APC": ["apc", "small"]
};
const weapons = {
    gun: /AC\/|autocannon|gauss rifle|(?:^| )AC$|(?:^| )(?:medium|heavy) rifle|HAG\/|LB \d+-X AC|HVAC\//i,
    ppc: /PPC/i, laser: /laser/i, lrm: /\bLRM\b|MML|MRM/i, srm: /\bSRM\b|MML|MRM|ATM/i,
    small: /machine gun|(?:small|micro|medium).*laser|light AC\/5|SRM [24]\b|LRM 5\b|MML 3\b|AP Gauss Rifle/i
};
const fixed = new Set(["saladin", "hetzer", "lrm-carrier", "srm-carrier", "savannah-master", "apc"]);
const fronts = new Set(["warrior", "yellow-jacket", "saladin", "hetzer", "lrm-carrier", "srm-carrier"]);
const chassisOnly = new Set(["command", "engineering", "recovery"]);
const selected = new Map(models.map(s => [s.key.slice("vehicle-pack-".length), s]));
const choose = (name, motive) => selected.get(name === "apc" ?
    "apc-" + ({ h: "hover", w: "wheeled", t: "tracked" })[motive] + "-field-gun" : name);
const entries = [], unmapped = [];
for (const v of catalog.variants) {
    const unit = v.metadata, chassis = unit.chassis, type = v.unitClass;
    const motive = v.movement?.find(mode => mode.primary)?.mode;
    const add = (model, confidence, reason) => entries.push({
        id: v.id, chassis, variant: unit.model, type, motive, key: model.key,
        confidence, reason, implementationBlock: v.implementationBlock ?? null
    });
    const missing = reason => unmapped.push({id: v.id, chassis, variant: unit.model, type, motive, reason});
    if (type === "ConventionalInfantry") {
        const model = models.find(s => s.infantry && s.motive === motive);
        const gun = selected.get("deployed-artillery");
        if (/beast|branth|camel|horse|tariq|raxx|microlite|frogmen|sub platoon|submersible/i.test(chassis) ||
            /submarine|scuba|microlite/i.test(unit.moveType)) {
            missing("No mounted, submersible or microlite formation");
        } else if (gun && motive === "m" && /field artillery/i.test(chassis) &&
            (unit.comp ?? []).some(w => /^(?:Long Tom|Thumper|Sniper)(?: Cannon)?$/.test(w.n))) {
            add(gun, "substitute", "Display only. Motorized gun battery represented by deployed artillery");
        } else if (/field artillery|missile artillery/i.test(chassis) ||
            (unit.comp ?? []).some(w => /^(?:Arrow IV|Long Tom|Thumper|Sniper)(?: Cannon)?$/.test(w.n))) {
            missing("No suitable towed artillery or rocket battery");
        } else if (/field gun|field gunners/i.test(chassis) && !["w","t","h"].includes(motive)) {
            missing("No dismounted or motorized field gun crew");
        } else if (/^(?:mob|vip|(?:clan |comstar )?support person)$/i.test(chassis)) {
            missing("No civilian or individual figure");
        } else if (model) {
            add(model, "substitute", "Formation matches " + unit.moveType + " movement" +
                (/field gun|field gunners/i.test(chassis) ? " and field gun" : "; individual small arms vary"));
        } else missing("No corresponding infantry formation");
        continue;
    }
    if (type === "SpheroidDropShip" || type === "AerodyneDropShip") {
        const model = models.find(s => s.motive === motive && s.exact?.test(chassis.toLowerCase()));
        if (model) add(model, /^(?:Union|Leopard)$/.test(chassis) && !/Pocket Warship|PA-Class/.test(unit.model) ? "exact" : "substitute",
            "Display only. Matching DropShip hull and flight type");
        else missing("No matching DropShip prop");
        continue;
    }
    if (type === "BattleArmor") {
        const jump = selected.get("jump-infantry");
        if (jump) add(jump, "substitute", "Jump infantry proxy for Battle Armor");
        else missing("No jump infantry miniature");
        continue;
    }
    if (!["CombatVehicle", "SupportVehicle", "Vtol"].includes(type)) continue;
    if (!motive || !v.movement.every(move => move.mode === motive)) {
        missing("No compatible movement combination");
        continue;
    }
    const family = families[chassis];
    const [name, role] = family ?? approved[chassis] ?? [];
    const model = choose(name, motive);
    if (!model || model.motive !== motive || !unit.tons) {
        missing("No reviewed " + motive + " hull or missing tonnage");
        continue;
    }
    const guns = (unit.comp ?? []).filter(w => w.l && w.d != null && ["B","A","E","M"].includes(w.t) &&
        !/anti-missile system|machine gun array/i.test(w.n));
    const main = guns.filter(w => !/machine gun|flamer|narc/i.test(w.n));
    const relevant = role === "small" ? guns : main;
    const weapon = relevant.some(w => weapons[role]?.test(w.n));
    const turret = guns.some(w => /^(?:TU|FT|RT)/.test(w.l)) || v.card?.specials?.some(s => /^TUR/.test(s));
    const frontGun = relevant.some(w => weapons[role]?.test(w.n) && w.l === "FR");
    const sameMount = fronts.has(name) ? !turret && (frontGun || family && !fixed.has(name) && main.some(w => w.l === "FR")) :
        fixed.has(name) || chassisOnly.has(role) || turret;
    // The miniature has a turret. A forward-only layout is only a close fit for the same APC family.
    const compatibleApc = name !== "apc" || turret || family || chassis === "Armored Personnel Carrier";
    const weightRatio = Math.max(unit.tons, model.tons) / Math.min(unit.tons, model.tons);
    const sizeLimit = name === "apc" ? 2 : 1.8;
    const launcherOnGunHull = ["scorpion", "vedette-ac-turret-proxy", "bulldog", "demolisher", "partisan-aa-proxy"].includes(name) &&
        main.length > 0 && main.every(w => /lrm|srm|mrm|mml|arrow|rocket|thunderbolt/i.test(w.n));
    if ((!family && weightRatio > sizeLimit) || !sameMount || !compatibleApc || launcherOnGunHull ||
        (!chassisOnly.has(role) && !weapon && (!family || fixed.has(name) || model.proxy && name !== "warrior"))) {
        missing("Mismatched weight, armament or turret configuration");
        continue;
    }
    const proxy = model.proxy || name === "apc";
    const exact = family && (name === "hetzer" || !proxy) && (weapon || chassisOnly.has(role));
    add(model, exact ? "exact" : "substitute", exact ? "Chassis and movement match" :
        proxy ? "Documented proxy or compatible standalone APC hull" :
        family ? "Same hull with different armament" : "Reviewed " + motive + " silhouette with compatible " + role + " configuration");
}
// Preserve the reviewed pass above. Use the closest available formation or hull for the remaining records.
const pending = unmapped.splice(0);
const variantsById = new Map(catalog.variants.map(unit => [unit.id, unit]));
for (const row of pending) {
    const v = variantsById.get(row.id);
    const {chassis, motive, type} = row;
    let model, reason;
    if (type === "ConventionalInfantry") {
        model = models.find(s => s.infantry && s.motive === motive) ??
            selected.get(/motorized/i.test(v.metadata.moveType) ? "motorized-infantry" : "foot-infantry");
        reason = "Closest infantry formation for " + v.metadata.moveType;
    } else if (["CombatVehicle", "SupportVehicle", "Vtol"].includes(type)) {
        const movement = ({g: "h", r: "w"})[motive] ?? motive;
        const hulls = models.filter(s => !s.infantry && s.tons && s.motive === movement);
        const family = choose(families[chassis]?.[0], movement);
        const special = v.card.specials ?? [];
        const role = /repair|recovery|engineering|construction|bridge|miner|harvester|field repair/i.test(chassis) ? "engineering" :
            /ambulance|medical|bus|passenger/i.test(chassis) ? "civilian" :
            /command|headquarters/i.test(chassis) ? "command" :
            /cargo|truck|trailer|train|delivery|dump|tractor|tug|mover/i.test(chassis) ? "cargo" :
            /APC|infantry transport/i.test(chassis) || special.some(s => /^IT/.test(s)) ? "transport" :
            v.metadata.role === "Missile Boat" ? "lrm" : v.metadata.role === "Scout" ? "scout" : "combat";
        const score = hull => {
            const name = hull.key.slice("vehicle-pack-".length);
            const kind = hull.role || (name === "savannah-master" || name === "warrior" ? "scout" : "combat");
            const difference = Math.abs(Math.log2(Math.max(1, v.metadata.tons) / hull.tons));
            const similar = role === "combat" ? !hull.objectHexes && kind !== "transport" :
                kind === role || role === "scout" && /pegasus|scorpion|striker/.test(name);
            const turret = special.some(s => /^TUR/.test(s));
            const fixedMount = fixed.has(name) || fronts.has(name) || hull.objectHexes > 0;
            return difference + (similar ? 0 : 1.25) + (turret && fixedMount ? .4 : 0) +
                (role === "lrm" && kind === "srm" ? -.7 : 0);
        };
        model = family?.motive === movement ? family : hulls.sort((a, b) => score(a) - score(b))[0];
        reason = movement === motive ? "Shared " + role + " hull by mobility, tonnage and configuration" :
            "Locked display only. No " + motive + " model, using closest " + movement + " hull";
    }
    if (model) entries.push({...row, key: model.key, confidence: "substitute", reason,
        implementationBlock: v.implementationBlock ?? null});
    else unmapped.push(row);
}
const generic = models.find(s => s.key === "vehicle-pack-foot-infantry");
if (generic) entries.push({id: "alphastrike:generic-rifle-infantry", key: generic.key,
    type: "ConventionalInfantry", motive: "f", confidence: "exact", reason: "Generic playable rifle formation"});
const write = (file, data) => fs.writeFileSync(file, JSON.stringify(data, null, 2) + "\n");
if (!installed) write(path.join(preparedFolder, "VehicleModels.json"), {entries: models.map(({key, motive, spanMm, objectHexes}) =>
    ({key, motive, spanMm, objectHexes}))});
write(path.join(installed ? path.dirname(auditPath) : preparedFolder, "VehicleMappings.json"), {version: 1, entries: entries.map(({id, key}) => ({id, key}))});
write(auditPath, {availableModels: models.length, entries, unmapped});
console.log("Prepared " + models.length + "/48 models, mapped " + entries.length + " variants; " + unmapped.length +
    " have no compatible representation.");
