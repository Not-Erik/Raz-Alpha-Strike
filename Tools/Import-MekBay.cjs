'use strict';

const assert = require('node:assert/strict');
const crypto = require('node:crypto');
const fs = require('node:fs');
const path = require('node:path');

const [input, output, archiveSha256, policyPath] = process.argv.slice(2);
assert.match(archiveSha256, /^[0-9a-f]{64}$/);
const schemaVersion = 3;
const calendar = JSON.parse(fs.readFileSync(path.join(__dirname, '../Assets/Battlefield/Presentation/Resources/MulEraCalendar.json'), 'utf8'));
const eraIndex = new Map(calendar.eras.map((era, index) => [era.id, { ...era, index }]));
const policy = JSON.parse(fs.readFileSync(policyPath, 'utf8').replace(/^\uFEFF/, ''));
assert(Number.isSafeInteger(policy.latestIntroductionYear) && policy.latestIntroductionYear > 0 &&
    policy.latestIntroductionYear <= 2147483647, 'Policy requires a positive latestIntroductionYear');
assert(Array.isArray(policy.allowedUnitClasses) && policy.allowedUnitClasses.every(name => typeof name === 'string' && name.trim()) &&
    new Set(policy.allowedUnitClasses).size === policy.allowedUnitClasses.length, 'Policy requires unique allowedUnitClasses');
assert(typeof policy.allowGenericInfantry === 'boolean', 'Policy requires allowGenericInfantry');
const policyHash = crypto.createHash('sha256').update(JSON.stringify(policy)).digest('hex');
const readBytes = name => fs.readFileSync(path.join(input, name + '.json'));
const read = name => JSON.parse(readBytes(name));
const hash = (algorithm, value, encoding) => crypto.createHash(algorithm).update(value).digest(encoding);
const count = (counts, key) => counts[key] = (counts[key] ?? 0) + 1;
const integer = value => Number.isSafeInteger(value) && value >= 0 && value <= 2147483647;
const signedInteger = value => Number.isSafeInteger(value) && value >= -2147483648 && value <= 2147483647;
const asDamage = value => typeof value === 'string' && /^(?:[0-9]+|0\*)$/.test(value);
const supportedClasses = new Set(['BattleMech', 'IndustrialMech', 'CombatVehicle', 'SupportVehicle', 'Vtol', 'BattleArmor']);
const classesByType = new Map(Object.entries({
    BM: 'BattleMech', IM: 'IndustrialMech', BA: 'BattleArmor', CI: 'ConventionalInfantry', PM: 'ProtoMech',
    AF: 'AerospaceFighter', CF: 'ConventionalFighter', DA: 'AerodyneDropShip', DS: 'SpheroidDropShip',
    JS: 'JumpShip', SC: 'SmallCraft', SS: 'SpaceStation', WS: 'WarShip'
}));
const artillery = /^ART(?:-)?(AIS|AC|BA|LT|LTC|SC|S|TC|T)-?(\d+)$/;
const artilleryCode = value => value.replace(artillery, 'ART-$1$2');

function unique(rows, key) {
    const result = new Map();
    for (const row of rows) {
        const id = row[key];
        assert(typeof id === 'number' || typeof id === 'string' && id.length, 'Missing ' + key);
        assert(!result.has(id), 'Duplicate ' + key + ' ' + id);
        result.set(id, row);
    }
    return result;
}

function verifySource() {
    const summary = read('ExportSummary');
    const manifest = read('assets-manifest');
    const origin = new URL(summary.source);
    assert.equal(origin.origin, 'https://mekbay.com');
    assert.equal(new Date(summary.exportDateUtc).toISOString().slice(0, 10), summary.exportDateUtc.slice(0, 10));
    assert.equal(summary.sourceArchiveSha1Base64Url, manifest[origin.pathname.slice(1)]);
    for (const name of ['mul-availability', 'mulized_availability_weighted', 'factions-lite', 'sourcebooks']) {
        assert.equal(hash('sha1', readBytes(name), 'base64url'), manifest['online-assets/generated/' + name + '.json'], name);
    }
    return { summary, manifest, archiveSha256, provider: 'MekBay / MegaMek Data' };
}

