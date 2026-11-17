// Converts the legacy ESTR 5.0 screen catalog (legacy/data.js + legacy/model.js) into draft
// screen definitions and a classification report.
//
//   node tools/catalog-converter/convert.ts --legacy ../legacy [--out contracts/screens/_draft] [--report docs/rebuild/catalog]
//
// The legacy folder is only read. Nothing here is production code and nothing is copied from the
// legacy implementation: its own modules are *executed* to learn what the old system really shows
// (model.js for the effective fields, server/links.cjs for the reviewed reference sources).
//
// Rules this tool follows (see .claude/skills/estr-screen-engine/SKILL.md):
//   * a field name comes from docs/glossary.md, or from the English label the catalog itself carries;
//     otherwise it is listed for review and gets a placeholder. No silent machine translation.
//   * a `ref` without a reviewed source is reported, never guessed.
//   * a screen without fields of its own is flagged: it must not be published as is.
import { createRequire } from 'node:module';
import { DatabaseSync } from 'node:sqlite';
import { createHash } from 'node:crypto';
import fs from 'node:fs';
import path from 'node:path';
import vm from 'node:vm';

type LegacyField = { l: string; t: string; h?: string; e?: string };
type LegacySection = { n: string; f: LegacyField[]; std?: number; mined?: number };
type LegacyGrid = { n: string; c: LegacyField[] };
type LegacyTab = { n: string; secs: LegacySection[]; opts: LegacySection[]; grids: LegacyGrid[] };
type LegacyScreen = {
  id: string; m: string; g: string; n: string; e: string; t: string;
  secs: unknown[]; opts: unknown[]; grids: unknown[]; acts: unknown[];
};
type SourceInfo = { label: string; kind: 'master' | 'party' | 'doc' | 'none'; target: string | null; targetName: string };

const args = new Map<string, string>();
for (let i = 2; i < process.argv.length; i += 2) args.set(process.argv[i].replace(/^--/, ''), process.argv[i + 1]);
const repoRoot = path.resolve(import.meta.dirname, '..', '..');
const legacyDir = path.resolve(args.get('legacy') ?? path.join(repoRoot, '..', 'legacy'));
const outDir = path.resolve(args.get('out') ?? path.join(repoRoot, 'contracts', 'screens', '_draft'));
const reportDir = path.resolve(args.get('report') ?? path.join(repoRoot, 'docs', 'rebuild', 'catalog'));

// ---------------------------------------------------------------- scope and module mapping
// Deferred by docs/target-architecture.md §6 (tier C): modules with no logic in ESTR 5.0.
const DEFERRED_BY_ARCHITECTURE = new Set(['hospital', 'education', 'travel', 'cars', 'freight', 'realestate', 'manufacturing', 'ecommerce']);
// Owner decision 2026-11-17 (ADR-018): point of sale, CRM and the service centre are in scope (ESTR is also sold as a
// standalone product), so nothing is "proposed deferred" any more. Kept as an empty set so the rule stays visible.
const PROPOSED_DEFERRED = new Set<string>();
const MODULE_MAP: Record<string, string> = {
  basic: 'master-data', accounting: 'finance.general-ledger', banks: 'finance.treasury', inventory: 'inventory',
  sales: 'sales', purchasing: 'procurement', contracting: 'contracting', projects: 'project-control',
  assets: 'finance.assets', payroll: 'people.payroll', hr: 'people.hr', admin: 'platform', gov: 'integrations',
  ai: 'ai', mobile: 'platform.mobile',
  pos: 'sales.point-of-sale', crm: 'crm', service: 'service-center',
};
const KIND: Record<string, string> = { M: 'master', D: 'document', S: 'settings', R: 'report', T: 'table', X: 'table' };

