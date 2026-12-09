/**
 * Catalog converter (phase 0 task 2, estr-screen-engine skill).
 * Reads legacy/data.js through legacy/model.js, writes one *.screen.json per screen, a tier table and review lists.
 * It never invents a field name: a label gets a `name` only from an exact match in docs/glossary.md; every other
 * label goes to the review list. Legacy files are only read.
 *
 * Usage (from the workspace that contains estr/ and legacy/):
 *   node estr/tools/catalog-converter/convert.ts <legacyDir> <estrDir>
 */
import { readFileSync, writeFileSync, mkdirSync, readdirSync, rmSync, existsSync } from 'node:fs';
import { join, dirname, resolve } from 'node:path';
import { createRequire } from 'node:module';
import vm from 'node:vm';

type LegacyField = { l: string; t: string; h?: string; e?: string; m?: number };
type LegacySection = { n: string; f: LegacyField[]; std?: number };
type LegacyGrid = { n: string; c: LegacyField[] };
type LegacyTab = { n: string; secs: LegacySection[]; grids: LegacyGrid[]; opts: LegacySection[] };
type LegacyScreen = { id: string; m: string; g: string; n: string; e: string; t: string; acts?: unknown[]; secs: unknown[]; grids: unknown[]; opts: unknown[] };
type Tier = 'A' | 'B' | 'C';

const [legacyArg, estrArg] = process.argv.slice(2);
const legacyDir = legacyArg ? resolve(legacyArg) : '';
const estrDir = estrArg ? resolve(estrArg) : '';
if (!legacyDir || !estrDir) {
  console.error('usage: node convert.ts <legacyDir> <estrDir>');
  process.exit(2);
}

// --- load the legacy catalog and its model (read-only) -------------------------------------------
const sandbox: { window: { ERP_DATA?: { modules: string[][]; screens: LegacyScreen[] } } } = { window: {} };
vm.runInNewContext(readFileSync(join(legacyDir, 'data.js'), 'utf8'), sandbox);
const catalog = sandbox.window.ERP_DATA!;
const require = createRequire(import.meta.url);
const model = require(join(legacyDir, 'model.js')) as { model(s: LegacyScreen): { tabs: LegacyTab[] } };
const { SYNONYMS } = require(join(legacyDir, 'server', 'links.cjs')) as { SYNONYMS: Record<string, string> };

// --- glossary: exact Arabic term → code name -----------------------------------------------------
const glossary = new Map<string, string>();
for (const line of readFileSync(join(estrDir, 'docs', 'glossary.md'), 'utf8').split('\n')) {
  const cells = line.split('|').map((c) => c.trim());
  if (cells.length >= 4 && cells[1] && cells[2] && !cells[1].startsWith('---') && cells[1] !== 'العربي') {
    if (!/^[A-Z][A-Za-z0-9]*$/.test(cells[2])) {
      console.error(`glossary.md: code "${cells[2]}" for "${cells[1]}" is not a PascalCase identifier; fix the Code column`);
      process.exit(1);
    }
    glossary.set(cells[1], cells[2].charAt(0).toLowerCase() + cells[2].slice(1));
  }
}

// --- evidence of logic: the screen name appears in legacy server code or calc.js -----------------
function filesUnder(dir: string): string[] {
  return readdirSync(dir, { withFileTypes: true }).flatMap((d) =>
    d.isDirectory() ? filesUnder(join(dir, d.name)) : d.name.endsWith('.cjs') ? [join(dir, d.name)] : []);
}
const logicFiles = [...filesUnder(join(legacyDir, 'server')), join(legacyDir, 'calc.js')];
const logicText = logicFiles.map((f) => ({ f: f.slice(legacyDir.length + 1).replaceAll('\\', '/'), text: readFileSync(f, 'utf8') }));
function logicHits(name: string): string[] {
  const quoted = [`'${name}'`, `"${name}"`, `\`${name}\``];
  return logicText.filter((x) => quoted.some((q) => x.text.includes(q))).map((x) => x.f);
}

