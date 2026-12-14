#!/usr/bin/env node
/**
 * Generates the demo budget tree (server/StoreChain.Dashboards.Api/SampleData/budget-tree.tsv).
 *
 * The output has the same columns as the ERP's tab-separated export of the budget-tree API, so the server reads it
 * exactly like real data. Everything is fictional: a chain of home-goods stores with eight branches, five mall kiosks,
 * five other divisions (online store, wholesale, logistics…) and head-office income (supplier rebates, rent, franchise fees).
 *
 * The data is deterministic (seeded random numbers), so running the script again gives the same file.
 *
 *   node tools/generate-sample-data.js [--year 2026] [--check]
 *
 * --check prints how every account is classified by the keyword rules in budget-structure.json, plus totals.
 */
const fs = require('fs');
const path = require('path');

const args = process.argv.slice(2);
const YEAR = Number(args[args.indexOf('--year') + 1]) || 2026;
const CHECK = args.includes('--check');
const ROOT = path.resolve(__dirname, '..');
const OUT = path.join(ROOT, 'server', 'StoreChain.Dashboards.Api', 'SampleData', 'budget-tree.tsv');
const STRUCTURE = path.join(ROOT, 'server', 'StoreChain.Dashboards.Api', 'budget-structure.json');

// ---------------------------------------------------------------- random numbers

let seed = 20260101;
function rnd() {
  // mulberry32
  seed = (seed + 0x6d2b79f5) | 0;
  let t = Math.imul(seed ^ (seed >>> 15), 1 | seed);
  t = (t + Math.imul(t ^ (t >>> 7), 61 | t)) ^ t;
  return ((t ^ (t >>> 14)) >>> 0) / 4294967296;
}
const noise = (spread) => 1 + (rnd() * 2 - 1) * spread;

// ---------------------------------------------------------------- monthly patterns

/** Retail seasonality: Passover (Mar–Apr), the autumn holidays (Sep–Oct) and November sales are the peaks. */
const SALES_SEASON = [0.82, 0.78, 1.0, 1.14, 0.9, 0.88, 0.95, 1.0, 1.22, 1.12, 1.1, 1.04];
const FLAT = Array(12).fill(1);
/** Share of December that has actuals (the data is "as of" mid-December). */
const LAST_MONTH_SHARE = 0.45;

function spread(annual, pattern) {
  const sum = pattern.reduce((a, b) => a + b, 0);
  return pattern.map((p) => (annual * p) / sum);
}

/**
 * One leaf account.
 * @param plan       annual budget (₪)
 * @param perf       actual / planned for the year
 * @param pattern    monthly weights of the budget
 * @param opts.jitter month-to-month noise of the actuals
 * @param opts.actualPattern monthly weights of the actuals, when they differ from the budget's
 * @param opts.reservedShare / openShare  share of the annual budget held in open orders at year end
 */
function leaf(no, name, plan, perf = 1, pattern = SALES_SEASON, opts = {}) {
  const planned = spread(plan, pattern);
  const actualBase = spread(plan * perf, opts.actualPattern ?? pattern);
  const executed = actualBase.map((v, m) => {
    const value = v * noise(opts.jitter ?? 0.05);
    return m === 11 ? value * LAST_MONTH_SHARE : value;
  });
  const reserved = Array(12).fill(0);
  const open = Array(12).fill(0);
  if (opts.reservedShare) reserved[11] = plan * opts.reservedShare;
  if (opts.openShare) open[11] = plan * opts.openShare;
  return { no, name, planned, executed, reserved, open };
}

// ---------------------------------------------------------------- the chain