// ---------------------------------------------------------------- load legacy (read only)
const require = createRequire(import.meta.url);
const sandbox: { window: { ERP_DATA?: { modules: string[][]; screens: LegacyScreen[] } } } = { window: {} };
vm.runInNewContext(fs.readFileSync(path.join(legacyDir, 'data.js'), 'utf8'), sandbox, { filename: 'data.js' });
const catalog = sandbox.window.ERP_DATA;
if (!catalog) throw new Error('legacy/data.js did not define window.ERP_DATA');
const legacyModel = require(path.join(legacyDir, 'model.js')) as {
  model(s: LegacyScreen): { tabs: LegacyTab[] };
  schema(s: LegacyScreen): { fields: Map<string, LegacyField>; grids: Map<string, LegacyField[]> };
};
const legacyLinks = require(path.join(legacyDir, 'server', 'links.cjs')) as {
  createLinks(db: unknown, deps: unknown): { publicMap(s: LegacyScreen): { fields: Record<string, SourceInfo>; columns: Record<string, SourceInfo> } };
};
const screens = catalog.screens;
const screenById = new Map(screens.map(s => [s.id, s]));
const links = legacyLinks.createLinks(new DatabaseSync(':memory:'), {
  screens: screenById, catalog, form: (s: LegacyScreen) => legacyModel.schema(s), getScreen: (id: string) => screenById.get(id), strict: true,
});

// ---------------------------------------------------------------- evidence: does legacy logic name this screen?
const logicFiles = [
  ...fs.readdirSync(path.join(legacyDir, 'server')).filter(f => f.endsWith('.cjs')).map(f => path.join('server', f)),
  'calc.js',
];
const logicText = logicFiles.map(f => ({ file: f.replaceAll('\\', '/'), text: fs.readFileSync(path.join(legacyDir, f), 'utf8') }));
const escapeRe = (s: string) => s.replace(/[.*+?^${}()|[\]\\]/g, '\\$&');
function logicRefs(screenName: string): string[] {
  // The screen name as a whole quoted string or a whole regex body: 'أمر شراء', "أمر شراء", /أمر شراء/
  const re = new RegExp(`['"\`/]${escapeRe(screenName)}['"\`/]`);
  return logicText.filter(f => re.test(f.text)).map(f => f.file);
}