// --- tiers (target-architecture §6, MASTER-PROMPT decision 9) ------------------------------------
const TIER_C_MODULES = new Set(['hospital', 'education', 'travel', 'cars', 'freight', 'realestate', 'manufacturing', 'ecommerce', 'pos', 'crm', 'service']);
const TIER_A_MODULES = new Set(['accounting', 'banks', 'inventory', 'purchasing', 'sales', 'contracting', 'projects', 'assets', 'payroll', 'hr', 'gov']);
function tierOf(s: LegacyScreen, hits: string[]): { tier: Tier; reason: string } {
  if (TIER_C_MODULES.has(s.m)) return { tier: 'C', reason: `module ${s.m} is outside contracting scope (decision 9)` };
  if ((s.t === 'D' || s.t === 'T' || s.t === 'X') && TIER_A_MODULES.has(s.m)) return { tier: 'A', reason: 'document/transaction in an in-scope business module' };
  if (hits.length > 0 && TIER_A_MODULES.has(s.m)) return { tier: 'A', reason: `used by legacy logic (${hits.slice(0, 3).join(', ')}${hits.length > 3 ? '…' : ''})` };
  if (s.t === 'D' || s.t === 'T' || s.t === 'X') return { tier: 'A', reason: `document in platform module ${s.m}; needs review` };
  return { tier: 'B', reason: s.t === 'R' ? 'report: definition only' : s.t === 'S' ? 'module settings: definition only' : 'simple master without legacy logic' };
}

// --- field types: split legacy `num` (estr-screen-engine). Guesses are flagged, never silent ------
function fieldType(f: LegacyField): { type: string; guessed: boolean } {
  if (f.t !== 'num') return { type: f.t === 'textarea' ? 'textarea' : f.t, guessed: false };
  const l = f.l;
  if (/%|نسبة/.test(l)) return { type: 'percent', guessed: true };
  if (/كمية|الكمية|عدد/.test(l)) return { type: 'quantity', guessed: true };
  if (/سعر|قيمة|مبلغ|الصافي|ضريبة|إجمالي|اجمالي|رصيد|تكلفة|خصم|استقطاع|راتب|أجر|بدل/.test(l)) return { type: 'money', guessed: true };
  return { type: 'number', guessed: true };
}

const KIND: Record<string, string> = { M: 'master', D: 'document', S: 'settings', R: 'report', T: 'transaction', X: 'transaction' };
const outRoot = join(estrDir, 'contracts', 'screens', '_legacy-catalog');
if (existsSync(outRoot)) rmSync(outRoot, { recursive: true });

const unnamed = new Map<string, { count: number; types: Set<string>; legacySource?: string }>();
const rows: string[] = ['legacy_id,module,kind,name_ar,name_en,tier,reason,fields,named_fields,refs_without_source,guessed_types'];
const tierCount: Record<string, Record<Tier, number>> = {};
let totalFields = 0, totalNamed = 0, totalRefs = 0, totalGuessed = 0;

for (const s of catalog.screens) {
  const hits = logicHits(s.n);
  const { tier, reason } = tierOf(s, hits);
  (tierCount[s.m] ??= { A: 0, B: 0, C: 0 })[tier]++;
  const m = model.model(s);
  let nFields = 0, nNamed = 0, nRefs = 0, nGuessed = 0;
  const convertField = (f: LegacyField) => {
    nFields++;
    const name = glossary.get(f.l) ?? null;
    const { type, guessed } = fieldType(f);
    if (name) nNamed++;
    if (guessed) nGuessed++;
    const legacySource = f.t === 'ref' ? (SYNONYMS[f.l] || undefined) : undefined;
    if (f.t === 'ref') nRefs++;
    if (!name) {
      const u = unnamed.get(f.l) ?? { count: 0, types: new Set<string>(), legacySource };
      u.count++; u.types.add(f.t); unnamed.set(f.l, u);
    }
    return {
      name, type,
      ...(guessed ? { typeGuessed: true } : {}),
      ...(f.t === 'ref' ? { source: null, ...(legacySource ? { legacySource } : {}) } : {}),
      ...(f.m ? { required: true } : {}),
      label: { ar: f.l, ...(f.e ? { en: f.e } : {}) },
      ...(f.h ? { help: { ar: f.h } } : {}),
    };
  };
  const def = {
    id: `legacy.${s.m}.${s.id}`,
    module: s.m,
    kind: KIND[s.t] ?? 'unknown',
    tier,
    title: { ar: s.n, en: s.e },
    group: s.g,
    status: 'converted-unreviewed',
    tabs: m.tabs.map((t) => ({
      title: { ar: t.n },
      sections: [...t.secs, ...t.opts].map((sec) => ({ title: { ar: sec.n }, fields: sec.f.map(convertField) })),
      grids: t.grids.map((g) => ({ title: { ar: g.n }, columns: g.c.map(convertField) })),
    })),
    legacy: { id: s.id, file: 'data.js', logicFiles: hits },
    extraFields: true,
  };
  totalFields += nFields; totalNamed += nNamed; totalRefs += nRefs; totalGuessed += nGuessed;
  const file = join(outRoot, s.m, `${s.id}.screen.json`);
  mkdirSync(dirname(file), { recursive: true });
  writeFileSync(file, JSON.stringify(def, null, 2) + '\n');
  const csv = (v: string) => `"${v.replace(/"/g, '""')}"`;
  rows.push([s.id, s.m, KIND[s.t] ?? s.t, csv(s.n), csv(s.e), tier, csv(reason), nFields, nNamed, nRefs, nGuessed].join(','));
}