const branches = [
  // key, name, expense acc, income acc, annual sales, sales perf, store rent, extras
  { name: 'תל אביב', exp: '700', inc: '800', sales: 24_000_000, perf: 1.06, rent: 2_400_000, cafe: 240_000, stands: 150_000, rebate: '881001' },
  { name: 'חיפה', exp: '702', inc: '802', sales: 16_000_000, perf: 0.91, rent: 1_500_000, cafe: 150_000, stands: 90_000, rebate: '881002', flood: true },
  { name: 'ירושלים', exp: '704', inc: '804', sales: 20_000_000, perf: 1.02, rent: 1_900_000, cafe: 200_000, stands: 120_000, rebate: '881003' },
  { name: 'באר שבע', exp: '706', inc: '806', sales: 12_000_000, perf: 0.98, rent: 1_000_000, cafe: 110_000, stands: 0, rebate: '881004' },
  { name: 'ראשון לציון', exp: '708', inc: '808', sales: 18_000_000, perf: 1.04, rent: 1_700_000, cafe: 180_000, stands: 110_000, rebate: '881005' },
  { name: 'נתניה', exp: '710', inc: '810', sales: 13_000_000, perf: 1.0, rent: 1_200_000, cafe: 120_000, stands: 60_000, rebate: '881006' },
  { name: 'פתח תקווה', exp: '712', inc: '812', sales: 15_000_000, perf: 0.97, rent: 1_400_000, cafe: 140_000, stands: 80_000, rebate: '881007', marketingOverrun: true },
];

const groups = []; // { no, name, parent, type: 'income'|'expense', children: [] }
const leaves = []; // leaf rows with parent

function group(no, name, parent, type) {
  const g = { no, name, parent, type };
  groups.push(g);
  return g;
}
function add(parent, l) {
  leaves.push({ ...l, parent: parent.no, type: parent.type });
}

const total = group('1', 'סה"כ', '0', 'root');
const income = group('80', 'הכנסות', '1', 'income');
const expense = group('90', 'הוצאות ורכוש קבוע', '1', 'expense');

// ---- branches
for (const b of branches) {
  const gi = group(b.inc, `הכנסות סניף ${b.name}`, '80', 'income');
  const ge = group(b.exp, `הוצאות סניף ${b.name}`, '90', 'expense');
  const s = b.sales;
  const n = (i) => `${b.inc}${String(i).padStart(2, '0')}`;
  const x = (i) => `${b.exp}${String(i).padStart(2, '0')}`;

  add(gi, leaf(n(1), 'מכירות כלי בית ומטבח', s * 0.32, b.perf * noise(0.03)));
  add(gi, leaf(n(2), 'מכירות טקסטיל ומצעים', s * 0.22, b.perf * noise(0.04)));
  add(gi, leaf(n(3), 'מכירות ריהוט', s * 0.2, b.perf * noise(0.06)));
  add(gi, leaf(n(4), 'מכירות תאורה ועיצוב הבית', s * 0.14, b.perf * noise(0.05)));
  add(gi, leaf(n(5), 'השכרת שטחים - עמדת קפה', b.cafe, 1, FLAT, { jitter: 0 }));
  if (b.stands) add(gi, leaf(n(6), 'השכרת שטחים - דוכנים בכניסה', b.stands, noise(0.08), FLAT, { jitter: 0.02 }));
  add(gi, leaf(n(7), 'דמי משלוח', s * 0.04, b.perf * noise(0.08)));
  add(gi, leaf(n(8), 'שירותי הרכבה', s * 0.03, b.perf * noise(0.08)));
  add(gi, leaf(n(9), 'הרחבות אחריות', s * 0.02, b.perf * noise(0.1)));

  const sold = b.perf; // purchases follow actual sales
  add(ge, leaf(x(1), 'רכש מלאי - ספקים מקומיים', s * 0.3, sold * noise(0.03), SALES_SEASON, { reservedShare: 0.015, openShare: 0.004 }));
  add(ge, leaf(x(2), 'רכש מלאי - יבוא', s * 0.22, sold * noise(0.04), SALES_SEASON, { reservedShare: 0.02 }));
  add(ge, leaf(x(3), 'שכר עובדי מכירה', s * 0.11, noise(0.02), FLAT, { jitter: 0.03 }));
  add(ge, leaf(x(4), 'שכר מנהל סניף וסגן', s * 0.03, 1, FLAT, { jitter: 0.01 }));
  add(ge, leaf(x(5), 'ביטוח לאומי ופנסיה', s * 0.03, noise(0.02), FLAT, { jitter: 0.02 }));
  add(ge, leaf(x(6), 'שעות נוספות בחגים', s * 0.008, noise(0.15), SALES_SEASON, { jitter: 0.1 }));
  add(ge, leaf(x(7), 'דמי שכירות', b.rent, 1, FLAT, { jitter: 0 }));
  add(ge, leaf(x(8), 'דמי ניהול וארנונה', b.rent * 0.25, noise(0.03), FLAT, { jitter: 0.02 }));
  add(ge, leaf(x(9), 'פרסום מקומי ושילוט', s * 0.02, b.marketingOverrun ? 1.55 : noise(0.1), SALES_SEASON, { jitter: 0.12 }));
  add(ge, leaf(x(10), 'חשמל ומים', s * 0.012, noise(0.06), FLAT, { jitter: 0.08 }));
  add(ge, leaf(x(11), 'ניקיון ואבטחה', s * 0.01, noise(0.03), FLAT, { jitter: 0.02 }));
  add(ge, leaf(x(12), 'חומרי אריזה', s * 0.004, sold * noise(0.08), SALES_SEASON));
  add(ge, leaf(x(13), 'הובלות בין סניפים', s * 0.01, noise(0.1), FLAT, { jitter: 0.1 }));
  add(ge, leaf(x(14), 'ציוד ותחזוקת קופות', s * 0.004, noise(0.2), FLAT, { jitter: 0.2 }));
  add(ge, leaf(x(15), 'עמלות סליקת אשראי', s * 0.009, sold * noise(0.02), SALES_SEASON));
  add(ge, leaf(x(16), 'ביטוח העסק', s * 0.003, 1, FLAT, { jitter: 0 }));
  if (b.flood) {
    // Unbudgeted repair: shows up as "spending without a budget" on the branch card.
    add(ge, leaf(x(17), 'תיקון נזקי הצפה במחסן', 0, 1, FLAT));
    const repair = leaves[leaves.length - 1];
    repair.executed = [0, 0, 0, 0, 0, 0, 0, 62_000, 23_500, 0, 0, 0];
  }
  add(ge, leaf(x(20), 'החזר הוצאות ממחלקת תפעול', s * 0.002, noise(0.2), FLAT, { jitter: 0.2 }));
}