function unitClass(unit) {
    const { TP, MVp } = unit.as ?? {};
    if (classesByType.has(TP)) return classesByType.get(TP);
    if (TP === 'CV' || TP === 'SV') {
        if (unit.type === 'Naval' || MVp === 'n' || MVp === 's') return 'Naval';
        if (unit.type === 'Aero' || MVp === 'a') return 'SupportAircraft';
        if (unit.type === 'VTOL' || MVp === 'v') return 'Vtol';
        if (unit.type === 'Tank') return TP === 'SV' ? 'SupportVehicle' : 'CombatVehicle';
    }
    if (TP === 'XX' && unit.type === 'Building') return 'Building';
    if (TP === 'XX' && unit.type === 'Handheld Weapon') return 'HandheldWeapon';
    return 'Unclassified';
}

function parseCard(unit) {
    const card = unit.as;
    if (!card || typeof card !== 'object' || Array.isArray(card)) return ['as'];
    const errors = [];
    if (typeof card.TP !== 'string' || !card.TP.trim()) errors.push('TP');
    for (const key of ['PV', 'SZ', 'TMM', 'OV', 'Arm', 'Str']) {
        if (!integer(card[key])) errors.push(key);
    }
    if (!signedInteger(card.Th)) errors.push('Th');
    for (const key of ['usesOV', 'usesTh', 'usesE', 'usesArcs']) {
        if (typeof card[key] !== 'boolean') errors.push(key);
    }
    if (!card.dmg || !['dmgS', 'dmgM', 'dmgL', 'dmgE'].every(key => asDamage(card.dmg[key]))) errors.push('dmg');
    if (!Array.isArray(card.specials) || !card.specials.every(code => typeof code === 'string' && code.trim().length)) errors.push('specials');
    if (typeof card.MV !== 'string' || typeof card.MVp !== 'string' || !card.MVm ||
        Array.isArray(card.MVm) || !Object.hasOwn(card.MVm, card.MVp) ||
        !Object.values(card.MVm).every(integer)) errors.push('MV');
    return errors;
}

// Coverage flags report codes with no verified adapter behavior in this milestone.
// A covered family can still have deferred interactions per Action_Audit.md.
const mapped = new Set(('AC AECM AFC AM AMP AMS ARS ARM BAR BFC BH CAR CASE CASEII CR CT DUN ECM EE ENE ENG FC FLK FR HT I-TSM IF ' +
    'BHJ CNARC INARC IRA IT JMPS JMPW LECM LG LPRB LRM LTAG MEC MEL MT OMNI ORO OVL PAR PNT PRB RAMS RCN REAR REL RFA SAW SEAL SHLD SLG SNARC SRCH SRM STL SUBS SUBW TAG TOR TRN TSM UMU VLG WAT XMEC').split(' '));

function unverifiedAbilities(specials, classification) {
    const unverified = new Set();
    for (const code of specials) {
        if (artillery.test(code) || /^TUR\((?:(?:\d+\*?|-)(?:\/(?:\d+\*?|-)){2}|AMS)\)$/.test(code) ||
            code === 'ATMO' && classification === 'Vtol') continue;
        if (['C3M', 'C3M1', 'C3S', 'C3I', 'C3BSM', 'C3BSM1', 'C3BSS'].includes(code)) continue;
        if (/^C3/.test(code)) { unverified.add(code); continue; }
        const family = code.match(/^[A-Z]+(?:-[A-Z]+)*/)?.[0] ?? code;
        if (!mapped.has(family)) unverified.add(family);
    }
    return [...unverified].sort();
}

function implementationBlock(unit, classification, problems) {
    const card = unit.as;
    if (classification === 'ConventionalInfantry') return 'Use authored generic infantry';
    if (!supportedClasses.has(classification)) return 'Unsupported unit type';
    if (!unit.chassis?.trim()) return 'Missing chassis designation';
    if (problems.length) return 'Invalid or missing card fields: ' + problems.join(', ');
    if (card.PV === 0) return 'Nonpositive Alpha Strike PV';
    if (unit.loadIssues?.length) return 'Source reported load issues';
    if (card.usesArcs || card.usesE || card.usesTh) return 'Unsupported arc, extreme range or threshold card';
    if (card.Str === 0 || card.SZ === 0) return 'Card lacks positive structure or size';
    if (unit.as.TP === 'BA' && card.MVp === 'v') return 'VTOL Battle Armor requires airborne infantry rules';
    const supportedModes = {
        BattleMech: ['', 'j'], IndustrialMech: ['', 'j'], BattleArmor: ['f', 'j', 's'],
        CombatVehicle: ['t', 'w', 'h'], SupportVehicle: ['t', 'w', 'h'], Vtol: ['v']
    };
    const modes = Object.keys(card.MVm);
    if (modes.some(mode => !supportedModes[classification].includes(mode))) return 'Unsupported movement mode';
    if (['CV', 'SV'].includes(card.TP) && modes.length > 1) return 'Unsupported alternate vehicle movement';
    if (card.MVp === 's' && !card.specials.includes('UMU')) return 'Submerged movement without UMU';
    return null;
}