// --- reports ---------------------------------------------------------------------------------------
const reb = join(estrDir, 'docs', 'rebuild');
writeFileSync(join(reb, 'catalog-tiers.csv'), '﻿' + rows.join('\n') + '\n');
const unnamedRows = ['label_ar,legacy_types,screens_using_it,legacy_ref_target'];
[...unnamed.entries()].sort((a, b) => b[1].count - a[1].count).forEach(([l, u]) =>
  unnamedRows.push([`"${l.replace(/"/g, '""')}"`, [...u.types].join('|'), u.count, u.legacySource ?? ''].join(',')));
writeFileSync(join(reb, 'catalog-unnamed-fields.csv'), '﻿' + unnamedRows.join('\n') + '\n');

const modNames = new Map(catalog.modules.map((x) => [x[0], x[1]]));
const sum = { A: 0, B: 0, C: 0 };
const tableRows = Object.entries(tierCount).sort((a, b) => a[0].localeCompare(b[0])).map(([mod, c]) => {
  sum.A += c.A; sum.B += c.B; sum.C += c.C;
  return `| ${mod} | ${modNames.get(mod) ?? ''} | ${c.A} | ${c.B} | ${c.C} | ${c.A + c.B + c.C} |`;
});
const md = `# تصنيف كتالوج الشاشات (978 شاشة) — مُولَّد

> ولّده \`tools/catalog-converter/convert.ts\` من \`legacy/data.js\` و\`legacy/model.js\`. لا يُعدَّل يدويًا؛ يُعاد توليده.
> التصنيف **اقتراح آلي بقاعدة مكتوبة** ويحتاج مراجعة المالك قبل اعتماده.

## القاعدة
1. وحدة خارج نطاق المقاولات (القرار المحسوم 9، المعمارية §6): \`${[...TIER_C_MODULES].join('، ')}\` ← **ج مؤجل**.
2. مستند أو حركة (D/T/X) في وحدة أعمال داخل النطاق (\`${[...TIER_A_MODULES].join('، ')}\`) ← **أ منطق كامل**.
3. ملف رئيسي أو إعداد في وحدة داخل النطاق واسمه مستعمل في منطق الخادم القديم (\`server/*.cjs\` أو \`calc.js\`) ← **أ**.
4. مستند في وحدة منصة (basic، admin، ai، mobile) ← **أ** مع علامة مراجعة.
5. الباقي (ملفات رئيسية بسيطة، إعدادات، تقارير) ← **ب محرك شاشات**.

## النتيجة
| الوحدة | الاسم | أ منطق كامل | ب محرك شاشات | ج مؤجل | المجموع |
| --- | --- | --- | --- | --- | --- |
${tableRows.join('\n')}
| **المجموع** | | **${sum.A}** | **${sum.B}** | **${sum.C}** | **${sum.A + sum.B + sum.C}** |

## الحقول
- الحقول المحوَّلة: ${totalFields}. لها اسم من المسرد بمطابقة تامة: ${totalNamed}. بلا اسم (للمراجعة): ${totalFields - totalNamed}، بـ${unnamed.size} تسمية مختلفة في \`catalog-unnamed-fields.csv\`.
- حقول مرجعية: ${totalRefs}، كلها \`source: null\` حتى يُربط كل مرجع بكيان جديد؛ \`legacySource\` يحفظ هدفها في \`server/links.cjs\` حيث وُجد.
- حقول \`num\` قُسمت إلى money/quantity/percent/number بتخمين من التسمية: ${totalGuessed}، كلها معلَّمة \`typeGuessed: true\`.

## الملفات
- التعريفات: \`contracts/screens/_legacy-catalog/<module>/<id>.screen.json\` (حالتها \`converted-unreviewed\`)، ومخططها الصارم \`contracts/screens/legacy-screen.schema.json\`، والتحقق \`python tools/screens/verify_legacy.py\`.
- الجدول الكامل لكل شاشة: \`docs/rebuild/catalog-tiers.csv\`.
`;
writeFileSync(join(reb, 'catalog-tiers.md'), md);
console.log(`screens: ${catalog.screens.length} | A=${sum.A} B=${sum.B} C=${sum.C} | fields=${totalFields} named=${totalNamed} unnamedLabels=${unnamed.size} refs=${totalRefs} guessedTypes=${totalGuessed}`);