// ---------------------------------------------------------------- naming
const fold = (s: string) => s.normalize('NFKC').replace(/[ً-ْـ]/g, '').replace(/[إأآ]/g, 'ا').replace(/\s+/g, ' ').trim();
const glossary = new Map<string, string>();
{
  const file = path.join(repoRoot, 'docs', 'glossary.md');
  for (const line of fs.readFileSync(file, 'utf8').split('\n')) {
    const cells = line.split('|').map(c => c.trim());
    if (cells.length < 4 || cells[1] === 'العربي' || cells[1].startsWith('---') || !cells[1]) continue;
    const code = cells[2].split(/[ (]/)[0];
    if (/^[A-Za-z][A-Za-z0-9]*$/.test(code)) glossary.set(fold(cells[1]), code[0].toLowerCase() + code.slice(1));
  }
}
function camel(english: string): string {
  const words = english.replace(/[^A-Za-z0-9]+/g, ' ').trim().split(' ').filter(Boolean);
  if (!words.length) return '';
  const out = words.map((w, i) => (i === 0 ? w.toLowerCase() : w[0].toUpperCase() + w.slice(1).toLowerCase())).join('');
  return /^[0-9]/.test(out) ? `n${out}` : out;
}
const kebab = (english: string) => english.replace(/[^A-Za-z0-9]+/g, '-').replace(/^-+|-+$/g, '').toLowerCase();
const shortHash = (s: string) => createHash('sha256').update(s, 'utf8').digest('hex').slice(0, 8);
type Naming = { name: string; nameSource: 'glossary' | 'catalog-en' | 'unresolved' };
const unresolvedLabels = new Map<string, { count: number; screens: Set<string>; type: string }>();
function nameOf(field: LegacyField, screenId: string): Naming {
  const g = glossary.get(fold(field.l));
  if (g) return { name: g, nameSource: 'glossary' };
  const c = field.e ? camel(field.e) : '';
  if (c) return { name: c, nameSource: 'catalog-en' };
  const entry = unresolvedLabels.get(field.l) ?? { count: 0, screens: new Set<string>(), type: field.t };
  entry.count++; entry.screens.add(screenId); unresolvedLabels.set(field.l, entry);
  return { name: `u_${shortHash(field.l)}`, nameSource: 'unresolved' };
}

// ---------------------------------------------------------------- typing
// Legacy `num` is split into number | quantity | money | percent. The split is a label heuristic and is
// marked as such; the field's real type is decided when its entity is designed.
const PERCENT = /%|نسبة|معدل الضريبة/;
const QUANTITY = /كمية|الكمية|العدد|عدد |الرصيد الكمي|ساعات|الوزن|الطول|العرض|الارتفاع|المساحة|الحجم/;
const MONEY = /سعر|قيمة|القيمة|إجمالي|اجمالي|الصافي|صافي|مبلغ|المبلغ|تكلفة|التكلفة|ضريبة|خصم|الخصم|رصيد|مدين|دائن|المدفوع|المتبقي|راتب|الراتب|أجر|بدل|عمولة|غرامة|دفعة|قسط|ثمن|مصروف|إيراد|ربح|تخفيض|استقطاع/;
function numKind(label: string): string {
  if (PERCENT.test(label)) return 'percent';
  if (MONEY.test(label)) return 'money';
  if (QUANTITY.test(label)) return 'quantity';
  return 'number';
}

// ---------------------------------------------------------------- conversion
type OutField = Record<string, unknown>;
type Stats = { fields: number; refs: number; refsNoSource: number; unresolvedNames: number; moneyNoClass: number; numHeuristic: number };
function convertField(f: LegacyField, s: LegacyScreen, src: SourceInfo | undefined, used: Map<string, number>, stats: Stats): OutField {
  const naming = nameOf(f, s.id);
  let name = naming.name;
  const n = (used.get(name) ?? 0) + 1; used.set(name, n);
  const review: string[] = [];
  if (n > 1) { name = `${name}${n}`; review.push('duplicateName'); }
  if (naming.nameSource === 'unresolved') { review.push('name'); stats.unresolvedNames++; }
  const out: OutField = { name, nameSource: naming.nameSource, label: f.e ? { ar: f.l, en: f.e } : { ar: f.l } };
  stats.fields++;
  if (f.t === 'num') {
    out.type = numKind(f.l); out.typeSource = 'heuristic'; stats.numHeuristic++; review.push('numericKind');
    if (out.type === 'money') { out.moneyClass = null; stats.moneyNoClass++; review.push('moneyClass'); }
  } else out.type = f.t;
  if (f.t === 'ref') {
    stats.refs++;
    if (src && src.kind === 'master' && src.target) out.source = { kind: 'master', legacyScreen: src.target, legacyName: src.targetName };
    else if (src && src.kind === 'party') out.source = { kind: 'party' };
    else if (src && src.kind === 'doc') out.source = { kind: 'document' };
    else { out.source = null; stats.refsNoSource++; review.push('source'); }
  }
  if (f.h) out.help = { ar: f.h };
  if (review.length) out.review = review;
  return out;
}

type Row = Record<string, string | number>;
const rows: Row[] = [];
const usedIds = new Map<string, string>();
const tierCount: Record<string, number> = { A: 0, B: 0, C: 0 };
const perModule = new Map<string, { A: number; B: number; C: number }>();
const totals: Stats = { fields: 0, refs: 0, refsNoSource: 0, unresolvedNames: 0, moneyNoClass: 0, numHeuristic: 0 };
let standardFormOnly = 0;
fs.rmSync(outDir, { recursive: true, force: true });

for (const original of screens) {
  const s = structuredClone(original);       // model() caches on the object and may append a column; never touch the loaded catalog
  const ownContent = s.secs.length + s.opts.length + s.grids.length > 0;
  const tabs = legacyModel.model(s).tabs;
  const sources = links.publicMap(structuredClone(original));
  const refs = logicRefs(s.n);
  const stats: Stats = { fields: 0, refs: 0, refsNoSource: 0, unresolvedNames: 0, moneyNoClass: 0, numHeuristic: 0 };
  const used = new Map<string, number>();

  // tier
  let tier: 'A' | 'B' | 'C', reason: string;
  if (DEFERRED_BY_ARCHITECTURE.has(s.m)) { tier = 'C'; reason = 'module deferred by target-architecture §6'; }
  else if (PROPOSED_DEFERRED.has(s.m)) { tier = 'C'; reason = 'PROPOSED: module outside MASTER-PROMPT scope 9 and without legacy logic; owner to confirm'; }
  else if (refs.length) { tier = 'A'; reason = 'named by legacy logic'; }
  else if (s.t === 'D') { tier = 'A'; reason = 'document in an in-scope module'; }
  else if (s.t === 'R' || s.t === 'T' || s.t === 'X') { tier = 'A'; reason = 'report or operational table in an in-scope module'; }
  else { tier = 'B'; reason = s.t === 'S' ? 'settings without logic of its own' : 'simple master without logic of its own'; }

  const newModule = MODULE_MAP[s.m] ?? `deferred.${s.m}`;
  let id = `${newModule}.${kebab(s.e) || s.id}`;
  if (usedIds.has(id)) id = `${id}-${s.id}`;
  usedIds.set(id, s.id);

  const outTabs = tabs.map((tab, ti) => {
    const sections: unknown[] = [];
    const pairs: [LegacySection[], string, string][] = [[tab.secs, 's', 'section'], [tab.opts, 'o', 'options']];
    for (const [list, code, kind] of pairs) {
      list.forEach((sec, si) => sections.push({
        kind, title: { ar: sec.n }, standard: !!sec.std,
        fields: sec.f.map((f, fi) => ({ ...convertField(f, s, sources.fields[`t${ti}${code}${si}-${fi}`], used, stats), legacyKey: `t${ti}${code}${si}-${fi}` })),
      }));
    }
    const grids = tab.grids.map((g, gi) => {
      const usedCols = new Map<string, number>();
      return {
        title: { ar: g.n }, legacyKey: `${ti}_${gi}`,
        columns: g.c.map((c, ci) => ({ ...convertField(c, s, sources.columns[`${ti}_${gi}:${ci}`], usedCols, stats), legacyKey: `${ti}_${gi}:${ci}` })),
      };
    });
    return { title: { ar: tab.n }, sections, grids };
  });

  const definition = {
    $schema: '../../../screen.schema.json',
    id, module: newModule, kind: KIND[s.t] ?? 'table',
    title: { ar: s.n, en: s.e },
    draft: true,
    conversion: {
      tier, reason, legacyId: s.id, legacyModule: s.m, legacyGroup: s.g, legacyType: s.t,
      logicRefs: refs, catalogHasOwnFields: ownContent,
      publishable: ownContent && stats.unresolvedNames === 0 && stats.refsNoSource === 0,
    },
    tabs: outTabs,
  };
  const file = path.join(outDir, `tier-${tier.toLowerCase()}`, newModule, `${id.slice(newModule.length + 1)}.screen.json`);
  fs.mkdirSync(path.dirname(file), { recursive: true });
  fs.writeFileSync(file, JSON.stringify(definition, null, 1) + '\n');

  if (!ownContent) standardFormOnly++;
  tierCount[tier]++;
  const pm = perModule.get(s.m) ?? { A: 0, B: 0, C: 0 }; pm[tier]++; perModule.set(s.m, pm);
  for (const k of Object.keys(totals) as (keyof Stats)[]) totals[k] += stats[k];
  rows.push({
    id, legacy_id: s.id, legacy_module: s.m, module: newModule, type: s.t, name_ar: s.n, name_en: s.e, tier, reason,
    logic_refs: refs.join(' '), fields: stats.fields, refs: stats.refs, refs_without_source: stats.refsNoSource,
    unresolved_names: stats.unresolvedNames, own_fields: ownContent ? 'yes' : 'no',
  });
}

// ---------------------------------------------------------------- reports
fs.mkdirSync(reportDir, { recursive: true });
const csv = (v: string | number) => { const t = String(v); return /[",\n]/.test(t) ? `"${t.replaceAll('"', '""')}"` : t; };
const header = Object.keys(rows[0]);
fs.writeFileSync(path.join(reportDir, 'classification.csv'), '﻿' + [header.join(','), ...rows.map(r => header.map(h => csv(r[h])).join(','))].join('\n') + '\n');
const review = [...unresolvedLabels.entries()].sort((a, b) => b[1].count - a[1].count);
fs.writeFileSync(path.join(reportDir, 'names-to-review.csv'), '﻿' + ['label_ar,type,occurrences,screens,placeholder',
  ...review.map(([label, v]) => [csv(label), v.type, v.count, v.screens.size, `u_${shortHash(label)}`].join(','))].join('\n') + '\n');

const moduleTitle = new Map(catalog.modules.map(m => [m[0], m[1]]));
const md: string[] = [];
md.push('# تصنيف كتالوج الشاشات', '',
  '> مولَّد بـ`tools/catalog-converter/convert.ts` من `legacy/data.js` و`legacy/model.js`. لا يُعدَّل يدويًا؛ أعد تشغيل الأداة.', '',
  `عدد الشاشات: **${screens.length}**. الطبقات معرّفة في \`docs/target-architecture.md\` §6.`, '',
  '| الطبقة | العدد | المعنى |', '| --- | --- | --- |',
  `| أ: منطق كامل | ${tierCount.A} | كيان typed وقواعد BR وحالات ذهبية |`,
  `| ب: محرك الشاشات | ${tierCount.B} | \`SimpleMaster\` + تعريف شاشة، بلا كود لكل شاشة |`,
  `| ج: مؤجل | ${tierCount.C} | التعريف محفوظ ولا يُفعَّل |`, '',
  '## حسب الوحدة', '', '| الوحدة القديمة | الاسم | الوحدة الجديدة | أ | ب | ج |', '| --- | --- | --- | --- | --- | --- |');
for (const [m, c] of [...perModule.entries()].sort((a, b) => (b[1].A + b[1].B + b[1].C) - (a[1].A + a[1].B + a[1].C)))
  md.push(`| ${m} | ${moduleTitle.get(m) ?? ''} | ${MODULE_MAP[m] ?? `deferred.${m}`} | ${c.A} | ${c.B} | ${c.C} |`);
md.push('', '## ما يحتاج مراجعة قبل النشر', '',
  '| البند | العدد |', '| --- | --- |',
  `| حقول وأعمدة (بعد تطبيق model.js) | ${totals.fields} |`,
  `| حقول مرجعية | ${totals.refs} |`,
  `| حقول مرجعية بلا مصدر محدد | ${totals.refsNoSource} |`,
  `| حقول بلا اسم كود (لا في المسرد ولا تسمية إنجليزية في الكتالوج) | ${totals.unresolvedNames} |`,
  `| تسميات مختلفة بلا اسم كود | ${unresolvedLabels.size} |`,
  `| حقول رقمية قُسمت بالاستدلال (رقم/كمية/مبلغ/نسبة) | ${totals.numHeuristic} |`,
  `| حقول مالية بلا فئة مال | ${totals.moneyNoClass} |`,
  `| شاشات بلا حقول خاصة بها (النموذج القياسي فقط)، لا تُنشر كما هي | ${standardFormOnly} |`, '',
  '## قاعدة التصنيف', '',
  '1. وحدة مؤجلة بنص المعمارية (§6): ج.',
  '2. نقاط البيع وخدمة العملاء ومركز الخدمة داخل النطاق بقرار المالك (ADR-018).',
  '3. شاشة يذكرها منطق إستر 5.0 باسمها (في `server/*.cjs` أو `calc.js`): أ.',
  '4. مستند أو تقرير أو جدول تشغيلي في وحدة داخل النطاق: أ.',
  '5. ملف رئيسي أو إعدادات بلا منطق خاص: ب.', '',
  'الملفات: `classification.csv` (سطر لكل شاشة مع الدليل)، `names-to-review.csv` (التسميات التي تحتاج اسم كود في المسرد)، والتعريفات المسودة في `contracts/screens/_draft/`.', '');
fs.writeFileSync(path.join(reportDir, 'summary.md'), md.join('\n'));

console.log(JSON.stringify({ screens: screens.length, tiers: tierCount, standardFormOnly, ...totals, distinctUnresolvedLabels: unresolvedLabels.size, glossaryTerms: glossary.size }, null, 1));
