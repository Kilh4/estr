'use strict';
// The vocabulary that turns what legacy ESTR 5.0 did over HTTP into the language-neutral steps of a golden case.
// Everything here is naming (route -> operation, Arabic label -> glossary word, which numbers are in halalas). No expected value
// lives here: expected values are read from the recorded traces by emit-cases.cjs.
//
// Operation names are  <module>.<entity>.<action>  with the entity words of docs/glossary.md where the glossary has one
// (JournalEntry, CostCode, Project, Commitment ...) and the legacy word, in English, where it has not yet.

// Legacy screen (by its Arabic name in the legacy catalog) -> entity.
const ENTITY = {
  'حساب': { key: 'account', module: 'ledger', master: true },
  'سند قيد': { key: 'journal_entry', module: 'ledger' },
  'فاتورة مشتريات': { key: 'purchase_invoice', module: 'procurement' },
  'وحدة قياس': { key: 'unit_of_measure', module: 'inventory', master: true },
  'مخزن': { key: 'warehouse', module: 'inventory', master: true },
  'صنف': { key: 'item', module: 'inventory', master: true },
  'مورد': { key: 'supplier', module: 'procurement', master: true },
  'فرع': { key: 'branch', module: 'organization', master: true },
  'مشروع مقاولات': { key: 'project', module: 'project_control', master: true },
  'أمر شراء': { key: 'purchase_order', module: 'procurement' },
  'بند تكلفة مقاولات': { key: 'cost_code', module: 'project_control', master: true },
  'مستند استلام': { key: 'goods_receipt', module: 'procurement' },
};

// Form field labels and grid column labels of the legacy documents -> case field names. A non-empty field whose label is not
// here is NOT carried into the case; emit-cases.cjs lists it in the case header so nothing disappears silently.
const FIELD = {
  'التاريخ الفعلي': 'date', 'المورد': 'supplier', 'المشروع': 'project', 'المخزن': 'warehouse', 'الرقم الضريبي': 'tax_number',
  'وحدة القياس': 'unit_of_measure', 'الفرع': 'branch', 'تاريخ البداية': 'start_date', 'ملاحظات': 'notes', 'بند التكلفة': 'cost_code', 'بناءا على': 'based_on',
};
const COLUMN = {
  'الحساب': 'account', 'الذمة': 'party', 'مدين': 'debit', 'دائن': 'credit', 'الصنف': 'item', 'كمية الصنف | قيمة': 'quantity',
  'سعر الوحدة': 'unit_price', 'بند التكلفة': 'cost_code', 'المخزن': 'warehouse',
};
const DECIMALS = { debit: 2, credit: 2, quantity: 6, unit_price: 6 };

// Legacy request keys that carry integer halalas (cents); the case writes them as decimal text with two places.
const CENTS = {
  prepaid: ['amount'], commitment: ['instalment', 'amount'], budget: ['amount'], dividend: ['amount', 'revenue', 'costs', 'general', 'extras', 'capital'],
  route: ['minAmount', 'maxAmount'], custody: ['ceiling', 'amount', 'vat'], costBudget: ['amount'],
};