const source = verifySource();
const { units } = read('AlphaStrikeCards');
const originalRows = read('unit-summaries');
const originals = unique(originalRows, 'uuid');
const nameCounts = Object.create(null);
for (const unit of units) if (unit.name) count(nameCounts, unit.name);
unique(units, 'uuid');
assert.equal(units.length, originals.size);
assert.equal(units.length, source.summary.totalUnits);
assert.equal(units.filter(unit => unit.as?.PV > 0).length, source.summary.positivePV);
assert.equal(units.filter(unit => unit.as?.PV > 0 && unit.year > 0 && unit.year <= 3061).length,
    source.summary.introducedThrough3061PositivePV);
assert.equal(units.filter(unit => unit.availableFactionIdsByEra !== null).length, source.summary.unitsWithNativeMULAvailability);
const sourceTypeTotals = Object.create(null);
for (const unit of units) count(sourceTypeTotals, unit.as?.TP ?? 'Unknown');
assert.deepEqual({ ...sourceTypeTotals }, source.summary.byAlphaStrikeType);

const native = read('mul-availability');
const factionIndex = unique(native.factions, 'id');
const weightsByName = new Map();
const weightedRows = read('mulized_availability_weighted');
for (const row of weightedRows) {
    if (!weightsByName.has(row.n)) weightsByName.set(row.n, []);
    weightsByName.get(row.n).push(row.e);
}

const variants = [];
const availability = [];
const chassis = new Map();
const modelReferences = new Map();
const audit = {
    input: units.length, policy, sourceTypeTotals, byUnitClass: {}, lockReasons: {}, implementationBlocks: {},
    eraBlocks: {}, classPolicyBlocks: {}, missingFields: Object.create(null), unsupportedAbilities: Object.create(null),
    invalidCards: [], nonpositivePv: 0, nativeMatches: 0, weightedMatches: 0, ambiguousWeightedMatches: 0,
    history: {nativeEraRecords: 0, weightedEraRecords: 0, preIntroductionNative: [], preIntroductionWeighted: [], listingGaps: [],
        unknownEraKeys: {}, missingFactionStarts: [], missingFactionPeriods: 0,
        nativeListingsOutsideFactionLifespan: [], unknownWeightedFactionIds: {},
        noExtinctionOrReintroductionDates: units.length},
    sourceLoadIssues: 0, duplicateVariantIds: 0, duplicateCatalogueNameGroups: 0,
    duplicateWeightedNameGroups: [...weightsByName.values()].filter(matches => matches.length > 1).length,
    weightedNamesWithoutCatalogueMatch: [...weightsByName.keys()].filter(name => !nameCounts[name]).length
};
const expectedMetadataFields = new Set(originalRows.flatMap(row => Object.keys(row).filter(key => key !== 'as' && key !== 'uuid')));
const factionHistory = read('factions-lite');
const historyFactions = Object.entries(factionHistory).map(([id, row]) => {
    assert.equal(id, row.id, 'Faction history key and ID disagree');
    assert(typeof row.name === 'string' && Array.isArray(row.mulId) && row.mulId.every(integer));
    assert(Array.isArray(row.yearsActive), id + ' yearsActive');
    if (!row.yearsActive.length) audit.history.missingFactionPeriods++;
    for (const period of row.yearsActive) {
        if (period.start == null) audit.history.missingFactionStarts.push(id);
        if (period.start != null) assert(integer(period.start), id + ' faction start');
        if (period.end != null) assert(integer(period.end), id + ' faction end');
        assert(period.start == null || period.end == null || period.start <= period.end, id + ' reversed faction period');
    }
    return { id, name: row.name, mulIds: row.mulId, periods: row.yearsActive };
});
const canonicalFactions = new Map();
for (const faction of native.factions) {
    const matches = historyFactions.filter(row => row.mulIds.includes(faction.id) &&
        row.name.toLowerCase() === faction.name.toLowerCase());
    if (matches.length === 1) canonicalFactions.set(faction.id, matches[0]);
}
audit.history.canonicalFactionMatches = canonicalFactions.size;
const mulIds = Object.create(null);
const designations = Object.create(null);

