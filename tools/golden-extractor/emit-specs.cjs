'use strict';
// One entry per rule in golden/scope/phase-2-3.json that has recorded evidence. A spec says WHERE in the recording to look; it never
// contains a value the case will expect:
//   file     trace file (golden/_recorded/traces/<file>.jsonl)       test   text the recorded test name contains
//   dir/slug where the case is written                              doc    docs/business-rules/<doc>.md
//   expects  [{ at: 'L<line> <METHOD> <path prefix>', project: { name: 'path in the recorded response' } }]
//            `at` may also be '<METHOD> <path prefix>#<n>' (n-th matching call of the test; -1 is the last)
//   drop     calls of the test that are not part of the rule (the legacy test's own scaffolding)
//   learn    an id the legacy test read from a response and used later: { from, at, path, name, kind? } (kind: the route's param kind, default 'record')
//   clock    the case depends on the day it was recorded (the legacy test used the real clock)
//   BR-WF03 / BR-WF04 on every approval (owner decision 2026-11-26) are applied to every case by emit-duties.cjs; a spec only says
//   where the recording needs help:
//   retarget   reads that showed the creator his own request (BR-WF08): made by the declared substitute   [{ at, rule }]
//   adjust     a recorded value the substitute changes: how 'substitute' (the creator's name becomes the substitute's) or
//              'holders' (estr_ref.py step_holders over the case's actors)                              [{ at, key, how }]
//   legacyOnly reads of a document ESTR never lets through (they move to difference.legacy_actual)     [selectors]
//   difference.recipes   rule-specific parts of the difference block (emit-cases.cjs RECIPES)
//   notes      open questions and source readings for the accountant (never an expected value)
//   status     only to force one; otherwise new_behaviour when the case has a difference block, else recorded
//   noCase     why the recording cannot give this rule a case (no step shows the behaviour); no file is written, coverage shows it missing
const J = 'POST /api/screens/s8f9c19f/records';

