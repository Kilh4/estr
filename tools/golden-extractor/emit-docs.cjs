'use strict';
// Writes the rule tables of docs/business-rules/{accounting,ledger-controls,close,matching,project-cost}.md and the legacy-equivalence
// section of workflow.md from golden/scope/phase-2-3.json, emit-specs.cjs and the status of each generated case file. Only the block
// between the markers is replaced, so text written around it by hand stays (tested by emit-docs.test.cjs).
//   node tools/golden-extractor/emit-docs.cjs [--check]
const fs = require('node:fs');
const path = require('node:path');
const { SPECS } = require('./emit-specs.cjs');

const repo = path.resolve(__dirname, '..', '..');
const BEGIN = '<!-- golden-rules:begin (tools/golden-extractor/emit-docs.cjs) -->', END = '<!-- golden-rules:end -->';
const OWNER_WF04 = 'قرار المالك 2026-11-26 (مُلزِم): BR-WF04 «لا يقرر صاحب الطلب في طلبه، ولا مسؤول النظام» يسري على كل اعتماد في هذه القواعد، ومنها القيود وأوامر الشراء والاستلام وفواتير المشتريات والمصروف المقدم وإغلاق العهدة (`docs/business-rules/workflow.md`). حيث اعتمد منشئ المستند مستنده في إستر 5.0، تحمل الحالة الذهبية معتمدًا ثانيًا معلنًا (`substitute_for`) ورفض محاولة المنشئ، والنتيجة القديمة في `difference.legacy_actual` وحدها.';
const HEAD = {
  accounting: ['قواعد المحاسبة الأساسية: القوائم والترحيل والإقفال السنوي والضريبة', 'قواعد إستر 5.0 الحسابية التي تُنقل بحالات ذهبية مسجَّلة من تشغيله (المرحلة 2). الأرقام في الحالات مقروءة من التسجيل ومُعادة الحساب بمرجع مستقل `tools/reference-calcs/estr_ref.py`.'],
  'ledger-controls': ['ضوابط الأستاذ العام', 'الحسابات النظامية والتجميد والعكس والمصروف المقدم والالتزامات والموازنة والتوزيع وتوزيع الأرباح ومراجعة الحسابات (المرحلة 2).'],
  close: ['إقفال الشهر والتسوية البنكية', 'فحوص الإقفال ومن يُعدّ ومن يقفل وإعادة الفتح والمطابقة مع الأستاذ والتسوية البنكية (المرحلة 2).'],
  matching: ['المطابقة الثلاثية للفواتير', 'كمية الفاتورة مقابل المقبول، وسعرها مقابل أمر الشراء ضمن السماح، وتجاوز الفرق (المرحلة 3).'],
  'project-cost': ['تكلفة المشروع: الالتزام والعهدة والتوقع ومتابعة المشتريات', 'أمر الشراء يلتزم بموازنة البند والاستلام يفكّه، والعهدة النقدية، والمتبقي حتى الإكمال والأعمال تحت التنفيذ وإصدارات الموازنة، وصفحة المشروع ومتابعة أوامر الشراء (المرحلة 3). ما لا يسمّيه اختبار قديم باسمه (BR-F02 وBR-F06 وBR-F07 وBR-PC02 وBR-PT02) استُخرج بالمعنى ويُعرض على المحاسب أولًا ثم مدير المشروع.'],
};
const STATUS = { needs_example: 'يحتاج مثالًا', new_behaviour: 'سلوك جديد بفرق موثّق', recorded: 'مسجَّلة' };

/** The status written in the generated case file (emit-cases.cjs decides it), so the table never disagrees with the case. */
function caseStatus(file) {
  const m = fs.existsSync(file) ? /^status: (\w+)$/m.exec(fs.readFileSync(file, 'utf8')) : null;
  if (!m) throw new Error(`${file}: no case file or no status; run emit-cases.cjs first`);
  return m[1];
}

