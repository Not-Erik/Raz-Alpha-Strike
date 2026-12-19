// Run with the extracted Faker 9.9.0 package directory and the archived SSA yob2020.txt.
const fs = require('node:fs');
const path = require('node:path');
const [fakerDirectory, ssaFile] = process.argv.slice(2);
if (!ssaFile) throw Error('Usage: node Tools/Import-PilotNames.cjs <Faker package directory> <yob2020.txt>');
const faker = require(path.resolve(fakerDirectory, 'dist/index.cjs'));
const output = path.resolve(__dirname, '../Assets/Battlefield/Presentation/Resources/PilotNames.json');

const locales = [
    ['anglophone','en','balanced'], ['german','de','light'], ['czech','cs_CZ','light'],
    ['french','fr','balanced'], ['south-asian','en_IN','deep'], ['yoruba','yo_NG','deep'],
    ['ghanaian','en_GH','deep'], ['senegalese','fr_SN','deep'], ['zulu','zu_ZA','deep'],
    ['azeri','az','mid','surnameFirst'], ['turkish','tr','mid'], ['indonesian','id_ID','mid'],
    ['swedish','sv','light'], ['spanish','es','mid','doubleSurname'], ['finnish','fi','light'],
    ['danish','da','light'], ['norwegian','nb_NO','light'], ['polish','pl','light'],
    ['romanian','ro','mid'], ['brazilian','pt_BR','balanced','doubleSurname'],
    ['croatian','hr','light'], ['dutch','nl','light'], ['hungarian','hu','light','surnameFirst'],
    ['uzbek','uz_UZ_latin','mid'], ['serbian','sr_RS_latin','light'], ['latvian','lv','light'],
    ['slovak','sk','light'], ['portuguese','pt_PT','mid','doubleSurname'],
    ['vietnamese','vi','mid','surnameFirst'], ['russian','ru','light'], ['ukrainian','uk','light'],
];

