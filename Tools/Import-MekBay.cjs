'use strict';

const assert = require('node:assert/strict');
const crypto = require('node:crypto');
const fs = require('node:fs');
const path = require('node:path');

const [input, output, archiveSha256] = process.argv.slice(2);
assert.match(archiveSha256, /^[0-9a-f]{64}$/);
const schemaVersion = 1;
const cutoffYear = 3061;
const readBytes = name => fs.readFileSync(path.join(input, name + '.json'));
const read = name => JSON.parse(readBytes(name));
const hash = (algorithm, value, encoding) => crypto.createHash(algorithm).update(value).digest(encoding);
const count = (counts, key) => counts[key] = (counts[key] ?? 0) + 1;
const integer = value => Number.isSafeInteger(value) && value >= 0 && value <= 2147483647;
const signedInteger = value => Number.isSafeInteger(value) && value >= -2147483648 && value <= 2147483647;
const asDamage = value => typeof value === 'string' && /^(?:[0-9]+|0\*)$/.test(value);
const playableTypes = new Set(['BM', 'IM', 'CV', 'SV', 'BA']);
const nativeModes = new Set(['', 'f', 'm', 't', 'w', 'h', 'j', 'v', 's']);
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

function exclusion(unit) {
    if (!integer(unit.year) || unit.year === 0) return 'Missing or invalid introduction year';
    if (unit.year > cutoffYear) return 'Introduced after 3061';
    if (unit.as.TP === 'CI') return 'Conventional infantry uses authored generic profiles';
    if (unit.type === 'Naval' || ['n', 's'].includes(unit.as.MVp) && ['CV', 'SV'].includes(unit.as.TP)) return 'Naval';
    if (unit.type === 'Aero' || unit.as.MVp === 'a' && ['CV', 'SV'].includes(unit.as.TP)) return 'Aerospace';
    if (!playableTypes.has(unit.as.TP)) return 'Out-of-scope AS type ' + unit.as.TP;
    if (!integer(unit.as.PV) || unit.as.PV === 0) return 'Missing or nonpositive AS PV';
    return null;
}

function unitClass(unit) {
    if (unit.as.TP === 'BM') return 'BattleMech';
    if (unit.as.TP === 'IM') return 'IndustrialMech';
    if (unit.as.TP === 'BA') return 'BattleArmor';
    if (unit.type === 'VTOL' || unit.as.MVp === 'v') return 'Vtol';
    return unit.as.TP === 'SV' ? 'SupportVehicle' : 'CombatVehicle';
}

function parseCard(unit) {
    const card = unit.as;
    const errors = [];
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
    'INARC IT JMPS JMPW LECM LG LPRB LRM LTAG MEC MEL MT OMNI ORO OVL PAR PNT PRB RAMS RCN REAR SAW SEAL SNARC SRCH SRM STL TAG TOR TRN TSM UMU XMEC').split(' '));

function unverifiedAbilities(specials) {
    const unverified = new Set();
    for (const code of specials) {
        if (artillery.test(code) || code === 'TUR(AMS)') continue;
        if (['C3M', 'C3M1', 'C3S', 'C3I', 'C3BSM', 'C3BSM1', 'C3BSS'].includes(code)) continue;
        if (/^C3/.test(code)) { unverified.add(code); continue; }
        const family = code.match(/^[A-Z]+(?:-[A-Z]+)*/)?.[0] ?? code;
        if (!mapped.has(family)) unverified.add(family);
    }
    return [...unverified].sort();
}

function classify(unit, problems) {
    const card = unit.as;
    if (problems.length) return 'Invalid or missing card fields: ' + problems.join(', ');
    if (unit.loadIssues?.length) return 'Source reported load issues';
    if (card.usesArcs || card.usesE || card.usesTh) return 'Unsupported arc, extreme range or threshold card';
    if (card.Str === 0 || card.SZ === 0) return 'Card lacks positive structure or size';
    if (unit.as.TP === 'BA' && card.MVp === 'v') return 'VTOL Battle Armor requires airborne infantry rules';
    if (Object.keys(card.MVm).some(mode => !nativeModes.has(mode))) return 'Unsupported movement mode';
    if (['CV', 'SV'].includes(card.TP) && Object.keys(card.MVm).some(mode => mode !== card.MVp)) {
        return 'Unsupported alternate vehicle movement';
    }
    if (card.MVp === 's' && !card.specials.includes('UMU')) return 'Submerged movement without UMU';
    return null;
}

const source = verifySource();
const { units } = read('AlphaStrikeCards');
const originalRows = read('unit-summaries');
const originals = unique(originalRows, 'uuid');
const nameIndex = unique(units, 'name');
unique(units, 'uuid');
assert.equal(units.length, originals.size);
assert.equal(units.length, source.summary.totalUnits);
assert.equal(units.filter(unit => unit.as.PV > 0).length, source.summary.positivePV);
assert.equal(units.filter(unit => unit.as.PV > 0 && unit.year > 0 && unit.year <= cutoffYear).length,
    source.summary.introducedThrough3061PositivePV);