// ---- Ashdod: closed for renovation all year (symbolic income budget, expenses only)
{
  const gi = group('814', 'הכנסות סניף אשדוד', '80', 'income');
  const ge = group('714', 'הוצאות סניף אשדוד', '90', 'expense');
  add(gi, leaf('81401', 'מכירות כלי בית ומטבח', 0, 0, FLAT));
  add(gi, leaf('81402', 'מכירות טקסטיל ומצעים', 0, 0, FLAT));
  add(ge, leaf('71401', 'דמי שכירות', 1_100_000, 1, FLAT, { jitter: 0 }));
  add(ge, leaf('71402', 'דמי ניהול וארנונה', 180_000, 1, FLAT, { jitter: 0.01 }));
  add(ge, leaf('71403', 'שכר צוות הקמה', 420_000, 1.08, FLAT, { jitter: 0.05 }));
  add(ge, leaf('71404', 'אבטחת אתר בשיפוץ', 90_000, 1, FLAT, { jitter: 0.03 }));
  add(ge, leaf('71405', 'חשמל ומים', 60_000, 1.2, FLAT, { jitter: 0.1 }));
  add(ge, leaf('71406', 'פרסום לקראת פתיחה', 250_000, 0.35, [0, 0, 0, 0, 0, 0, 0, 0, 1, 1, 2, 3], { jitter: 0.1 }));
}