const cyrillic = Object.fromEntries([... 'абвгдежзийклмнопрстуфхцчшщъыьэюяёєіїґ'].map((c,i) => [c,[
    'a','b','v','g','d','e','zh','z','i','y','k','l','m','n','o','p','r','s','t','u','f','kh','ts','ch','sh','shch','','y','','e','yu','ya','yo','ye','i','yi','g'
][i]]));
function transliterate(value, locale) {
    if (!['ru','uk'].includes(locale)) return value;
    return value.replace(/\p{Script=Cyrillic}/gu, character => {
        const lower = character.toLowerCase();
        const latin = locale === 'uk' && lower === 'г' ? 'h' : locale === 'uk' && lower === 'и' ? 'y' : cyrillic[lower] ?? '';
        return character === lower ? latin : latin.charAt(0).toUpperCase() + latin.slice(1);
    });
}
const fields = (value, key) => Array.isArray(value) ? [] : value?.[key] ?? [];
function names(values, locale) {
    return [...new Set(values.filter(x => typeof x === 'string')
        .map(x => transliterate(x, locale).trim().normalize('NFC'))
        .filter(x => x.length >= 2 && x.length <= 20 && /^[\p{Script=Latin}][\p{Script=Latin}\p{M} .’'-]+$/u.test(x)))].sort();
}

const cultures = locales.map(([id,locale,portrait,order='givenFirst']) => {
    const person = faker[locale].person;
    const first = person.first_name, last = person.last_name;
    const masculine = names(fields(first,'male'),locale);
    const feminine = names(fields(first,'female'),locale);
    const shared = new Set(feminine);
    const neutral = names(masculine.filter(x => shared.has(x)),locale);
    const surnames = names(Array.isArray(last) ? last : fields(last,'generic'),locale);
    const masculineSurnames = names(fields(last,'male'),locale);
    const feminineSurnames = names(fields(last,'female'),locale);
    if (!masculine.length || !feminine.length || !(surnames.length || masculineSurnames.length || feminineSurnames.length))
        throw Error('Incomplete source locale ' + locale);
    return {id,locale,portrait,order,masculine,feminine,neutral,surnames,masculineSurnames,feminineSurnames};
});

// Compact local romanized seed lists retain the naming conventions without shipping another font.
function romanized(id, portrait, order, masculine, feminine, neutral, surnames) {
    const split = text => text.split('|');
    cultures.push({id,locale:'local romanized',portrait,order,masculine:split(masculine),feminine:split(feminine),
        neutral:split(neutral),surnames:split(surnames),masculineSurnames:[],feminineSurnames:[]});
}
romanized('japanese','mid','surnameFirst',
    'Akio|Daichi|Daisuke|Haruto|Hideki|Hiroshi|Isamu|Kaito|Katsuo|Kenji|Kenta|Koji|Masaru|Noboru|Renji|Riku|Ryota|Shinji|Takumi|Taro|Yoshio|Yuta',
    'Aiko|Akemi|Chie|Emi|Fumiko|Hana|Haruka|Hikari|Kaori|Keiko|Kumiko|Mai|Mariko|Midori|Nana|Reiko|Sachiko|Sayuri|Tomoko|Yui|Yumi',
    'Akira|Hikaru|Jun|Kaoru|Makoto|Nao|Ren|Shinobu|Yu',
    'Abe|Endo|Fujita|Goto|Hayashi|Honda|Ikeda|Inoue|Ishii|Ito|Kato|Kobayashi|Kondo|Matsuda|Mori|Nakamura|Ogawa|Okada|Saito|Sasaki|Sato|Shimizu|Suzuki|Takahashi|Tanaka|Watanabe|Yamada|Yamamoto');
romanized('chinese','mid','surnameFirst',
    'Bo|Cheng|Feng|Guowei|Hao|Haoran|Jian|Jianguo|Junjie|Kai|Liang|Peng|Qiang|Sheng|Tao|Wenbo|Wei|Yong|Zhihao|Ziming',
    'Anqi|Fang|Huifang|Jingyi|Juan|Lihua|Lijuan|Mei|Meiling|Qian|Ruolan|Shuyi|Wanqing|Xia|Xiaohui|Xiu|Yan|Ying|Yulan|Zixuan',
    'An|Chen|Jing|Lan|Ling|Ming|Ning|Ping|Qing|Shan|Xing|Yu',
    'Cai|Cao|Chen|Deng|Du|Fang|Gao|Guo|Han|He|Hu|Huang|Jiang|Li|Lin|Liu|Lu|Ma|Qin|Shen|Song|Sun|Tang|Wang|Wu|Xu|Yang|Zhang|Zhao|Zheng|Zhou');
romanized('korean','mid','surnameFirst',
    'Do-yun|Dong-hyun|Hyeon-u|Hyun-jun|Jae-hyun|Jin-u|Ji-hoon|Jun-ho|Min-ho|Min-jae|Seung-hyun|Seong-min|Si-u|Tae-hyun|Yeong-su|Yun-ho',
    'Chae-won|Da-eun|Eun-ji|Ga-eun|Ha-eun|Ha-yun|Hye-jin|Ji-eun|Ji-hye|Min-ji|Na-yeon|Soo-jin|Su-bin|Ye-eun|Yeon-ju|Yu-jin',
    'Han-gyeol|Ha-neul|Ji-min|Ji-u|Ji-won|Si-yeon|Yeon-u',
    'An|Baek|Bae|Cho|Choi|Han|Hong|Hwang|Jeon|Jeong|Kang|Kim|Kwon|Lee|Lim|Mun|Oh|Park|Ryu|Seo|Shin|Song|Yang|Yoon');
romanized('arabic','balanced','givenFirst',
    'Adil|Ahmad|Amir|Faisal|Farid|Hadi|Hassan|Hisham|Kamal|Karim|Khalid|Malik|Marwan|Nabil|Omar|Rami|Samir|Tariq|Yusuf|Zayd',
    'Aisha|Amal|Amina|Dalia|Farah|Fatima|Hana|Huda|Laila|Maha|Maryam|Nadia|Nawal|Rania|Salma|Samira|Sara|Yasmin|Zahra',
    'Bayan|Joud|Noor|Salam|Shams',
    'Alawi|Amin|Awad|Aziz|Barakat|Darwish|Fahmy|Farouq|Habib|Haddad|Hakim|Hamdan|Hariri|Hassan|Jaber|Khalil|Mansour|Masri|Nasser|Qasim|Rahman|Rashid|Saleh|Salim|Yasin|Zahran');

const usage = new Map();
for (const line of fs.readFileSync(ssaFile,'utf8').trim().split(/\r?\n/)) {
    const [name,sex,count] = line.split(',');
    if (!usage.has(name)) usage.set(name,{});
    usage.get(name)[sex] = Number(count);
}
const neutral = [...usage].filter(([name,x]) => /^[A-Za-z]{2,15}$/.test(name) &&
    Math.min(x.M,x.F) >= 15 && Math.min(x.M,x.F) / Math.max(x.M,x.F) >= .1)
    .sort((a,b) => Math.min(b[1].M,b[1].F) - Math.min(a[1].M,a[1].F))
    .slice(0,600).map(([name]) => name);
cultures[0].neutral = names([...cultures[0].neutral,...neutral],'en');

const prefixes = 'Amber Ash Blue Brass Bronze Cinder Clear Coal Copper Crimson Dawn Deep Dusk Dust Echo Ember Frost Glass Gold Gray Harbor Iron Jade Low Lunar Night North Quartz Red Salt Silver Slate Solar Star Storm Swift'.split(' ');
const roots = 'Anchor Arrow Badger Beacon Bolt Bramble Circuit Comet Crane Crow Dart Drift Eagle Falcon Finch Flare Fox Gale Heron Hound Iris Jackal Kestrel Kite Lance Lynx Mantis Marten Moth Needle Otter Owl Pike Raven Reed Rook Scout Serpent Shard Spark Talon Tern Thorn Viper Warden Wren'.split(' ');
const callsigns = [...roots, ...prefixes.flatMap(prefix => roots.map(root => prefix + ' ' + root))];
fs.writeFileSync(output,'{\n  "version": 1,\n  "cultures": [\n' + cultures.map(x=>'    '+JSON.stringify(x)).join(',\n') +
    '\n  ],\n  "callsigns": '+JSON.stringify(callsigns)+'\n}\n');
const count = (...keys) => new Set(cultures.flatMap(c => keys.flatMap(k => c[k])).map(x => x.toLowerCase())).size;
console.log({cultures:cultures.length,masculine:count('masculine'),feminine:count('feminine'),neutral:count('neutral'),
    surnames:count('surnames','masculineSurnames','feminineSurnames'),callsigns:callsigns.length});