const SPECS = {
  // ---------------------------------------------------------------- approvals5 (BR-P01 .. BR-P08)
  'BR-P01': {
    file: 'approvals5', test: 'BR-P01/P02', dir: 'workflow', slug: 'chain-opens-covering-steps-in-order', doc: 'workflow',
    title: 'مسار الاعتماد يفتح الخطوات التي يغطيها المبلغ بالترتيب، والخطوة الأخيرة وحدها تعتمد المستند',
    expects: [
      { at: 'L13 GET /api/approvals/routes', project: { holders_per_step: 'items[0].steps[*].holders' } },
      { at: 'L17 POST /api/screens/s6b615f7/records/7/action', project: { step: 'approval.step', of: 'approval.of', step_name: 'approval.name' } },
      { at: 'L25 POST /api/screens/s6b615f7/records/7/action', project: { status: 'status', next_step_name: 'approval.next.name' } },
      { at: 'L28 POST /api/screens/s6b615f7/records/7/action', project: { status: 'status' } },
      { at: 'L29 GET /api/approvals/trail', project: { step_names: 'items[*].stepName', step_statuses: 'items[*].status', acted_by: 'items[*].actedBy', first_comment: 'items[0].comment', waiting: 'waiting' } },
      { at: 'L31 POST /api/screens/s6b615f7/records/8/action', project: { step_name: 'approval.name' } },
      { at: 'L32 POST /api/screens/s6b615f7/records/8/action', project: { status: 'status' } },
    ],
    adjust: [
      { at: 'L13 GET /api/approvals/routes', key: 'holders_per_step', how: 'holders' },
      { at: 'L29 GET /api/approvals/trail', key: 'acted_by', how: 'substitute' },
    ],
  },
  'BR-P02': {
    file: 'approvals5', test: 'BR-P01/P02', dir: 'workflow', slug: 'who-acts-on-a-step', doc: 'workflow',
    title: 'يتصرف في الخطوة من يحمل دورها في موقع يغطي المستند؛ غيره يُرفض ولا يرى الخطوة في صندوقه',
    expects: [
      { at: 'L22 GET /api/approvals/inbox', project: { total: 'total' } },
      { at: 'L23 GET /api/approvals/inbox', project: { total: 'total', step_name: 'items[0].step' } },
      { at: 'L26 GET /api/approvals/inbox', project: { total: 'total' } },
      { at: 'L28 POST /api/screens/s6b615f7/records/7/action', project: { status: 'status' } },
    ],
    retarget: [{ at: 'L23 GET /api/approvals/inbox', rule: 'BR-WF08' }],
    difference: { recipes: ['P02'] },
  },
  'BR-P03': {
    file: 'approvals5', test: 'BR-P03', dir: 'workflow', slug: 'rejection-closes-chain-resend-starts-new', doc: 'workflow',
    title: 'الرفض في أي خطوة يرفض المستند ويغلق المسار، والإرسال من جديد يبدأ مسارًا جديدًا من أول خطوة',
    expects: [
      { at: 'L50 POST /api/screens/s6b615f7/records/7/action', project: { status: 'status' } },
      { at: 'L53 POST /api/screens/s6b615f7/records/7/action', project: { step_name: 'approval.name' } },
      { at: 'L54 GET /api/approvals/trail', project: { step_statuses: 'items[*].status', second_comment: 'items[1].comment' } },
    ],
  },
  'BR-P04': {
    file: 'approvals5', test: 'BR-P04', dir: 'workflow', slug: 'one-person-never-two-steps', doc: 'workflow',
    title: 'لا يعتمد شخص واحد خطوتين من مسار المستند نفسه',
    expects: [{ at: 'L69 POST /api/screens/s6b615f7/records/7/action', project: { status: 'status' } }],
  },
  'BR-P05': {
    file: 'approvals5', test: 'BR-P05', dir: 'workflow', slug: 'delegation-carries-authority-and-is-recorded', doc: 'workflow', clock: true,
    title: 'التفويض ينقل صلاحية صاحبه وحدوده في فترته، يُسجَّل «نيابة عن»، ويسقط فور إلغائه',
    expects: [
      { at: 'L90 POST /api/approvals/delegations', project: { active: 'active' } },
      { at: 'L91 GET /api/approvals/inbox', project: { on_behalf_of: 'items[0].onBehalfOf' } },
      { at: 'L93 POST /api/screens/s6b615f7/records/7/action', project: { status: 'status' } },
      { at: 'L94 GET /api/screens/s6b615f7/records/7/audit', project: { first_action: 'items[0].action', first_by: 'items[0].by', first_reason: 'items[0].reason' } },
      { at: 'L102 GET /api/approvals/trail', project: { acted_by: 'items[1].actedBy', on_behalf_of: 'items[1].onBehalfOf' } },
      { at: 'L108 DELETE /api/approvals/delegations', project: { revoked: 'revoked' } },
    ],
    // The first order (L85) is sent before the test creates any route (L95): BR-WF03 refuses that submit, so the reads legacy made of
    // that order are legacy-only. The delegation itself is still asserted on the second and third orders (L99-L110).
    legacyOnly: ['L91 GET /api/approvals/inbox'],
  },
  'BR-P06': {
    file: 'approvals5', test: 'BR-P06', dir: 'workflow', slug: 'creator-never-approves-own-document', doc: 'workflow',
    title: 'لا يعتمد المستخدم مستندًا أنشأه بنفسه، ولا يظهر في صندوقه',
    drop: ['L122 PUT /api/approvals/settings', 'L123 PUT /api/approvals/settings'],
    expects: [
      { at: 'L128 GET /api/approvals/inbox', project: { total: 'total' } },
      { at: 'L130 POST /api/screens/s6b615f7/records/7/action', project: { status: 'status' } },
    ],
    difference: { recipes: ['P06'] },
  },
  'BR-P07': {
    file: 'approvals5', test: 'BR-P07', dir: 'workflow', slug: 'conflicting-jobs-not-assigned-together', doc: 'workflow',
    title: 'أزواج الأدوار المتعارضة لا تُسند لمستخدم واحد، وتقرير يكشف من جمع بينها قبل القاعدة',
    expects: [
      { at: 'L143 POST /api/approvals/sod', project: { pair_count: 'items.length' } },
      { at: 'L145 GET /api/approvals/sod/report', project: { users: 'items[*].userName' } },
    ],
  },
  'BR-P08': {
    file: 'approvals5', test: 'BR-P08', dir: 'workflow', slug: 'route-edit-does-not-change-chain-in-progress', doc: 'workflow',
    title: 'تعديل المسار بعد بدء مستند لا يغيّر خطة المستند، والمسارات تُفحص عند الحفظ',
    expects: [
      { at: 'L168 POST /api/screens/s6b615f7/records/7/action', project: { status: 'status' } },
      { at: 'L170 POST /api/screens/s6b615f7/records/7/action', project: { status: 'status' } },
    ],
  },

  // ---------------------------------------------------------------- accounts5 (BR-AC01 .. BR-AC05)
  'BR-AC01': {
    file: 'accounts5', test: 'BR-AC01/AC02', dir: 'accounting', slug: 'income-statement-from-ledger-rolled-up-by-chart', doc: 'accounting',
    title: 'قائمة الدخل من القيود المرحّلة: إيرادات − تكاليف مباشرة = مجمل الربح، − مصروفات = صافي الربح، مجمّعة بشجرة الدليل',
    expects: [
      { at: 'L32 GET /api/accounts/income', project: {
        revenue_total: 'sections[class=revenue].totalText', cost_total: 'sections[class=cost].totalText', gross_profit: 'grossProfitText',
        expense_total: 'sections[class=expense].totalText', net_profit: 'netProfitText',
        revenue_rows_code: 'sections[class=revenue].accounts[*].code', revenue_rows_header: 'sections[class=revenue].accounts[*].header',
        revenue_rows_amount: 'sections[class=revenue].accounts[*].amountText', prior_year_net_profit: 'comparison.netProfitText' } },
    ],
  },
  'BR-AC02': {
    file: 'accounts5', test: 'BR-AC01/AC02', dir: 'accounting', slug: 'balance-sheet-equation-as-of-a-date', doc: 'accounting',
    title: 'الميزانية في تاريخ: الأصول = الخصوم + حقوق الملكية + أرباح الفترة غير المقفلة، وما رُحِّل حتى ذلك التاريخ فقط',
    expects: [
      { at: 'L33 GET /api/accounts/balance', project: {
        total_assets: 'totalAssetsText', liabilities_total: 'sections[class=liability].totalText', equity_total: 'sections[class=equity].totalText',
        current_profit: 'currentProfitText', total_liabilities_and_equity: 'totalLiabilitiesAndEquityText', balanced: 'balanced',
        asset_rows_code: 'sections[class=asset].accounts[*].code', asset_rows_amount: 'sections[class=asset].accounts[*].amountText' } },
      { at: 'L34 GET /api/accounts/balance', project: { total_assets: 'totalAssetsText' } },
    ],
  },
  'BR-AC03': {
    file: 'accounts5', test: 'BR-AC03', dir: 'accounting', slug: 'postings-to-detail-accounts-only', doc: 'accounting',
    title: 'لا ترحيل على حساب رئيسي له حسابات فرعية: يُرفض في سند القيد وفي قاعدة الترحيل',
    expects: [{ at: 'L70 POST /api/ledger/rules', project: { debit_account: 'items[0].debitAccount', credit_account: 'items[0].creditAccount', enabled: 'items[0].enabled' } }],
  },
  'BR-AC04': {
    file: 'accounts5', test: 'BR-AC04', dir: 'accounting', slug: 'year-end-entry-once-and-year-keeps-its-result', doc: 'accounting',
    title: 'قيد إقفال السنة يغلق الإيرادات والمصروفات في الأرباح المبقاة مرة واحدة، وتبقى نتيجة السنة ظاهرة والميزانية متوازنة',
    learn: [{ from: 'L106 POST /api/accounts/year-end', at: 'L106 POST /api/accounts/year-end', path: 'journal.recordId', name: 'closing_entry' }],
    // ESTR needs a route before the first journal is sent (BR-WF03), so the case declares one in given; the route the legacy test
    // creates only later for the same document (L105, to show the year-end entry is not held by a route) would be a second route
    // for the same document and unit, refused in ESTR (BR-WF01): it is legacy-only, and the declared route plays its part.
    legacyOnly: ['L105 POST /api/approvals/routes'],
    expects: [
      { at: 'L106 POST /api/accounts/year-end/2026', project: { net_profit: 'netProfitText' } },
      { at: 'L107 GET /api/screens/s8f9c19f/records/23', project: { status: 'status' } },
      { at: 'L109 GET /api/accounts/income', project: { net_profit: 'netProfitText' } },
      { at: 'L110 GET /api/accounts/balance', project: { current_profit: 'currentProfitText', balanced: 'balanced',
        equity_rows_code: 'sections[class=equity].accounts[*].code', equity_rows_amount: 'sections[class=equity].accounts[*].amountText' } },
      { at: 'L111 GET /api/ledger/trial-balance', project: { balanced: 'balanced', revenue_account_balance: 'items[account=4102].balance' } },
      { at: 'L112 GET /api/accounts/income', project: { net_profit: 'netProfitText' } },
    ],
  },
  'BR-AC05': {
    file: 'accounts5', test: 'BR-AC05', dir: 'accounting', slug: 'vat-summary-output-minus-input', doc: 'accounting',
    title: 'ملخص ضريبة القيمة المضافة: المخرجات − المدخلات = المستحق أو المسترد، وهو ملخص داخلي لا نموذج الإقرار الرسمي',
    expects: [{ at: 'L150 GET /api/accounts/vat', project: { output: 'outputText', input: 'inputText', net: 'netText', position: 'position', note: 'note' } }],
  },

  // ---------------------------------------------------------------- gl9 (BR-GL01 .. BR-GL10)
  'BR-GL01': {
    file: 'gl9', test: 'BR-GL01', dir: 'ledger-controls', slug: 'system-account-refuses-manual-entries', doc: 'ledger-controls',
    title: 'الحساب النظامي لا يقبل قيدًا يدويًا؛ الاستثناء يفتحه لشخص وجهة وفترة واحدة فقط',
    expects: [
      { at: 'L13 PUT /api/gl/system-accounts', project: { system_accounts: '[*]' } },
      { at: 'L17 GET /api/ledger/statement', project: { closing: 'closing' } },
      { at: 'L25 POST /api/screens/s8f9c19f/records/14/action', project: { status: 'status' } },
    ],
  },
  'BR-GL02': {
    file: 'gl9', test: 'BR-GL02', dir: 'ledger-controls', slug: 'frozen-account-takes-nothing-in-its-window', doc: 'ledger-controls',
    title: 'الحساب المجمَّد لا يقبل حركة في نافذته من أي مستند، ويقبلها بعدها',
    expects: [{ at: 'L48 POST /api/screens/s8f9c19f/records/13/action', project: { status: 'status' } }],
  },
  'BR-GL03': {
    file: 'gl9', test: 'BR-GL03', dir: 'ledger-controls', slug: 'reversal-once-by-mirror-entry', doc: 'ledger-controls',
    title: 'القيد المرحَّل يُعكس مرة واحدة بقيد مرآة وبسبب، ولا يُعكس القيد العكسي',
    learn: [{ from: 'L65 POST /api/gl/reverse/12', at: 'L68 GET /api/gl', path: 'reversals[0].reversal_id', name: 'reversal_entry' }],
    expects: [
      { at: 'L65 POST /api/gl/reverse/12', project: { status: 'status' } },
      { at: 'L66 GET /api/ledger/statement', project: { closing: 'closing' } },
    ],
  },
  'BR-GL04': {
    file: 'gl9', test: 'BR-GL04', dir: 'ledger-controls', slug: 'prepaid-expense-recognised-by-days', doc: 'ledger-controls',
    title: 'المصروف المقدم يُرحَّل أصلًا ثم يُستحق شهريًا بالأيام ويُحمَّل على المشروع، وخطة السداد بالدورية',
    expects: [
      { at: 'L86 POST /api/gl/prepaid', project: { first_month_amount: 'schedule[0].amount', second_month_amount: 'schedule[1].amount', payment_amounts: 'payments[*].amount' } },
      { at: 'L88 GET /api/ledger/statement', project: { closing: 'closing' } },
      { at: 'L89 POST /api/gl/prepaid/1/action', project: { recognised: 'recognised', remaining: 'remaining' } },
      { at: 'L90 GET /api/ledger/statement', project: { closing: 'closing' } },
      { at: 'L91 GET /api/ledger/statement', project: { closing: 'closing' } },
      { at: 'L93 GET /api/costs/projects/13', project: { actual: 'lines[code=01-100].actual' } },
    ],
    notes: [
      'سؤال للمحاسب (خطة السداد): إستر 5.0 (server/gl.cjs createPrepaid) يعدّ أشهر الفترة round(الأيام ÷ 30.4) لا الأشهر التقويمية، فيقسم المبلغ على هذا العدد. المرجع estr_ref.py يعدّ الأشهر التقويمية التي تمسها الفترة. المثال المسجَّل (2026-01-01 إلى 2026-12-31، ربع سنوي) يعطي 12 شهرًا بالطريقتين، لكنهما تختلفان في فترات أخرى (مثلًا 2026-01-31 إلى 2026-03-01: 30 يومًا = شهر واحد في القديم، وثلاثة أشهر تقويمية). أي العدّين هو القاعدة؟ لم يُعتمد 30.4 في إستر الجديد حتى تجيب.',
      'سؤال للمحاسب (التقريب): القديم يقرّب حصة كل شهر وكل دفعة ويعطي الباقي للأخيرة؛ المرجع يقسم بالتقريب التراكمي (حصة كل شهر = المتراكم المقرَّب حتى نهايته ناقص المتراكم المقرَّب قبله). يتفقان في المثال (100 ريال لليوم بالضبط)، ويختلفان بهللة في مبالغ لا تقبل القسمة. أيهما المعتمد؟',
    ],
  },
  'BR-GL05': {
    file: 'gl9', test: 'BR-GL05', dir: 'ledger-controls', slug: 'financial-commitment-instalments', doc: 'ledger-controls',
    title: 'الالتزام المالي أقساط: الدفع لا يتجاوز القسط، وإعادة الجدولة تحفظ الجدول السابق',
    expects: [
      { at: 'L106 POST /api/gl/commitments', project: { total: 'total' } },
      { at: 'L107 POST /api/gl/commitments/1/action', project: { paid: 'paid' } },
      { at: 'L109 POST /api/gl/commitments/1/action', project: { total: 'total', schedule_count: 'schedule.length', history_first_before_count: 'history[0].before.length' } },
    ],
  },
  'BR-GL06': {
    file: 'gl9', test: 'BR-GL06', dir: 'ledger-controls', slug: 'budget-blocks-or-warns', doc: 'ledger-controls',
    title: 'موازنة الحساب تمنع أو تنبّه على ما يرحّله كل مستند معتمد، ولا تُفحص الحركة العكسية لطبيعة الحساب',
    expects: [
      { at: 'L132 POST /api/screens/s8f9c19f/records/14/action', project: { status: 'status', warning_count: 'budgetWarnings.length' } },
      { at: 'L133 GET /api/gl/budgets/1', project: { actual: 'lines[0].actual', over: 'lines[0].over', second_year_plan: 'lines[0].plan[1].amount' } },
      { at: 'L136 POST /api/screens/s8f9c19f/records/15/action', project: { status: 'status' } },
    ],
  },
  'BR-GL07': {
    file: 'gl9', test: 'BR-GL07', dir: 'ledger-controls', slug: 'shared-cost-spread-on-projects-once-per-month', doc: 'ledger-controls',
    title: 'الحساب المشترك يُوزَّع على المشاريع بنسب مجموعها 100% مرة واحدة في الشهر',
    expects: [
      { at: 'L158 POST /api/gl/distributions/1/run', project: { run_amount: 'runs[0].amount' } },
      { at: 'L159 GET /api/costs/projects/12', project: { actual: 'lines[code=01-200].actual' } },
      { at: 'L160 GET /api/costs/projects/13', project: { actual: 'lines[code=01-200].actual' } },
      { at: 'L161 GET /api/costs/projects/14', project: { actual: 'lines[code=01-200].actual' } },
    ],
  },
  'BR-GL08': {
    file: 'gl9', test: 'BR-GL08', dir: 'ledger-controls', slug: 'dividends-by-shares-never-above-retained', doc: 'ledger-controls',
    title: 'توزيع الأرباح بحصص الشركاء التي مجموعها 100%، ولا يتجاوز الأرباح المبقاة المتاحة',
    expects: [
      { at: 'L181 POST /api/gl/dividends', project: { share_amounts: 'shares[*].amount' } },
      { at: 'L182 GET /api/ledger/statement', project: { closing: 'closing' } },
      { at: 'L183 GET /api/ledger/statement', project: { closing: 'closing' } },
    ],
    notes: ['سؤال للمحاسب (التقريب): القديم يقرّب حصة كل شريك ويعطي الباقي للأخير؛ المرجع estr_ref.py يقسم بطريقة أكبر الباقي (كل شريك أرضية حصته، والهللات الباقية لأكبر الكسور). يتفقان في المثال المسجَّل لأن القسمة تامة.'],
  },
  'BR-GL09': {
    file: 'gl9', test: 'BR-GL09', dir: 'ledger-controls', slug: 'ledger-review-signed-only-when-notes-resolved', doc: 'ledger-controls',
    title: 'مراجعة الحسابات لا تُوقَّع وفيها ملاحظة مفتوحة، وبعد التوقيع تُغلق ولا تقبل ملاحظة',
    expects: [
      { at: 'L199 POST /api/gl/reviews', project: { documents: 'documents' } },
      { at: 'L203 PUT /api/gl/reviews/1', project: { status: 'status' } },
    ],
  },
  'BR-GL10': {
    file: 'gl9', test: 'BR-GL10', dir: 'ledger-controls', slug: 'dividends-nama-way-management-pool', doc: 'ledger-controls',
    title: 'توزيع الأرباح بطريقة نماء: الأساس بالأسهم، المصاريف الإضافية على صاحبها، حصة الإدارة نسبة تُوزَّع على المديرين، والفرق رأس مال',
    expects: [
      { at: 'L221 POST /api/gl/dividends', project: { amount: 'amount', management_pool: 'managementPool', partners_share: 'partnersShare', posting: 'posting',
        share_base: 'shares[*].base', share_management: 'shares[*].mgmt', share_profit: 'shares[*].profit', share_from_pool: 'shares[*].fromPool', share_amount: 'shares[*].amount' } },
      { at: 'L222 GET /api/ledger/statement', project: { closing: 'closing' } },
      { at: 'L223 GET /api/ledger/statement', project: { closing: 'closing' } },
      { at: 'L224 GET /api/ledger/trial-balance', project: { balanced: 'balanced' } },
    ],
    notes: [
      'قراءة الخادم القديم (server/gl.cjs declareDividend): الربح الموزَّع يُبنى من الإيرادات والتكاليف والمصروفات العمومية التي يرسلها العميل في الطلب (revenue − costs − general)، ولا يُعاد حسابها من الأستاذ. أي أن إستر 5.0 يثق بهذه المجاميع من العميل؛ الحاجز الوحيد أن المبلغ لا يتجاوز الأرباح المبقاة (3103 + 3105 حتى التاريخ)، و`force: true` في الطلب يتخطى حتى هذا. إستر الجديد يحسب هذه المجاميع على الخادم من القيود المرحّلة؛ سؤال للمحاسب: هل يُسمح بتجاوز المبقاة (force) أصلًا، ولمن؟',
      'سؤال للمحاسب (التقريب): الحصص والوعاء يُقسمان في المرجع بطريقة أكبر الباقي، والقديم يعطي الباقي للأخير؛ يتفقان هنا لأن القسمة تامة.',
    ],
  },

  // ---------------------------------------------------------------- close5 (BR-CL01 .. BR-CL04, BR-BK05)
  'BR-CL01': {
    file: 'close5', test: 'BR-CL01/CL02', dir: 'close', slug: 'month-checks-with-their-items', doc: 'close',
    title: 'فحوص الشهر: المستند المعلق يمنع، وميزان المراجعة سليم، وكل فحص بحالته وبنوده',
    expects: [
      { at: 'L18 POST /api/close/2026-10/prepare', project: { pending_status: 'checks[key=pending].status', pending_item_codes: 'checks[key=pending].items[*].code', trial_status: 'checks[key=trial].status' } },
      { at: 'L21 POST /api/close/2026-10/prepare', project: { check_keys: 'checks[*].key', check_statuses: 'checks[*].status' } },
    ],
  },
  'BR-CL02': {
    file: 'close5', test: 'BR-CL01/CL02', dir: 'close', slug: 'preparer-does-not-close-month-locked', doc: 'close',
    title: 'يُعدّ الإقفال محاسب ويقفله آخر ممن يعتمد في الحسابات، والشهر المقفل يرفض أي مستند بتاريخ فيه',
    expects: [
      { at: 'L22 POST /api/close/2026-10/prepare', project: { status: 'status' } },
      { at: 'L26 POST /api/close/2026-10/close', project: { status: 'status' } },
    ],
  },
  'BR-CL03': {
    file: 'close5', test: 'BR-CL03', dir: 'close', slug: 'reopen-by-administrator-with-reason-kept-in-history', doc: 'close',
    title: 'إعادة فتح الشهر المقفل لمدير النظام فقط وبسبب مكتوب، وكل خطوة في السجل',
    expects: [
      { at: 'L49 POST /api/close/2026-09/reopen', project: { status: 'status', history_actions: 'history[*].action' } },
      { at: 'L53 GET /api/close', project: { months: 'items[*].month', statuses: 'items[*].status' } },
    ],
  },
  'BR-CL04': {
    file: 'close5', test: 'BR-CL04', dir: 'close', slug: 'parties-and-retention-reconcile-to-ledger', doc: 'close',
    title: 'الحساب الفرعي للمحتجزات وحسابات الأطراف يطابقان الأستاذ؛ الفرق الذي يمنع لا يُقبل إلا بسبب مكتوب لكل فحص',
    expects: [
      { at: 'L73 GET /api/close/2026-11', project: { retention_status: 'checks[key=retention].status', parties_status: 'checks[key=parties].status' } },
      { at: 'L77 GET /api/close/2026-11', project: {
        retention_status: 'checks[key=retention].status', retention_side: 'checks[key=retention].items[*].side', retention_ledger: 'checks[key=retention].items[*].ledger',
        retention_subledger: 'checks[key=retention].items[*].subledger', retention_difference: 'checks[key=retention].items[*].difference',
        parties_status: 'checks[key=parties].status', parties_account: 'checks[key=parties].items[0].account' } },
      { at: 'L79 POST /api/close/2026-11/close', project: { blocking_checks: 'details.checks' } },
      { at: 'L80 POST /api/close/2026-11/close', project: { status: 'status', accepted_checks: 'accepted.$keys' } },
    ],
  },
  'BR-BK05': {
    file: 'bank5', test: 'BR-BK05 an unexplained difference', dir: 'close', slug: 'reconciliation-finalised-only-at-zero-difference', doc: 'close',
    title: 'التسوية البنكية لا تُعتمد وفيها فرق غير مفسَّر: كشف افتتاحه 500 لم يعرفها الأستاذ يترك فرقًا 500 فيُرفض الاعتماد',
    expects: [
      { at: 'L102 GET /api/bank/reconciliation', project: {
        bank_balance: 'text.bankBalance', gl_balance: 'text.glBalance', deposits_in_transit: 'text.depositsInTransit',
        outstanding_payments: 'text.outstandingPayments', bank_only: 'text.bankOnly', difference: 'text.difference' } },
    ],
    notes: [
      'سؤال مفتوح للمحاسب (لم يُجب): المعرّف BR-BK05 مستعمل في legacy/docs/business-rules.md لقاعدتين مختلفتين: (أ) التسوية البنكية لا تُعتمد إلا والفرق غير المفسَّر صفر، وفحص «التسوية البنكية» في الإقفال (اختبارا bank5 وclose5)؛ (ب) الوديعة وأرباحها البسيطة أو المركبة بالأيام: 100,000 بـ5% لسنة = 5,000 (اختبار bankops8، مسجَّل الآن في golden/_recorded/traces/bankops8.jsonl). هذه الحالة للمعنى (أ) كما في نطاق المرحلة 2. هل يُفصل المعنى (ب) بمعرّف جديد، وفي أي مرحلة؟ (والمعرّف BR-BK04 مكرر بالطريقة نفسها: الرسوم في bank5 والقرض في bankops8.)',
      'الشطر الثاني من القاعدة (فحص «التسوية البنكية» في الإقفال: حساب له كشف بلا تسوية نهائية يمنع، وحساب نقدية بحركة بلا كشف تنبيه) مسجَّل في اختبار «BR-BK04/BK05» من bank5 (السطور 58-90) وفي close5 السطر 21، ولم يُكتب في هذه الحالة؛ يُضاف بحالة ثانية إن أراده المحاسب جزءًا من BR-BK05.',
    ],
  },

  // ---------------------------------------------------------------- matching5 (BR-M01 .. BR-M03)
  'BR-M01': {
    file: 'matching5', test: 'BR-M01', dir: 'matching', slug: 'invoice-bills-only-what-was-accepted', doc: 'matching',
    title: 'الفاتورة على أمر شراء لا تفوتر أكثر مما قبلته الاستلامات المعتمدة: 65 مقابل 60 مقبولة تُرفض و60 تمر',
    expects: [{ at: 'L21 POST /api/screens/s5868202/records/8/action', project: { status: 'status' } }],
  },
  'BR-M02': {
    file: 'matching5', test: 'BR-M02', dir: 'matching', slug: 'price-within-tolerance-passes-above-is-held', doc: 'matching',
    title: 'سعر كل سطر يُقارن بسعر أمر الشراء ضمن نسبة سماح؛ ما يتجاوزها يُعلَّق ويُرفض اعتماده بالسطر والسعرين',
    expects: [
      { at: 'L38 GET /api/matching/invoices/7', project: { line_status: 'lines[*].status', price: 'lines[*].price', order_price: 'lines[*].orderPrice', limit_price: 'lines[*].limitPrice', held: 'held' } },
      { at: 'L43 GET /api/matching/invoices/8', project: { line_status: 'lines[*].status', price: 'lines[*].price', held: 'held' } },
      { at: 'L45 POST /api/screens/s5868202/records/8/action', project: { status: 'status' } },
    ],
  },
  'BR-M03': {
    file: 'matching5', test: 'BR-M03', dir: 'matching', slug: 'price-override-by-finance-approver-with-reason', doc: 'matching',
    title: 'تجاوز فرق السعر لمن يعتمد في المشتريات أو الحسابات وليس من أدخل الفاتورة، بسبب مكتوب يُحفظ في السجل',
    expects: [
      { at: 'L71 POST /api/matching/invoices/7/override', project: { held: 'held', override_by: 'override.by' } },
      { at: 'L74 POST /api/screens/s5868202/records/7/action', project: { status: 'status' } },
      { at: 'L75 GET /api/screens/s5868202/records/7/audit', project: { override_action: 'items[action=price-override].action', override_reason: 'items[action=price-override].reason' } },
    ],
  },

  // ---------------------------------------------------------------- costs4 (BR-F06, BR-F07: no test names them; read by meaning)
  'BR-F06': {
    file: 'costs4', test: 'purchase orders commit the budget', dir: 'project-cost', slug: 'purchase-order-commits-budget-by-cost-code', doc: 'project-cost',
    title: 'أمر الشراء المعتمد يلتزم بموازنة البند، والاستلام يفكّ الالتزام، والتجاوز تنبيه أو منع حسب الإعداد',
    evidence: 'by-meaning', approvedBy: 'PENDING_PM',
    expects: [
      { at: 'L13 POST /api/screens/s6b615f7/records/9/action', project: { status: 'status', warning_types: 'warnings[*].type', warning_messages: 'warnings[*].message' } },
      { at: 'L14 GET /api/costs/projects/8', project: {
        committed_03_100: 'lines[code=03-100].committed', committed_03_200: 'lines[code=03-200].committed', over_03_200: 'lines[code=03-200].over', remaining_03_100: 'lines[code=03-100].remaining' } },
      { at: 'L19 GET /api/costs/projects/8', project: { committed_03_100: 'lines[code=03-100].committed' } },
    ],
  },
  'BR-F07': {
    file: 'costs4', test: 'cash custody', dir: 'project-cost', slug: 'custody-holder-never-approves-own-expenses', doc: 'project-cost',
    title: 'العهدة: لا يعتمد صاحبها مصروفاته، ولا صرف فوق الرصيد المتاح بعد المعلّق، ولا إغلاق برصيد',
    evidence: 'by-meaning', approvedBy: 'PENDING_PM',
    expects: [
      { at: 'L44 POST /api/custody/moves/2/decision', project: { balance: 'balance' } },
      { at: 'L45 GET /api/costs/projects/8', project: { custody: 'lines[code=03-100].custody' } },
      { at: 'L49 POST /api/custody/1/close', project: { status: 'status' } },
      { at: 'L50 GET /api/custody', project: { visible_custody_count: 'items.length' } },
    ],
  },
  // ---------------------------------------------------------------- fi6 (BR-FI01 .. BR-FI07), recorded 2026-12-02 (P0-9)
  'BR-FI01': {
    file: 'fi6', test: 'BR-FI01/FI02', dir: 'accounting', slug: 'payment-terms-give-due-date-discount-instalments', doc: 'accounting', clock: true,
    title: 'شروط الدفع تحدد تاريخ الاستحقاق والخصم النقدي والأقساط لكل بند مفتوح',
    expects: [
      { at: 'L15 PUT /api/fi/terms', project: { key: 'key', discount1_bp: 'discount1Bp', discount1_days: 'discount1Days' } },
      { at: 'L25 GET /api/fi/items', project: { open: 'items[*].open', due: 'items[*].due', overdue_days: 'items[*].overdueDays', discount: 'items[*].discount.amount', total_open: 'totals.open', total_overdue: 'totals.overdue' } },
      { at: 'L27 GET /api/fi/items', project: { instalments: 'items[1].parts' } },
    ],
    learn: [{ from: 'L24 POST /api/screens/s8f9c19f/records/11/action', at: 'L25 GET /api/fi/items', path: 'items[1].lineId', name: 'second_invoice_item', kind: 'line' },
      { from: 'L32 POST /api/fi/clearings/auto', at: 'L34 GET /api/fi/clearings', path: 'items[0].id', name: 'automatic_clearing', kind: 'clearing' }],
  },
  'BR-FI02': {
    file: 'fi6', test: 'BR-FI01/FI02', dir: 'accounting', slug: 'open-items-stay-open-until-cleared', doc: 'accounting', clock: true,
    title: 'البند يبقى مفتوحًا حتى يُسوّى كليًا أو جزئيًا؛ الدفعة على الحساب تُسوّى آليًا بالأقدم، والتسوية تُلغى بسبب',
    learn: [{ from: 'L24 POST /api/screens/s8f9c19f/records/11/action', at: 'L25 GET /api/fi/items', path: 'items[1].lineId', name: 'second_invoice_item', kind: 'line' },
      { from: 'L32 POST /api/fi/clearings/auto', at: 'L34 GET /api/fi/clearings', path: 'items[0].id', name: 'automatic_clearing', kind: 'clearing' }],
    expects: [
      { at: 'L31 GET /api/fi/items', project: { on_account: 'totals.onAccount' } },
      { at: 'L32 POST /api/fi/clearings/auto', project: { clearings: 'clearings', amount: 'amount' } },
      { at: 'L33 GET /api/fi/items', project: { kinds: 'items[*].kind', open: 'items[*].open', total_open: 'totals.open', on_account: 'totals.onAccount', total_overdue: 'totals.overdue' } },
      { at: 'L35 POST /api/fi/clearings/1/reset', project: { status: 'status' } },
      { at: 'L36 GET /api/fi/items', project: { on_account: 'totals.onAccount' } },
    ],
  },
  'BR-FI03': {
    file: 'fi6', test: 'BR-FI03', dir: 'accounting', slug: 'payment-difference-within-tolerance-written-off', doc: 'accounting', clock: true,
    title: 'فرق الدفع داخل حد مجموعة المستخدم يُشطب بقيد؛ خارجه تُرفض التسوية',
    expects: [
      { at: 'L58 POST /api/fi/clearings', project: { difference: 'difference', cleared_items: 'items.length' } },
      { at: 'L59 GET /api/fi/items', project: { open_items: 'items.length' } },
      { at: 'L60 GET /api/ledger/statement', project: { closing: 'closing' } },
      { at: 'L61 GET /api/ledger/statement', project: { closing: 'closing' } },
      { at: 'L70 GET /api/fi/items', project: { open: 'items[*].open' } },
    ],
  },
  'BR-FI04': {
    file: 'fi6', test: 'BR-FI04/FI05', dir: 'accounting', slug: 'dunning-one-level-per-run', doc: 'accounting', clock: true,
    title: 'الإنذار يرفع البند المتأخر مستوى واحدًا في كل تشغيل، ولا يكرره داخل المهلة',
    expects: [
      { at: 'L91 POST /api/fi/dunning/run', project: { notices: 'total', level: 'notices[0].level', amount: 'notices[0].amount', items: 'notices[0].items.length' } },
      { at: 'L92 POST /api/fi/dunning/run', project: { notices: 'total' } },
      { at: 'L93 POST /api/fi/dunning/run', project: { level: 'notices[0].level', items: 'notices[0].items.length', charge: 'notices[0].charge' } },
    ],
  },
  'BR-FI05': {
    file: 'fi6', test: 'BR-FI04/FI05', dir: 'accounting', slug: 'dunning-block-holds-items-back', doc: 'accounting', clock: true,
    title: 'حظر الإنذار على الطرف يُبقي بنوده خارج التشغيل',
    expects: [
      { at: 'L94 PUT /api/fi/parties/7', project: { dunning_block: 'dunningBlock' } },
      { at: 'L95 POST /api/fi/dunning/run', project: { notices: 'total' } },
    ],
  },
  'BR-FI06': {
    file: 'fi6', test: 'BR-FI06/FI07', dir: 'accounting', slug: 'payment-proposal-takes-what-falls-due', doc: 'accounting', clock: true,
    title: 'اقتراح الدفع يأخذ ما يستحق قبل التشغيل التالي، ويطبّق الخصم النقدي الساري، ويترك المحظور',
    expects: [
      { at: 'L127 POST /api/fi/payments/propose', project: { parties: 'items[*].party.code', gross: 'items[*].gross', discount: 'items[*].discount', offset: 'items[*].offset', net: 'items[*].net', total: 'total', total_discount: 'discount', status: 'status' } },
      { at: 'L132 POST /api/fi/payments/propose', project: { items: 'items.length', blocked: 'blocked.length', blocked_reason: 'blocked[0].reason' } },
    ],
  },
  'BR-FI07': {
    file: 'fi6', test: 'BR-FI06/FI07', dir: 'accounting', slug: 'payment-proposal-approved-by-another-person', doc: 'accounting', clock: true,
    title: 'اقتراح الدفع يعتمده من يعتمد في الحسابات، مرة واحدة',
    expects: [
      { at: 'L129 POST /api/fi/payments/1/decision', project: { status: 'status' } },
    ],
  },
  // ---------------------------------------------------------------- ageing5 (BR-R01, BR-R02), recorded 2026-12-02 (P0-9)
  'BR-R01': {
    file: 'ageing5', test: 'BR-R01/R02', dir: 'accounting', slug: 'party-balance-from-posted-lines-by-side', doc: 'accounting',
    title: 'رصيد العميل مدين ناقص دائن، والمورد دائن ناقص مدين، من سطور القيود المرحّلة حتى التاريخ المطلوب',
    expects: [
      { at: 'L28 GET /api/ledger/ageing', project: { party: 'items[0].party', balance: 'items[0].balance', total_balance: 'totals.balance' } },
      { at: 'L29 GET /api/ledger/ageing', project: { balance: 'items[*].balance' } },
      { at: 'L30 GET /api/ledger/ageing', project: { parties: 'items[*].party', balances: 'items[*].balance' } },
      { at: 'L31 GET /api/ledger/statement', project: { closing: 'closing' } },
    ],
  },
  'BR-R02': {
    file: 'ageing5', test: 'BR-R01/R02', dir: 'accounting', slug: 'oldest-settled-first-five-age-buckets', doc: 'accounting',
    title: 'السداد يُغلق أقدم المبالغ أولًا، والمفتوح يُعمَّر بتاريخ مستنده في خمس فئات',
    expects: [
      { at: 'L28 GET /api/ledger/ageing', project: { buckets_count: 'labels.length', open_parties: 'items.length', buckets: 'items[0].buckets', oldest_open: 'items[0].oldestOpen', total_buckets: 'totals.buckets' } },
      { at: 'L29 GET /api/ledger/ageing', project: { bucket_61_90: 'items[*].buckets[2]' } },
    ],
  },
  // ---------------------------------------------------------------- audit14 (BR-AU01, BR-AU02), recorded 2026-12-02 (P0-9)
  'BR-AU01': {
    file: 'audit14', test: 'BR-AU01', dir: 'accounting', slug: 'clean-database-passes-health-report', doc: 'accounting',
    title: 'قاعدة البيانات السليمة تنجح في كل فحوص الصحة، والتقرير لمديري النظام وحدهم',
    expects: [
      { at: 'L2 GET /api/audit', project: { blocking: 'counts.block', trial_balance: 'checks[key=tb].status', entry_balance: 'checks[key=entry].status', line_sides: 'checks[key=lines].status', account_codes: 'checks[key=codes].status', negative_stock: 'checks[key=stock_negative].status' } },
    ],
  },
  'BR-AU02': {
    file: 'audit14', test: 'BR-AU02', dir: 'accounting', slug: 'every-planted-fault-is-found', doc: 'accounting',
    title: 'كل خلل مزروع في البيانات يجده فحص الصحة ويسمّيه',
    noCase: 'the legacy test plants the faults with SQL INSERTs and calls app.audit.run() in process: no HTTP step shows the result',
    notes: [
      'الاختبار القديم audit14 يزرع الأخطاء بأوامر INSERT مباشرة في journal_lines وstock_moves (قيد JV-BAD-1 غير متوازن 100.00/90.00، وسطر JV-BAD-2 بالجانبين على حساب 9999 غير معرّف، وصرف 5 أكياس CEM فوق المستلم) ثم يستدعي app.audit.run() داخل العملية، فلا شيء من ذلك مسجّل عبر HTTP.',
      'تأكيدات الاختبار القديم (legacy/test/audit14.test.cjs:31-34): الفحوص tb وentry وlines وclasses وstock_negative ليست ok، وأول بند في entry رمزه JV-BAD-1، وclasses يذكر الحساب 9999، والدرجة أقل من 100.',
      'المطلوب: حالة إستر تبني نفس الأخطاء بطريقها (أو بأداة اختبار لا تمر بالواجهة) وتحسب النتيجة المتوقعة بالمرجع المستقل؛ لا قيمة متوقعة تُكتب هنا من غير تسجيل.',
    ],
  },
  // ---------------------------------------------------------------- control5 (BR-F01 .. BR-F05), recorded 2026-12-02 (P0-9)
  'BR-F01': {
    file: 'control5', test: 'BR-F01..F03', dir: 'project-cost', slug: 'estimate-to-complete-and-at-completion', doc: 'project-cost', approvedBy: 'PENDING_PM',
    title: 'لكل بند: المتبقي حتى الإكمال = الالتزام المفتوح + المتبقي غير الملتزم، والتقدير عند الإكمال = الفعلي + المتبقي، والانحراف عن الموازنة',
    expects: [
      { at: 'L24 PUT /api/costs/projects/10/forecast', project: { etc: 'totals.etc', eac: 'totals.eac', variance: 'totals.variance', etc_source_03_100: 'lines[code=03-100].etcSource' } },
    ],
  },
  'BR-F02': {
    file: 'control5', test: 'BR-F01..F03', dir: 'project-cost', slug: 'progress-by-cost-and-earned-value', doc: 'project-cost',
    evidence: 'by-meaning', approvedBy: 'PENDING_PM',
    title: 'الإنجاز بالتكلفة = الفعلي المؤهل ÷ التقدير عند الإكمال، والمكتسب = قيمة العقد × الإنجاز، والفرق مع المفوتر نقص أو زيادة فوترة',
    expects: [
      { at: 'L29 GET /api/costs/projects/10/wip', project: { progress_percent: 'progressPercent', earned: 'earned', billed: 'billed', under_billed: 'underBilled', over_billed: 'overBilled' } },
    ],
  },
  'BR-F03': {
    file: 'control5', test: 'BR-F01..F03', dir: 'project-cost', slug: 'wip-report-status', doc: 'project-cost', approvedBy: 'PENDING_PM',
    title: 'تقرير الأعمال تحت التنفيذ يكون سليمًا إلا إذا كان التقدير صفرًا أو قيمة العقد مجهولة أو تكلفة بلا فوترة أو تحصيل فوق المفوتر',
    expects: [
      { at: 'L29 GET /api/costs/projects/10/wip', project: { contract_value: 'contract.value', eac: 'cost.eac', variance: 'cost.variance', status: 'status' } },
    ],
  },
  'BR-F04': {
    file: 'control5', test: 'BR-F04', dir: 'project-cost', slug: 'budget-versions-with-reason', doc: 'project-cost', approvedBy: 'PENDING_PM',
    title: 'كل تعديل للموازنة إصدار مرقّم بسبب إلزامي، والمبلغ الأصلي يبقى ظاهرًا بجانب المعتمد',
    expects: [
      { at: 'L44 GET /api/costs/projects/10', project: { budget_version: 'budgetVersion', first_reason: 'versions[0].reason' } },
      { at: 'L46 PUT /api/costs/projects/10/budget', project: { original_03_100: 'lines[code=03-100].original', budget_03_100: 'lines[code=03-100].budget', budget_version: 'budgetVersion', latest_total: 'versions[0].total' } },
    ],
  },
  'BR-F05': {
    file: 'control5', test: 'BR-F05', dir: 'project-cost', slug: 'custody-posted-once-balanced', doc: 'project-cost', approvedBy: 'PENDING_PM',
    title: 'العهدة تُرحَّل مرة واحدة بقيد متوازن عبر سند قيد؛ الحساب الناقص يُعلَّم «بحاجة لربط» ولا يُخمَّن',
    learn: [{ from: 'L105 GET /api/costs/codes', at: 'L105 GET /api/costs/codes', path: 'items[code=03-100].id', name: 'concrete_cost_code' },
      { from: 'L106 GET /api/costs/codes', at: 'L106 GET /api/costs/codes', path: 'items[code=03-200].id', name: 'rebar_cost_code' }],
    expects: [
      { at: 'L105 GET /api/costs/codes', project: { concrete_cost_code_name: 'items[code=03-100].name' } },
      { at: 'L106 GET /api/costs/codes', project: { rebar_cost_code_name: 'items[code=03-200].name' } },
      { at: 'L113 POST /api/custody/1/moves', project: { posting: 'posting.status' } },
      { at: 'L116 POST /api/custody/moves/2/decision', project: { posting: 'posting.status' } },
      { at: 'L118 GET /api/custody/1', project: { journals: 'moves[*].journal.code' } },
      { at: 'L119 GET /api/ledger/trial-balance', project: { accounts: 'items[*].account', debit: 'items[*].debit', credit: 'items[*].credit' } },
      { at: 'L135 POST /api/custody/1/moves', project: { posting: 'posting.status' } },
      { at: 'L136 GET /api/custody/1', project: { journal_note: 'moves[0].journalNote' } },
    ],
  },
  // ---------------------------------------------------------------- control6 (BR-PT01 .. BR-PT03, BR-PC01 .. BR-PC03), recorded 2026-12-02 (P0-9)
  'BR-PT01': {
    file: 'control6', test: 'BR-PT01..PT03', dir: 'project-cost', slug: 'purchase-order-stage-and-lateness', doc: 'project-cost', clock: true, approvedBy: 'PENDING_PM',
    title: 'مرحلة كل أمر شراء من استلاماته وفواتيره، ومتأخر إذا مضى أكثر من المهلة دون استلام كامل',
    expects: [
      { at: 'L22 GET /api/control/purchasing', project: { stage: 'items[code=PO-2026-0001].stage', received_percent: 'items[code=PO-2026-0001].receivedPercent', lead_days: 'items[code=PO-2026-0001].leadDays', late: 'items[code=PO-2026-0001].late', supplier: 'items[code=PO-2026-0001].supplier.code', project: 'items[code=PO-2026-0001].project.code', orders: 'totals.orders', open: 'totals.open', late_orders: 'totals.late', open_value: 'totals.openValue' } },
      { at: 'L23 GET /api/control/purchasing', project: { ordered: 'items.length' } },
    ],
  },
  'BR-PT02': {
    file: 'control6', test: 'BR-PT01..PT03', dir: 'project-cost', slug: 'supplier-record-and-rating', doc: 'project-cost', clock: true,
    evidence: 'by-meaning', approvedBy: 'PENDING_PM',
    title: 'سجل المورد: عدد الأوامر والمتأخر منها ومتوسط أيام أول استلام وتقديره',
    expects: [
      { at: 'L22 GET /api/control/purchasing', project: { suppliers: 'suppliers[*].supplier.code', orders: 'suppliers[*].orders', late: 'suppliers[*].late', lead_days: 'suppliers[*].leadDays', rating: 'suppliers[*].rating' } },
    ],
  },
  'BR-PT03': {
    file: 'control6', test: 'BR-PT01..PT03', dir: 'project-cost', slug: 'item-price-history', doc: 'project-cost', approvedBy: 'PENDING_PM',
    title: 'تاريخ سعر الصنف من الأوامر المعتمدة: آخر وأدنى وأعلى، ولكل مورد',
    expects: [
      { at: 'L24 GET /api/control/purchasing/prices', project: { count: 'count', last: 'last', lowest: 'lowest', highest: 'highest', first_supplier: 'suppliers[0].supplier.code', first_supplier_lowest: 'suppliers[0].lowest' } },
    ],
  },
  'BR-PC01': {
    file: 'control6', test: 'BR-PC01..PC03', dir: 'project-cost', slug: 'project-centre-gathers-everything', doc: 'project-cost', clock: true, approvedBy: 'PENDING_PM',
    title: 'صفحة المشروع تجمع العقد والتكلفة والأوامر والموقع والعهد والتنبيهات',
    expects: [
      { at: 'L57 GET /api/control/projects/11', project: { client: 'project.client.code', budget: 'cost.budget', committed: 'cost.committed', open_orders: 'orders.open', open_orders_amount: 'orders.openAmount', first_unit: 'site.units[0].code', own_people: 'site.people.own', submitted_sheets: 'site.sheets.submitted' } },
      { at: 'L59 GET /api/control/projects/11', project: { labour_hours: 'site.labourHours', equipment_hours: 'site.equipmentHours', charged: 'site.charged', actual: 'cost.actual' } },
    ],
  },
  'BR-PC02': {
    file: 'control6', test: 'BR-PC01..PC03', dir: 'project-cost', slug: 'project-centre-health-lights', doc: 'project-cost', clock: true,
    evidence: 'by-meaning', approvedBy: 'PENDING_PM',
    title: 'ضوء لكل بُعد: سليم أو انتبه أو خطر، و«لا بيانات» حين لا يملك النظام ما يحكم به',
    expects: [
      { at: 'L57 GET /api/control/projects/11', project: { cost: 'health.cost.state', site: 'health.site.state', schedule: 'health.schedule.state', quality: 'health.quality.state' } },
      { at: 'L59 GET /api/control/projects/11', project: { site: 'health.site.state', quality: 'health.quality.state' } },
    ],
  },
  'BR-PC03': {
    file: 'control6', test: 'BR-PC01..PC03', dir: 'project-cost', slug: 'project-centre-visibility', doc: 'project-cost', clock: true, approvedBy: 'PENDING_PM',
    title: 'من خارج مواقع المشروع لا يراه (404)، ومن لا يرى المبالغ يرى الكميات والساعات دونها',
    expects: [
      { at: 'L60 GET /api/control/projects/11', project: { money_visible: 'moneyVisible', cost: 'cost', contract: 'contract', units: 'site.units.length' } },
      { at: 'L62 GET /api/control/projects', project: { visible_projects: 'items[*].code' } },
      { at: 'L63 GET /api/control/projects', project: { visible_projects: 'items.length' } },
    ],
  },
};

module.exports = { SPECS, J };