// route table: method, path pattern, operation, options
//   params: kinds of the ids captured by the pattern, in order        cents: key of CENTS         query: a read (no state change)
//   creates: kind of the id the response carries                      drop: the call is how the legacy test built a request, not a step
const ROUTES = [
  ['POST', /^\/api\/login$/, null, { login: true }],
  ['POST', /^\/api\/access\/users$/, null, { user: true }],
  ['POST', /^\/api\/access\/assignments$/, 'access.assignment.grant', {}],
  ['POST', /^\/api\/screens\/(s[0-9a-f]{7})\/records$/, null, { screenCreate: true }],
  ['POST', /^\/api\/screens\/(s[0-9a-f]{7})\/records\/(\d+)\/action$/, null, { screenAction: true }],
  ['GET', /^\/api\/screens\/(s[0-9a-f]{7})\/records\/(\d+)$/, null, { screenGet: true }],
  ['GET', /^\/api\/screens\/(s[0-9a-f]{7})\/records\/(\d+)\/audit$/, null, { screenAudit: true }],
  ['GET', /^\/api\/screens\/(s[0-9a-f]{7})\/from\/(s[0-9a-f]{7})\/(\d+)$/, null, { drop: true }],
  ['POST', /^\/api\/approvals\/routes$/, 'approvals.route.create', { cents: 'route', creates: 'route', screenIdKey: 'screenId' }],
  ['PUT', /^\/api\/approvals\/routes\/(\d+)$/, 'approvals.route.update', { params: ['route'], cents: 'route' }],
  ['GET', /^\/api\/approvals\/routes$/, 'approvals.route.list', { query: true }],
  ['GET', /^\/api\/approvals\/inbox$/, 'approvals.inbox.list', { query: true }],
  ['GET', /^\/api\/approvals\/trail\/(s[0-9a-f]{7})\/(\d+)$/, null, { screenTrail: true }],
  ['POST', /^\/api\/approvals\/delegations$/, 'approvals.delegation.create', { creates: 'delegation' }],
  ['DELETE', /^\/api\/approvals\/delegations\/(\d+)$/, 'approvals.delegation.revoke', { params: ['delegation'] }],
  ['POST', /^\/api\/approvals\/sod$/, 'approvals.conflicting_pair.create', {}],
  ['GET', /^\/api\/approvals\/sod\/report$/, 'approvals.conflicting_pair.report', { query: true }],
  ['PUT', /^\/api\/approvals\/settings$/, 'approvals.setting.update', {}],
  ['GET', /^\/api\/accounts\/income$/, 'accounts.income_statement.get', { query: true }],
  ['GET', /^\/api\/accounts\/balance$/, 'accounts.balance_sheet.get', { query: true }],
  ['GET', /^\/api\/accounts\/vat$/, 'accounts.vat_summary.get', { query: true }],
  ['POST', /^\/api\/accounts\/year-end\/(\d{4})$/, 'accounts.year_end_entry.create', { yearParam: true }],
  ['POST', /^\/api\/ledger\/rules$/, 'ledger.posting_rule.create', { screenIdKey: 'screenId' }],
  ['GET', /^\/api\/ledger\/statement$/, 'ledger.account_statement.get', { query: true }],
  ['GET', /^\/api\/ledger\/trial-balance$/, 'ledger.trial_balance.get', { query: true }],
  ['PUT', /^\/api\/gl\/system-accounts$/, 'ledger.system_account.mark', {}],
  ['POST', /^\/api\/gl\/exceptions$/, 'ledger.system_account_exception.create', {}],
  ['POST', /^\/api\/gl\/blocks$/, 'ledger.account_block.create', {}],
  ['POST', /^\/api\/gl\/reverse\/(\d+)$/, 'ledger.journal_entry.reverse', { params: ['record'] }],
  ['GET', /^\/api\/gl$/, 'ledger.reversal.list', { query: true }],
  ['PUT', /^\/api\/gl\/prepaid-items$/, 'ledger.prepaid_item.define', {}],
  ['POST', /^\/api\/gl\/prepaid$/, 'ledger.prepaid_expense.create', { cents: 'prepaid', creates: 'prepaid' }],
  ['POST', /^\/api\/gl\/prepaid\/(\d+)\/action$/, 'ledger.prepaid_expense.', { params: ['prepaid'], action: true }],
  ['POST', /^\/api\/gl\/commitments$/, 'ledger.financial_commitment.create', { cents: 'commitment', creates: 'commitment' }],
  ['POST', /^\/api\/gl\/commitments\/(\d+)\/action$/, 'ledger.financial_commitment.', { params: ['commitment'], action: true, cents: 'commitment' }],
  ['POST', /^\/api\/gl\/budgets$/, 'ledger.budget.create', { cents: 'budget', creates: 'budget' }],
  ['PUT', /^\/api\/gl\/budgets\/(\d+)$/, 'ledger.budget.update', { params: ['budget'] }],
  ['GET', /^\/api\/gl\/budgets\/(\d+)$/, 'ledger.budget.get', { params: ['budget'], query: true }],
  ['POST', /^\/api\/gl\/distributions$/, 'ledger.cost_distribution.create', { creates: 'distribution' }],
  ['POST', /^\/api\/gl\/distributions\/(\d+)\/run$/, 'ledger.cost_distribution.run', { params: ['distribution'] }],
  ['PUT', /^\/api\/gl\/partners$/, 'ledger.partner.set', {}],
  ['POST', /^\/api\/gl\/dividends$/, 'ledger.dividend.declare', { cents: 'dividend' }],
  ['POST', /^\/api\/gl\/reviews$/, 'ledger.ledger_review.create', { creates: 'review' }],
  ['PUT', /^\/api\/gl\/reviews\/(\d+)$/, 'ledger.ledger_review.update', { params: ['review'] }],
  ['GET', /^\/api\/costs\/projects\/(\d+)$/, 'project_control.project_cost.get', { params: ['record'], query: true }],
  ['PUT', /^\/api\/costs\/projects\/(\d+)\/budget$/, 'project_control.cost_budget.set', { params: ['record'], cents: 'costBudget' }],
  ['PUT', /^\/api\/costs\/settings$/, 'project_control.setting.update', {}],
  ['POST', /^\/api\/custody$/, 'custody.account.open', { cents: 'custody', creates: 'custody' }],
  ['POST', /^\/api\/custody\/(\d+)\/moves$/, 'custody.move.create', { params: ['custody'], cents: 'custody', creates: 'move', createsKey: 'move' }],
  ['POST', /^\/api\/custody\/moves\/(\d+)\/decision$/, 'custody.move.decide', { params: ['move'] }],
  ['POST', /^\/api\/custody\/(\d+)\/close$/, 'custody.account.close', { params: ['custody'] }],
  ['GET', /^\/api\/custody$/, 'custody.account.list', { query: true }],
  ['GET', /^\/api\/close$/, 'close.month.list', { query: true }],
  ['GET', /^\/api\/close\/(\d{4}-\d{2})$/, 'close.month.get', { monthParam: true, query: true }],
  ['POST', /^\/api\/close\/(\d{4}-\d{2})\/prepare$/, 'close.month.prepare', { monthParam: true }],
  ['POST', /^\/api\/close\/(\d{4}-\d{2})\/close$/, 'close.month.close', { monthParam: true }],
  ['POST', /^\/api\/close\/(\d{4}-\d{2})\/reopen$/, 'close.month.reopen', { monthParam: true }],
  ['PUT', /^\/api\/retention\/terms$/, 'retention.term.set', {}],
  ['PUT', /^\/api\/flow\/settings$/, 'procurement.setting.update', {}],
  ['PUT', /^\/api\/matching\/settings$/, 'procurement.matching_setting.update', {}],
  ['GET', /^\/api\/matching\/invoices\/(\d+)$/, 'procurement.invoice_match.get', { params: ['record'], query: true }],
  ['POST', /^\/api\/matching\/invoices\/(\d+)\/override$/, 'procurement.invoice_match.override_price', { params: ['record'] }],
  ['POST', /^\/api\/bank\/statements$/, 'banking.bank_statement.import', {}],
  ['GET', /^\/api\/bank\/reconciliation$/, 'banking.bank_reconciliation.get', { query: true }],
  ['POST', /^\/api\/bank\/reconciliation\/finalize$/, 'banking.bank_reconciliation.finalize', {}],
];

function route(method, path) {
  const bare = path.replace(/\?.*$/, '');
  for (const [m, re, op, opts] of ROUTES) {
    const hit = m === method && re.exec(bare);
    if (hit) return { op, opts, groups: hit.slice(1) };
  }
  throw new Error(`no route entry for ${method} ${bare}: add it to emit-routes.cjs`);
}

module.exports = { ENTITY, FIELD, COLUMN, DECIMALS, CENTS, route };