// ---- kiosks
const kiosks = [
  { name: 'אילת', exp: '738', inc: '838', sales: 3_400_000, perf: 1.08, rent: 420_000 },
  { name: 'טבריה', exp: '740', inc: '840', sales: 1_600_000, perf: 0.84, rent: 210_000 },
  { name: 'הרצליה', exp: '742', inc: '842', sales: 2_800_000, perf: 1.01, rent: 380_000 },
  { name: 'מודיעין', exp: '744', inc: '844', sales: 2_100_000, perf: 0.97, rent: 260_000 },
  { name: 'רחובות', exp: '746', inc: '846', sales: 1_900_000, perf: 1.03, rent: 240_000 },
];
for (const k of kiosks) {
  const gi = group(k.inc, `הכנסות דוכן ${k.name}`, '80', 'income');
  const ge = group(k.exp, `הוצאות דוכן ${k.name}`, '90', 'expense');
  const s = k.sales;
  add(gi, leaf(`${k.inc}01`, 'מכירות כלי בית ומטבח', s * 0.6, k.perf * noise(0.03)));
  add(gi, leaf(`${k.inc}02`, 'מכירות תאורה ועיצוב הבית', s * 0.4, k.perf * noise(0.05)));
  add(ge, leaf(`${k.exp}01`, 'רכש מלאי', s * 0.5, k.perf * noise(0.03), SALES_SEASON, { reservedShare: 0.01 }));
  add(ge, leaf(`${k.exp}02`, 'שכר עובדי דוכן', s * 0.16, noise(0.03), FLAT, { jitter: 0.03 }));
  add(ge, leaf(`${k.exp}03`, 'דמי שכירות דוכן', k.rent, 1, FLAT, { jitter: 0 }));
  add(ge, leaf(`${k.exp}04`, 'חשמל ותקשורת', s * 0.01, noise(0.08), FLAT, { jitter: 0.06 }));
  add(ge, leaf(`${k.exp}05`, 'שילוט ותצוגה', s * 0.015, noise(0.25), FLAT, { jitter: 0.2 }));
}

// ---- other divisions
function division(inc, exp, title, incomeLeaves, expenseLeaves) {
  const gi = group(inc, `הכנסות ${title}`, '80', 'income');
  const ge = group(exp, `הוצאות ${title}`, '90', 'expense');
  incomeLeaves.forEach((l, i) => add(gi, leaf(`${inc}${String(i + 1).padStart(2, '0')}`, ...l)));
  expenseLeaves.forEach((l, i) => add(ge, leaf(`${exp}${String(i + 1).padStart(2, '0')}`, ...l)));
}
division('828', '728', 'חנות אונליין',
  [
    ['מכירות אונליין - כלי בית ומטבח', 7_800_000, 1.14],
    ['מכירות אונליין - טקסטיל ומצעים', 4_600_000, 1.09],
    ['מכירות אונליין - ריהוט', 1_600_000, 0.96],
    ['דמי משלוח אונליין', 900_000, 1.12],
  ],
  [
    ['רכש מלאי אונליין', 7_200_000, 1.12],
    ['פרסום דיגיטלי', 1_200_000, 1.18, SALES_SEASON, { jitter: 0.12 }],
    ['תוכנה ואחסון אתר', 300_000, 1.05, FLAT, { jitter: 0.04 }],
    ['שכר צוות אונליין', 950_000, 1.0, FLAT, { jitter: 0.02 }],
    ['עמלות סליקה', 220_000, 1.12],
    ['משלוחים ללקוחות', 950_000, 1.15],
  ]);
division('830', '730', 'מכירות סיטונאיות',
  [['מכירות סיטונאיות לחנויות', 9_000_000, 0.93, FLAT, { jitter: 0.15 }]],
  [
    ['רכש מלאי סיטונאי', 6_300_000, 0.92, FLAT, { jitter: 0.12 }],
    ['שכר אנשי מכירות סיטונאות', 480_000, 1.0, FLAT, { jitter: 0.02 }],
    ['הובלות ללקוחות עסקיים', 270_000, 0.95, FLAT, { jitter: 0.1 }],
  ]);
division('832', '732', 'מרכז לוגיסטי',
  [['השכרת שטחי אחסון לספקים', 600_000, 1.0, FLAT, { jitter: 0 }]],
  [
    ['שכירות מחסן מרכזי', 3_600_000, 1.0, FLAT, { jitter: 0 }],
    ['שכר עובדי מחסן', 2_400_000, 1.06, SALES_SEASON, { jitter: 0.04 }],
    ['דלק ואחזקת רכב', 900_000, 1.13, FLAT, { jitter: 0.08 }],
    ['ציוד מלגזות ומדפים', 300_000, 0.55, FLAT, { jitter: 0.3, reservedShare: 0.12 }],
    ['חשמל ומים', 250_000, 1.02, FLAT, { jitter: 0.06 }],
  ]);