for (const unit of units) {
    const original = originals.get(unit.uuid);
    assert(original, 'Unknown card UUID ' + unit.uuid);
    for (const [key, value] of Object.entries(unit)) {
        if (key !== 'availableFactionIdsByEra') assert.deepEqual(original[key] ?? null, value, unit.uuid + ' ' + key);
    }
    const eraEntries = native.availability.u[unit.mul2id];
    const eras = eraEntries ? Object.fromEntries(eraEntries.map(([era, index]) => [era, native.availability.d[index]])) : null;
    assert.deepEqual(eras, unit.availableFactionIdsByEra, unit.uuid + ' availableFactionIdsByEra');
    if (eras) {
        for (const ids of Object.values(eras)) assert(ids.every(id => factionIndex.has(id)), unit.uuid + ' faction ID');
    }

    const problems = parseCard(unit);
    if (problems.length) audit.invalidCards.push({ id: unit.uuid, fields: problems });
    const { as: card, uuid: id, ...metadata } = original;
    const className = unitClass(unit);
    const chassisLabel = unit.baseChassis?.trim().normalize('NFC') || unit.chassis?.trim().normalize('NFC') || null;
    const chassisId = 'mekbay-chassis:' + hash('sha256', JSON.stringify([className, chassisLabel, ...(chassisLabel ? [] : [id])]), 'hex');
    const modelReferenceId = chassisId + ':model';
    chassis.set(chassisId, { id: chassisId, name: chassisLabel, unitClass: className, modelReferenceId });
    modelReferences.set(modelReferenceId, { id: modelReferenceId, assetKey: null });
    const unverified = unverifiedAbilities(card?.specials?.filter?.(code => typeof code === 'string') ?? [], className);
    const supportBlock = implementationBlock(unit, className, problems) ??
        (unverified.length ? 'Unverified or partially supported SUA' : null);
    const eraBlock = !integer(unit.year) || unit.year === 0 ? 'Missing or invalid introduction year' :
        unit.year > policy.latestIntroductionYear ? 'Past configured introduction year' : null;
    const classPolicyBlock = !policy.allowedUnitClasses.includes(className) ? 'Unit class disabled by policy' : null;
    const movement = problems.includes('as') || problems.includes('MV') ? [] : Object.entries(card.MVm)
        .map(([mode, inches]) => ({ mode, inches, primary: mode === card.MVp }));
    const simulationAbilities = problems.includes('as') || problems.includes('specials') ? [] : card.specials.map(artilleryCode);
    variants.push({ id, chassisId, unitClass: className, implementationBlock: supportBlock,
        introductionYear: integer(unit.year) && unit.year > 0 ? unit.year : null, metadata, card, movement,
        simulationAbilities, unsupportedAbilities: unverified });
    assert.deepEqual({ uuid: id, ...metadata, as: card }, original, id + ' summary round trip');
    const weighted = weightsByName.get(unit.name);
    const ambiguous = weighted && (weighted.length > 1 || nameCounts[unit.name] > 1);
    const eraRows = Object.entries(eras ?? {}).map(([era, factionIds]) => ({ era, factionIds }));
    audit.history.nativeEraRecords += eraRows.length;
    const listed = [];
    for (const row of eraRows) {
        const era = eraIndex.get(row.era);
        if (!era) { count(audit.history.unknownEraKeys, row.era); continue; }
        assert.equal(row.factionIds.length, new Set(row.factionIds).size, id + ' duplicate era faction');
        if (unit.year > era.end) audit.history.preIntroductionNative.push({ id, era: row.era });
        else if (row.factionIds.length) listed.push(era.index);
        for (const factionId of row.factionIds) {
            const periods = canonicalFactions.get(factionId)?.periods;
            if (periods?.length && periods.every(p => (p.end != null && p.end < era.start) ||
                (p.start != null && p.start > era.end)))
                audit.history.nativeListingsOutsideFactionLifespan.push({ id, era: row.era, factionId });
        }
    }
    listed.sort((a, b) => a - b);
    if (listed.some((index, position) => position > 0 && listed[position - 1] + 1 < index)) audit.history.listingGaps.push(id);

    const weights = weighted && !ambiguous ? weighted[0] : null;
    for (const [key, rows] of Object.entries(weights ?? {})) {
        audit.history.weightedEraRecords++;
        const era = eraIndex.get(key);
        if (!era) count(audit.history.unknownEraKeys, key);
        else if (unit.year > era.end) audit.history.preIntroductionWeighted.push({ id, era: key });
        for (const [faction, entry] of Object.entries(rows)) {
            assert(/^\d+$/.test(faction) && Array.isArray(entry) && entry.length === 2 && entry.every(integer),
                id + ' malformed weighted entry');
            if (!factionIndex.has(Number(faction))) count(audit.history.unknownWeightedFactionIds, faction);
        }
    }
    availability.push({ variantId: id, nativeFactionIdsByEra: eras, weightedByEra: weights, nativeKnown: eras !== null, eraRows,
        weightedMatch: !weighted ? 'missing' : ambiguous ? 'ambiguous' : 'exact' });

    const totals = audit.byUnitClass[className] ??= { total: 0, unlocked: 0, locked: 0 };
    totals.total++;
    const lock = supportBlock ?? eraBlock ?? classPolicyBlock;
    if (lock) {
        totals.locked++;
        count(audit.lockReasons, lock);
    } else {
        totals.unlocked++;
    }
    if (supportBlock) count(audit.implementationBlocks, supportBlock);
    if (eraBlock) count(audit.eraBlocks, eraBlock);
    if (classPolicyBlock) count(audit.classPolicyBlocks, classPolicyBlock);
    if (unit.loadIssues?.length) audit.sourceLoadIssues++;
    if (card?.PV <= 0) audit.nonpositivePv++;
    if (eras !== null) audit.nativeMatches++;
    if (ambiguous) audit.ambiguousWeightedMatches++;
    else if (weighted) audit.weightedMatches++;
    if (unit.mul2id) count(mulIds, unit.mul2id);
    count(designations, JSON.stringify([unit.chassis, unit.model]));
    for (const key of expectedMetadataFields) {
        if (metadata[key] == null || metadata[key] === '') count(audit.missingFields, key);
    }
    for (const ability of unverified) count(audit.unsupportedAbilities, ability);
}
audit.duplicateNativeMulIdGroups = Object.values(mulIds).filter(n => n > 1).length;
audit.duplicatePrintedDesignationGroups = Object.values(designations).filter(n => n > 1).length;
audit.duplicateCatalogueNameGroups = Object.values(nameCounts).filter(n => n > 1).length;
assert.equal(variants.length, units.length);
assert.equal(availability.length, units.length);
const sortedRows = rows => [...rows].sort((a, b) => a.id < b.id ? -1 : a.id === b.id ? 0 : 1);
variants.sort((a, b) => a.id < b.id ? -1 : 1);
availability.sort((a, b) => a.variantId < b.variantId ? -1 : 1);