assert.equal(units.filter(unit => unit.availableFactionIdsByEra !== null).length, source.summary.unitsWithNativeMULAvailability);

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
    input: units.length, included: Object.create(null), exclusions: Object.create(null), missingFields: Object.create(null),
    deploymentBlocks: Object.create(null), unsupportedAbilities: Object.create(null), invalidCards: [],
    duplicateNativeMulIdGroups: 0, duplicatePrintedDesignationGroups: 0,
    duplicateWeightedNameGroups: [...weightsByName.values()].filter(matches => matches.length > 1).length,
    weightedNamesWithoutCatalogueMatch: [...weightsByName.keys()].filter(name => !nameIndex.has(name)).length,
    weightedMatches: 0, ambiguousWeightedMatches: 0, nativeMatches: 0, sourceLoadIssues: 0
};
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

    const excluded = exclusion(unit);
    if (excluded) {
        count(audit.exclusions, excluded);
        continue;
    }

    const problems = parseCard(unit);
    if (problems.length) audit.invalidCards.push({ id: unit.uuid, fields: problems });
    const { as: card, availableFactionIdsByEra: omitted, uuid: id, ...metadata } = unit;
    const className = unitClass(unit);
    assert(typeof unit.baseChassis === 'string' && unit.baseChassis.trim(), id + ' baseChassis');
    const chassisLabel = unit.baseChassis.normalize('NFC').trim();
    const chassisId = 'mekbay-chassis:' + hash('sha256', JSON.stringify([className, chassisLabel]), 'hex');
    const modelReferenceId = chassisId + ':model';
    chassis.set(chassisId, { id: chassisId, name: chassisLabel, unitClass: className, modelReferenceId });
    modelReferences.set(modelReferenceId, { id: modelReferenceId, assetKey: null });
    const reasons = classify(unit, problems);
    const unverified = unverifiedAbilities(Array.isArray(card.specials) && card.specials.every(x => typeof x === 'string') ? card.specials : []);
    const movement = problems.includes('MV') ? [] : Object.entries(card.MVm)
        .map(([mode, inches]) => ({ mode, inches, primary: mode === card.MVp }));
    const simulationAbilities = problems.includes('specials') ? [] : card.specials.map(artilleryCode);
    variants.push({ id, chassisId, unitClass: className, deploymentBlock: reasons, metadata, card, movement,
        simulationAbilities, unsupportedAbilities: unverified });
    const weighted = weightsByName.get(unit.name);
    availability.push({ variantId: id, nativeFactionIdsByEra: eras, weightedByEra: weighted?.length === 1 ? weighted[0] : null,
        weightedMatch: !weighted ? 'missing' : weighted.length === 1 ? 'exact' : 'ambiguous' });

    count(audit.included, className);
    if (unit.loadIssues?.length) audit.sourceLoadIssues++;
    if (reasons) count(audit.deploymentBlocks, reasons);
    if (eras !== null) audit.nativeMatches++;
    if (weighted?.length === 1) audit.weightedMatches++;
    if (weighted?.length > 1) audit.ambiguousWeightedMatches++;
    if (unit.mul2id) count(mulIds, unit.mul2id);
    count(designations, JSON.stringify([unit.chassis, unit.model]));
    for (const key of Object.keys(metadata)) {
        if (metadata[key] == null || metadata[key] === '') count(audit.missingFields, key);
    }
    for (const ability of unverified) count(audit.unsupportedAbilities, ability);
}
audit.duplicateNativeMulIdGroups = Object.values(mulIds).filter(n => n > 1).length;
audit.duplicatePrintedDesignationGroups = Object.values(designations).filter(n => n > 1).length;
assert.equal(variants.length + Object.values(audit.exclusions).reduce((a, b) => a + b, 0), units.length);
assert(variants.length > 0, 'No eligible units');
const sortedRows = rows => [...rows].sort((a, b) => a.id < b.id ? -1 : a.id === b.id ? 0 : 1);
variants.sort((a, b) => a.id < b.id ? -1 : 1);
availability.sort((a, b) => a.variantId < b.variantId ? -1 : 1);

const database = { schemaVersion, cutoffYear, source,
    chassis: sortedRows(chassis.values()), variants, availability, modelReferences: sortedRows(modelReferences.values()),
    nativeAvailabilityVersion: native.version, nativeFactions: native.factions, factionHistory: read('factions-lite'),
    sourcebooks: read('sourcebooks') };
audit.chassis = chassis.size;
audit.variants = variants.length;
audit.deployableProfiles = variants.filter(row => row.deploymentBlock === null).length;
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
save(filename.replace('.json', '.audit.json'), auditText);
console.log(path.join(output, filename));
console.log(auditText);