division('834', '734', 'מועדון לקוחות',
  [['דמי חבר מועדון', 900_000, 1.07, FLAT, { jitter: 0.06 }]],
  [
    ['הטבות ומבצעים לחברי מועדון', 1_100_000, 1.04, SALES_SEASON, { jitter: 0.1 }],
    ['תוכנת מועדון', 150_000, 1.0, FLAT, { jitter: 0 }],
    ['שכר מנהלת מועדון', 300_000, 1.0, FLAT, { jitter: 0 }],
  ]);
division('836', '736', 'שירות ותיקונים',
  [['שירותי תיקון ואחריות', 1_200_000, 0.95, FLAT, { jitter: 0.08 }]],
  [
    ['שכר טכנאים', 900_000, 1.02, FLAT, { jitter: 0.02 }],
    ['חלקי חילוף', 300_000, 1.1, FLAT, { jitter: 0.15 }],
    ['רכב שירות', 200_000, 1.0, FLAT, { jitter: 0.05 }],
  ]);

// ---- head office and operations (not attributed to any unit)
{
  const gi = group('822', 'הכנסות מחלקת תפעול', '80', 'income');
  add(gi, leaf('82201', 'מכירת קרטונים ופסולת למחזור', 120_000, 1.1, FLAT, { jitter: 0.2 }));
  const gi2 = group('824', 'הכנסות מטה אחרות', '80', 'income');
  add(gi2, leaf('82401', 'מכירת ציוד משומש', 80_000, 0.6, FLAT, { jitter: 0.4 }));

  const ho = group('880', 'הכנסות מטה מרכזיות', '80', 'income');
  const rebates = group('8810', 'בונוסים מספקים - משויכים לסניפים', '880', 'income');
  for (const b of branches) {
    add(rebates, leaf(b.rebate, `בונוס ספקים - סניף ${b.name}`, b.sales * 0.02, b.perf * noise(0.05), [0, 0, 1, 0, 0, 1, 0, 0, 1, 0, 0, 1], { jitter: 0.05 }));
  }
  // The annual bonus is budgeted for December and only part of it has arrived by the data date.
  add(ho, leaf('88001', 'בונוס שנתי מספקים - מרכזי', 1_800_000, 0.6, [0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 1], { jitter: 0 }));
  add(ho, leaf('88002', 'בונוס עמידה ביעדי מכירות', 900_000, 1.05, [0, 0, 1, 0, 0, 1, 0, 0, 1, 0, 0, 1], { jitter: 0.05 }));
  add(ho, leaf('88003', 'השתתפות ספקים בפרסום - קטלוג', 600_000, 0.9, [0, 0, 1, 0, 0, 0, 0, 0, 1, 0, 0, 0], { jitter: 0.05 }));
  add(ho, leaf('88004', 'השתתפות ספקים בפרסום - דיגיטל', 400_000, 1.2, FLAT, { jitter: 0.1 }));
  add(ho, leaf('88005', 'השכרת שטחים במחסן המרכזי', 500_000, 1.0, FLAT, { jitter: 0 }));
  add(ho, leaf('88006', 'השכרת קומה בבניין המטה', 700_000, 1.0, FLAT, { jitter: 0 }));
  add(ho, leaf('88007', 'דמי זיכיון - חנויות זכיינים', 1_500_000, 1.03, FLAT, { jitter: 0.04 }));
  add(ho, leaf('88008', 'הכנסות מימון וריבית', 200_000, 1.25, FLAT, { jitter: 0.1 }));

  const ops = group('722', 'הוצאות מחלקת תפעול', '90', 'expense');
  add(ops, leaf('72201', 'שכר צוות תפעול', 1_400_000, 1.01, FLAT, { jitter: 0.02 }));
  add(ops, leaf('72202', 'אחזקת מבנים', 500_000, 1.12, FLAT, { jitter: 0.2 }));
  add(ops, leaf('72203', 'הובלות ושינוע', 450_000, 1.05, SALES_SEASON, { jitter: 0.1 }));

  const hq = group('724', 'הוצאות מטה', '90', 'expense');
  add(hq, leaf('72401', 'שכר הנהלה', 3_200_000, 1.0, FLAT, { jitter: 0.01 }));
  add(hq, leaf('72402', 'שכר כספים ומשאבי אנוש', 1_600_000, 1.0, FLAT, { jitter: 0.02 }));
  add(hq, leaf('72403', 'פרסום ושיווק ארצי', 3_500_000, 1.07, SALES_SEASON, { jitter: 0.15 }));
  add(hq, leaf('72404', 'ייעוץ משפטי וראיית חשבון', 500_000, 0.9, FLAT, { jitter: 0.2 }));
  add(hq, leaf('72405', 'מערכות מידע ותוכנה', 900_000, 1.04, FLAT, { jitter: 0.05 }));

  const admin = group('780', 'מנהלה וכלליות', '90', 'expense');
  add(admin, leaf('78001', 'שכירות משרדי מטה', 1_100_000, 1.0, FLAT, { jitter: 0 }));
  add(admin, leaf('78002', 'ביטוחים', 400_000, 1.0, FLAT, { jitter: 0 }));
  add(admin, leaf('78003', 'אחזקת משרדים', 200_000, 0.95, FLAT, { jitter: 0.1 }));

  const fin = group('790', 'הוצאות מימון', '90', 'expense');
  add(fin, leaf('79001', 'ריבית הלוואות', 800_000, 1.0, FLAT, { jitter: 0 }));
  add(fin, leaf('79002', 'עמלות בנק', 150_000, 1.05, FLAT, { jitter: 0.08 }));

  const fixed = group('300', 'רכוש קבוע', '90', 'expense');
  add(fixed, leaf('30001', 'שיפוץ סניף אשדוד', 3_000_000, 0.86, [0, 0, 1, 1, 1, 1, 1, 1, 1, 1, 1, 1], { jitter: 0.15 }));
  add(fixed, leaf('30002', 'מערכות קופה חדשות', 800_000, 1.0, [0, 0, 0, 0, 1, 1, 0, 0, 0, 0, 0, 0], { jitter: 0.05 }));
  add(fixed, leaf('30003', 'ציוד מחשוב למטה', 300_000, 0.7, FLAT, { jitter: 0.3 }));
}