const database = { schemaVersion, source,
    chassis: sortedRows(chassis.values()), variants, availability, modelReferences: sortedRows(modelReferences.values()),
    nativeAvailability: native, weightedAvailability: weightedRows, historyFactions, calendar,
    factionHistory, sourcebooks: read('sourcebooks') };
audit.chassis = chassis.size;
audit.variants = variants.length;
audit.unlocked = Object.values(audit.byUnitClass).reduce((total, row) => total + row.unlocked, 0);
audit.locked = variants.length - audit.unlocked;
audit.unknownNativeAvailability = variants.length - audit.nativeMatches;
audit.unknownWeightedAvailability = variants.length - audit.weightedMatches;

const filename = 'mekbay-v' + schemaVersion + '-' + archiveSha256 + '.json';
const databaseText = JSON.stringify(database) + '\n';
const auditText = JSON.stringify(audit, null, 2) + '\n';
fs.mkdirSync(output, { recursive: true });
function save(name, data) {
    const target = path.join(output, name);
    if (fs.existsSync(target)) {
        assert(fs.readFileSync(target).equals(Buffer.from(data)), 'Existing version differs: ' + target);
    } else {
        const temp = target + '.' + process.pid + '.tmp';
        fs.writeFileSync(temp, data, { flag: 'wx' });
        try { fs.renameSync(temp, target); }
        finally { if (fs.existsSync(temp)) fs.unlinkSync(temp); }
    }
}
save(filename, databaseText);
const auditName = filename.replace('.json', '.policy-' + policyHash + '.audit.json');
save(auditName, auditText);
console.log(path.join(output, filename));
console.log(path.join(output, auditName));
console.log(`${audit.variants} records. ${audit.unlocked} unlocked and ${audit.locked} locked under this policy.`);