function rows(scope, doc, statusOf) {
  return scope.rules.filter(r => SPECS[r.id] && SPECS[r.id].doc === doc).map(r => {
    const s = SPECS[r.id], rel = `golden/${s.dir}/${r.id}-${s.slug}.case.yaml`;
    if (s.noCase || r.evidence === 'to_record') return `| ${r.id} | ${r.legacy_rule.replace(/\|/g, '/')} | ${r.legacy_tests.map(t => `\`legacy/test/${t}.test.cjs\``).join('، ') || '—'} | — | لا حالة بعد: ${r.record_note || 'لم يُسجَّل اختبارها'} |`;
    const how = r.evidence === 'by-meaning' ? 'بالمعنى' : 'باسمها في الاختبار';
    const test = s.file && r.legacy_tests.includes(s.file) ? s.file : r.legacy_tests[0];
    return `| ${r.id} | ${r.legacy_rule.replace(/\|/g, '/')} | \`legacy/test/${test}.test.cjs\` (${how}) | \`${rel}\` | ${STATUS[statusOf(rel)]}؛ بانتظار المرحلة |`;
  });
}

function block(lines) {
  return `${BEGIN}\n${OWNER_WF04}\n\n| المعرّف | القاعدة (نص إستر 5.0) | الاختبار القديم | الحالة الذهبية | الحالة |\n| --- | --- | --- | --- | --- |\n${lines.join('\n')}\n${END}\n`;
}

/** Replaces the marked block of `old` (plain string search: no pattern to escape), or appends one after `intro`. */
function replaceBlock(old, next, intro) {
  const from = old.indexOf(BEGIN);
  if (from < 0) return `${old.trimEnd()}\n\n${intro}\n\n${next}`;
  const to = old.indexOf(END, from);
  if (to < 0) throw new Error(`a begin marker without ${END}`);
  let after = to + END.length;
  if (old[after] === '\r') after++;
  if (old[after] === '\n') after++;
  return old.slice(0, from) + next + old.slice(after);
}

function fresh(doc, next) {
  return `# ${HEAD[doc][0]}\n\nالمصدر: \`legacy/docs/business-rules.md\` (إستر 5.0) و\`docs/rebuild/MASTER-PLAN-2026-11-25.md\` البند A2. ${HEAD[doc][1]}\n\nلا قيمة متوقعة في الحالات تُكتب باليد (AGENTS.md): كلها من \`golden/_recorded\` أو من \`estr_ref.py\`، وتوقيع \`approved_by\` ينتظر المحاسب.\n\n${next}`;
}

const WORKFLOW_INTRO = '## المكافئات من إستر 5.0 (BR-P01 .. BR-P08)\n\nقواعد الاعتماد في إستر 5.0 وحالاتها الذهبية المسجَّلة؛ تُقابل BR-WF03 وBR-WF04 وBR-WF05 وBR-WF06 أعلاه.';

function main() {
  const check = process.argv.includes('--check');
  const scope = JSON.parse(fs.readFileSync(path.join(repo, 'golden', 'scope', 'phase-2-3.json'), 'utf8'));
  const statusOf = rel => caseStatus(path.join(repo, rel));
  let differ = 0;
  for (const doc of [...Object.keys(HEAD), 'workflow']) {
    const file = path.join(repo, 'docs', 'business-rules', `${doc}.md`);
    const lines = rows(scope, doc, statusOf), next = block(lines);
    const old = fs.existsSync(file) ? fs.readFileSync(file, 'utf8') : null;
    const text = old === null ? fresh(doc, next) : replaceBlock(old, next, doc === 'workflow' ? WORKFLOW_INTRO : '');
    if (text !== old) { differ++; if (!check) fs.writeFileSync(file, text); }
    console.log(`${doc}.md: ${lines.length} rules${text !== old ? (check ? ' (differs)' : ' (written)') : ''}`);
  }
  if (check && differ) process.exit(1);
}

if (require.main === module) main();
module.exports = { replaceBlock, block, BEGIN, END };