// ---------------------------------------------------------------- output

const MM = Array.from({ length: 12 }, (_, i) => String(i + 1).padStart(2, '0'));
const header = [
  'AccountNo', 'AccountName', 'TreeNo', 'ParentAccountNo', 'AccountLevel', 'Hierarchy', 'TreeNodeType', 'AccountTypeCode',
  'AccountType', 'AccountStatus', 'CurrentBudgetYear', 'PreviousBudgetYear', 'FiscalStartMonth', 'TreeSourceYear',
  ...MM.map((m) => `Current_Planed_${m}`),
  ...MM.map((m) => `Current_Reserved_${m}`),
  ...MM.map((m) => `Current_Execution_${m}`),
  ...MM.map((m) => `Current_OpenRequirements_${m}`),
  'Current_Balance',
  ...MM.map((m) => `Previous_Planed_${m}`),
  ...MM.map((m) => `Previous_Reserved_${m}`),
  ...MM.map((m) => `Previous_Execution_${m}`),
  ...MM.map((m) => `Previous_OpenRequirements_${m}`),
  'Previous_Balance',
];

const zero12 = () => Array(12).fill(0);
const byNo = new Map();
for (const g of groups) byNo.set(g.no, { ...g, isGroup: true, planned: zero12(), executed: zero12(), reserved: zero12(), open: zero12() });
for (const l of leaves) byNo.set(l.no, { ...l, isGroup: false });

function level(no) {
  let n = 1;
  for (let cur = byNo.get(no); cur && cur.parent !== '0'; cur = byNo.get(cur.parent)) n++;
  return n;
}
function hierarchy(no) {
  const parts = [];
  for (let cur = byNo.get(no); cur; cur = byNo.get(cur.parent)) parts.unshift(cur.no);
  return parts.join('/');
}

