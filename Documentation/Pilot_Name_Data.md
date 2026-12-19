# Pilot name data

`PilotNames.json` stores given names, surname forms, name order and shared radio callsigns. `PilotGenerationRules.json` contains the gameplay distributions, cultural pools and appearance palette weights. `PilotCanon.json` indexes selected BattleTech names and Bloodname houses, with faction labels, name-pool tags, generation windows, reserved given names and item-level sources. Period windows are conservative project filters and the cultural tags select fictional naming pools.

| Origin | Background | Faction | Unrestricted |
| --- | ---: | ---: | ---: |
| Default | 60 | 30 | 10 |
| Mercenary | 60 | 10 | 30 |
| Draconis Combine | 45 | 45 | 10 |
| Capellan Confederation | 45 | 45 | 10 |
| Federated Suns | 60 | 30 | 10 |
| Lyran Commonwealth | 55 | 35 | 10 |
| Free Worlds League | 60 | 25 | 15 |
| Magistracy of Canopus | 60 | 20 | 20 |
| Clans | 30 | 60 | 10 |

The default faction draw uses a configured mixed pool. Repeating a culture ID in a faction list increases its relative weight. Masculine, feminine and neutral refer to name pools. The neutral set uses recorded use in both SSA categories and shared names from the locale lists. The generator uses local surname order, selected two-surname conventions and gendered forms where supplied. Compact romanized seed lists for Arabic, Chinese, Japanese and Korean are original project data. Russian and Ukrainian source spellings use documented transliteration in the importer. Radio callsigns are shared across cultural groups.

Indexed civil surnames have 1–3 weight per name versus 100 for an ordinary surname and are removed from general lists. Reserved given-name combinations and Clan mononyms block published character identities covered by the curated index. The index has finite coverage across the setting. Manual editing is unrestricted. Clan generation gives a single name by default. The generation API accepts a specific awarded Bloodname only when the caller provides matching house and faction, an eligible lineage, a won trial, and the applicable warrior branch and window. Campaign systems can supply these facts later. The Army Builder supplies no award and never rolls a Bloodname based on faction or skill. The special Wolf Bloodname is listed for reservation only.

## Sources and licensing

- Faker.js 9.9.0 locale person lists, MIT. The exact upstream notice ships beside the resource. [Source release](https://github.com/faker-js/faker/tree/v9.9.0) · [License](https://github.com/faker-js/faker/blob/v9.9.0/LICENSE)
- U.S. Social Security Administration national `yob2020.txt`, CC0. A public mirror provided the source file. The importer selects the first 600 names by minimum recorded count among names with at least 15 in each category and at least a 1:10 balance. [SSA catalog and license](https://catalog.data.gov/dataset/baby-names-from-social-security-card-applications-national-data) · [Source mirror](https://github.com/hackerb9/ssa-baby-names/blob/main/raw-data/yob2020.txt)
- Canon records use names and factual indexing only. Historical families and characters were checked against publisher material and the cited biographies. Bloodname eligibility uses the Trial of Bloodright and the era-specific Bloodname tables. BattleTech belongs to its respective rights holders. [BattleTech Universe Guide](https://battletech.com/wp-content/uploads/2011/10/BattleTechUniverseGuide.pdf) · [Invading Clans preview](https://battletech.com/wp-content/uploads/10%20Previews/E-FAS1645_Invading%20Clans_Preview.pdf) · [Bloodname tables](https://www.sarna.net/wiki/List_of_Bloodnames) · [Trial of Bloodright](https://www.sarna.net/wiki/Trial_of_Bloodright)

## Rebuild the lists offline

Extract the Faker.js 9.9.0 npm tarball and save the mirrored `yob2020.txt` locally. The SSA input used here has SHA-256 `e66e36b269d31e6d7e3a94a06c6fa2dc2b9f74e00f0d38ab1cb98e21bbe41450`.

```powershell
node Tools/Import-PilotNames.cjs <extracted-faker-package-directory> <path-to-yob2020.txt>
```

Unity loads only the built JSON and license notice. The source archives are separate from the player and repository. Keep the authored rules and canon JSON when rebuilding the name lists. Army JSON v1 accepts the two optional pilot fields `OriginFaction` and `CultureId`. Old saves remain readable.