// Group rows carry subtotals like the ERP does: income positive, expenses negative, the root = income − expenses.
for (const l of leaves) {
  const sign = l.type === 'expense' ? -1 : 1;
  for (let cur = byNo.get(l.parent); cur; cur = byNo.get(cur.parent)) {
    const s = cur.no === '1' ? sign : cur.type === 'expense' ? -1 : 1;
    for (let m = 0; m < 12; m++) {
      cur.planned[m] += s * l.planned[m];
      cur.executed[m] += s * l.executed[m];
      cur.reserved[m] += s * l.reserved[m];
      cur.open[m] += s * l.open[m];
    }
  }
}

const num = (v) => (Math.round(v * 100) / 100).toString();
const quote = (s) => (/["\t\n]/.test(s) ? `"${s.replace(/"/g, '""')}"` : s);

const rows = [header.join('\t')];
const ordered = [...byNo.values()].sort((a, b) => {
  // Parents first, then by account number as text (the ERP's order).
  const la = level(a.no), lb = level(b.no);
  return hierarchy(a.no).localeCompare(hierarchy(b.no)) || la - lb;
});
for (const r of ordered) {
  const typeCode = r.type === 'income' ? 1 : r.type === 'expense' ? 2 : 3;
  const typeName = r.type === 'income' ? 'Income' : r.type === 'expense' ? 'Expense' : '';
  const balance = r.planned.reduce((a, b) => a + b, 0) - r.executed.reduce((a, b) => a + b, 0);
  rows.push([
    r.no, quote(r.name), 1, r.parent, level(r.no), hierarchy(r.no), r.isGroup ? 1 : 0, typeCode, typeName, 'Active',
    YEAR, YEAR - 1, 1, YEAR,
    ...r.planned.map(num), ...r.reserved.map(num), ...r.executed.map(num), ...r.open.map(num), num(balance),
    ...Array(48).fill(0), 0,
  ].join('\t'));
}

fs.mkdirSync(path.dirname(OUT), { recursive: true });
fs.writeFileSync(OUT, rows.join('\n') + '\n');
console.log(`Wrote ${rows.length - 1} accounts to ${path.relative(ROOT, OUT)}`);

// ---------------------------------------------------------------- --check

if (CHECK) {
  const s = JSON.parse(fs.readFileSync(STRUCTURE, 'utf8')).BudgetStructure;
  const classify = (name, rules, fallback) =>
    rules.find((r) => r.Keywords.some((k) => name.includes(k)))?.Name ?? fallback;
  const sum = (a) => a.reduce((x, y) => x + y, 0);
  const under = (no, root) => {
    for (let cur = byNo.get(no); cur; cur = byNo.get(cur.parent)) if (cur.no === root) return true;
    return false;
  };
  const m = (v) => (v / 1e6).toFixed(2).padStart(7);

  const seen = new Map();
  for (const l of leaves) {
    const rule = under(l.no, '80')
      ? 'income   → ' + classify(l.name, s.IncomeActivities, s.DefaultIncomeActivity)
      : 'expense  → ' + classify(l.name, s.ExpenseCategories, s.DefaultExpenseCategory);
    if (!seen.has(l.name)) seen.set(l.name, rule);
  }
  for (const [name, rule] of [...seen].sort((a, b) => a[1].localeCompare(b[1]))) console.log(`${rule.padEnd(40)} ${name}`);

  const tot = (root) => leaves.filter((l) => under(l.no, root));
  const inc = tot('80'), exp = tot('90');
  console.log(`\nIncome   planned ${m(sum(inc.map((l) => sum(l.planned))))}M  actual ${m(sum(inc.map((l) => sum(l.executed))))}M`);
  console.log(`Expenses planned ${m(sum(exp.map((l) => sum(l.planned))))}M  actual ${m(sum(exp.map((l) => sum(l.executed))))}M`);
  for (const u of [...s.Branches, ...s.Kiosks, ...s.Divisions]) {
    const i = sum(tot(u.IncomeAccount).map((l) => sum(l.executed)));
    const e = sum(tot(u.ExpenseAccount).map((l) => sum(l.executed)));
    console.log(`${u.Name.padEnd(18)} income ${m(i)}M  expenses ${m(e)}M  net ${m(i - e)}M`);
  }
}
