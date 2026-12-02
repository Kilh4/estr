'use strict';
// BR-WF03 and BR-WF04 applied to what legacy ESTR 5.0 did (used by emit-cases.cjs; tested by emit-duties.test.cjs).
//
// Owner decision 2026-11-26 (binding): BR-WF04, "no one decides on his own request, not even the system administrator", applies to
// EVERY approval, accounting and procurement included (journal entries, purchase orders, goods receipts, purchase invoices,
// prepaid expenses, custody close). Legacy let the creator decide; a case body asserts ESTR behaviour, so:
//   * a decision the creator took in legacy is taken in the case by a DECLARED SUBSTITUTE: an actor `<creator>-2` with the same job
//     and place and `substitute_for: <creator>`; the step carries `substitute: { for, rule }`. Its outcome is the recorded one.
//   * the creator's own attempt is written once per creator and operation, refused as estr_ref.py answers (workflow.self_approval).
//   * a creator's decision legacy refused for WHO acts (reasons.json actor_bound) stays the creator's, refused for BR-WF04.
//   * BR-WF03 (no silent approval): a submit with no route either gets a route declared in `given` (one step, the job of whoever
//     decided that document type in legacy, every such job when several did; `declared_for: BR-WF03`), or, when the legacy test
//     creates the route only later, is
//     refused (workflow.no_route), and the steps legacy built on that document move to difference.legacy_actual.
//   * reads that showed a creator his own request (BR-WF08) are made by the substitute; values that named the creator as the one who
//     decided, or counted the holders of a step, are adjusted (by the substitution, or by estr_ref.py) and say so in evidence.
// Every legacy value that changes is written to difference.legacy_actual with its trace line; nothing is typed here.
const fs = require('node:fs');
const path = require('node:path');

const REASONS = JSON.parse(fs.readFileSync(path.join(__dirname, 'reasons.json'), 'utf8')).reasons.map(r => ({ ...r, re: new RegExp(r.message) }));
const DOC_KEYS = ['document', 'prepaid', 'custody', 'move', 'timesheet'];   // timesheet: control6 (P0-9)

/** Why legacy refused a recorded call: its details.code, else the reasons.json key its message matches. Throws when nothing matches. */
function reasonOf(call) {
  const body = call.response && typeof call.response === 'object' ? call.response : {};
  const code = body.details && typeof body.details.code === 'string' ? body.details.code : null;
  if (code) return REASONS.find(r => r.reason === code) || { reason: code, actor_bound: false };
  const message = typeof body.error === 'string' ? body.error : '';
  const hit = REASONS.find(r => r.re.test(message));
  if (!hit) throw new Error(`trace line ${call.line}: refusal "${message}" has no reason in tools/golden-extractor/reasons.json`);
  return hit;
}

/** The saved variable of the document a step decides on, or null when the step is not a decision on a document. */
function decisionDoc(step) {
  const op = step.do || '';
  if (op.startsWith('approvals.')) return null;
  if (!(/\.(approve|reject)$/.test(op) || op === 'custody.account.close' || op === 'custody.move.decide' || op === 'site.timesheet.decide')) return null;
  const w = step.with || {};
  const key = DOC_KEYS.find(k => typeof w[k] === 'string' && w[k].startsWith('$'));
  return key ? w[key].slice(1) : null;
}

const creatorStep = (steps, variable) => steps.find(s => s.save_as === variable) || null;
const entityOf = op => op.split('.')[1];
const refersTo = (step, vars) => [...vars].some(v => JSON.stringify(step.with || {}).includes(`"$${v}"`));
const errorOf = r => ({ status: r.status, code: r.code });

function legacyView(s, expectations) {
  const ex = expectations.find(e => e.where === s && e.kind === 'value');
  return {
    line: s._line, as: s._call.actor, do: s.do, http_status: s._call.status,
    ...(s.expect_error && s.expect_error.reason ? { reason: s.expect_error.reason } : {}),
    ...(ex ? { project: ex.project, expect: s.expect } : {}),
  };
}

class Duties {
  constructor(k, spec, ask, select) {
    Object.assign(this, { k, spec, ask, select });
    this.selfDecisions = []; this.noRoute = []; this.legacyOnly = []; this.retargeted = []; this.adjustedValues = [];
    this.submitsWithoutRoute = []; this.declared = new Map(); this.deciderJobs = new Map(); this.substitutes = new Map();
    this.refusal = null;
  }

  substituteFor(actor) {
    const name = `${actor}-2`;
    const existing = this.k.users[name];
    if (existing && existing.substitute_for !== actor) throw new Error(`${this.k.id}: actor ${name} already exists and is not a substitute`);
    this.k.users[name] = { ...this.k.users[actor], substitute_for: actor };
    this.substitutes.set(actor, name);
    return name;
  }

  dropExpectations(step) { this.k.expectations = this.k.expectations.filter(e => e.where !== step); }

  refuse(step, fn, args) {
    const result = this.ask(fn, args);
    if (result.allowed !== false) throw new Error(`${this.k.id}: estr_ref.py ${fn} allows line ${step._line}; the case cannot claim a refusal`);
    this.dropExpectations(step);
    delete step.expect;
    step.expect_error = errorOf(result);
    this.k.expectations.push({ where: step, line: step._line, kind: 'reference', call: { function: fn, args, result } });
    return result;
  }

  linesOf(list) { return new Set((list || []).map(sel => this.select(sel)[0].line)); }

  run() {
    const steps = this.k.steps, out = [], refusedDocs = new Set(), attempted = new Set();
    const legacyOnly = this.linesOf(this.spec.legacyOnly);
    const retarget = new Map((this.spec.retarget || []).map(r => [this.select(r.at)[0].line, r.rule]));
    const routesOf = type => steps.flatMap((s, i) => (s.do === 'approvals.route.create' && !s.expect_error && !legacyOnly.has(s._line) && s.with.document_type === type ? [i] : []));
    steps.forEach((s, i) => {
      if (legacyOnly.has(s._line) || refersTo(s, refusedDocs)) { this.legacyOnly.push(legacyView(s, this.k.expectations)); this.dropExpectations(s); return; }
      if (/\.submit$/.test(s.do) && this.submit(s, i, routesOf(entityOf(s.do)), refusedDocs)) { out.push(s); return; }
      if (retarget.has(s._line)) this.retargetRead(s, retarget.get(s._line));
      const variable = decisionDoc(s);
      const made = variable && creatorStep(steps, variable);
      if (made) this.noteDecider(made, s);
      if (made && made.as === s.as && this.decideOwn(s, made, out, attempted)) return;
      out.push(s);
    });
    this.k.steps = out;
    this.declareRoutes();
    return this;
  }

  /** BR-WF03. True when the submit is refused (the caller keeps it and stops); false when it goes on (a route exists or is declared). */
  submit(s, i, routes, refusedDocs) {
    const type = entityOf(s.do);
    if (routes.some(r => r < i)) return false;
    if (routes.some(r => r > i)) {
      this.noRoute.push({ line: s._line, by: s._call.actor, http_status: s._call.status, document_status: (s._call.response || {}).status ?? null });
      this.refuse(s, 'submit_refusal', { steps: null, amount: null });
      refusedDocs.add(s.with.document.slice(1));
      return true;
    }
    this.declared.set(type, null);
    this.submitsWithoutRoute.push({ line: s._line, by: s._call.actor, http_status: s._call.status, document_status: (s._call.response || {}).status ?? null });
    return false;
  }

  noteDecider(made, s) {
    const type = entityOf(made.do);
    const jobs = this.deciderJobs.get(type) || new Set();
    jobs.add(this.k.users[s._call.actor].job);
    this.deciderJobs.set(type, jobs);
  }

  retargetRead(s, rule) {
    this.retargeted.push(legacyView(s, this.k.expectations));
    s.substitute = { for: s.as, rule };
    s.as = this.substituteFor(s.as);
  }

  /** BR-WF04 on a decision the creator took in legacy. True when the step is written as refused and nothing else follows. */
  decideOwn(s, made, out, attempted) {
    const call = s._call, creator = made.as;
    const refused = call.status >= 400 ? reasonOf(call) : null;
    this.selfDecisions.push({
      line: call.line, by: creator, do: s.do, http_status: call.status,
      ...(refused ? { reason: refused.reason } : { document_status: (call.response || {}).status ?? null }),
    });
    const args = { created_by: creator, decided_by: creator };
    if (refused && refused.actor_bound) { this.refusal = this.refuse(s, 'decision_refusal', args); out.push(s); return true; }
    const key = `${creator}|${s.do}`;
    if (!attempted.has(key)) {
      attempted.add(key);
      const attempt = { _line: s._line, _call: call, as: creator, do: s.do, with: s.with, _attempt: true };
      this.refusal = this.refuse(attempt, 'decision_refusal', args);
      out.push(attempt);
    }
    s.substitute = { for: creator, rule: 'BR-WF04' };
    s.as = this.substituteFor(creator);
    return false;
  }

  declareRoutes() {
    for (const type of this.declared.keys()) {
      const jobs = [...(this.deciderJobs.get(type) || [])].sort();
      if (!jobs.length) throw new Error(`${this.k.id}: a ${type} is submitted with no route and nobody decides one in the recording`);
      this.declared.set(type, jobs);
    }
  }

  /** Values the substitution changes. Called once the case's actors are known (emit-cases.cjs). */
  adjust(actors) {
    for (const a of this.spec.adjust || []) {
      const line = this.select(a.at)[0].line;
      const s = this.k.steps.find(x => x._line === line && !x._attempt);
      const ex = s && this.k.expectations.find(e => e.where === s && e.kind === 'value');
      if (!ex || !(a.key in s.expect)) throw new Error(`${this.k.id}: adjust ${a.key} at line ${line} has no recorded expectation`);
      this.adjustedValues.push({ line, key: a.key, legacy: s.expect[a.key] });
      ex.adjusted = ex.adjusted || {};
      if (a.how === 'substitute') {
        const map = Object.fromEntries(this.substitutes);
        const swap = v => (Array.isArray(v) ? v.map(swap) : map[v] || v);
        s.expect[a.key] = swap(s.expect[a.key]);
        ex.adjusted[a.key] = { substitute: map };
      } else if (a.how === 'holders') {
        const route = [...this.k.steps].reverse().find(x => x.do === 'approvals.route.create' && !x.expect_error && this.k.steps.indexOf(x) < this.k.steps.indexOf(s));
        const args = { step_jobs: route.with.steps.map(st => st.jobs || []), actor_jobs: Object.values(actors).map(u => u.job) };
        const result = this.ask('step_holders', args);
        s.expect[a.key] = result.holders;
        ex.adjusted[a.key] = { reference: { function: 'step_holders', args, result } };
      } else throw new Error(`${this.k.id}: unknown adjust ${a.how}`);
    }
  }

  get changed() {
    return this.selfDecisions.length + this.noRoute.length + this.declared.size + this.retargeted.length > 0;
  }

  routesGiven(entityName) {
    return [...this.declared].map(([type, jobs]) => ({
      approval_route: { document_type: type, name: entityName(type), steps: [{ name: entityName(type), jobs }], declared_for: 'BR-WF03' },
    }));
  }

  /** The difference block part this pass is responsible for. */
  difference() {
    if (!this.changed) return null;
    const legacy = {}, next = {}, reason = [], lines = [];
    const add = (list, key) => { if (list.length) { legacy[key] = list; lines.push(...list.map(x => x.line)); } };
    add(this.selfDecisions, 'self_decisions'); add(this.submitsWithoutRoute, 'submits_without_a_route'); add(this.noRoute, 'submits_before_any_route');
    add(this.legacyOnly, 'steps_only_in_legacy'); add(this.retargeted, 'reads_by_the_creator'); add(this.adjustedValues, 'values_before_the_substitute');
    if (this.selfDecisions.length) {
      next.creator_decision = errorOf(this.refusal);
      if (this.substitutes.size) next.substitutes = Object.fromEntries(this.substitutes);
      reason.push(`قرار المالك 2026-11-26 (مُلزِم): BR-WF04 «لا يقرر صاحب الطلب في طلبه، ولا مسؤول النظام» يسري على كل اعتماد، ومنه القيود وأوامر الشراء والاستلام وفواتير المشتريات والمصروف المقدم وإغلاق العهدة. في إستر 5.0 قرر منشئ المستند فيه (self_decisions، السطور ${this.selfDecisions.map(x => x.line).join('، ')}). في إستر الجديد تُرفض محاولته (${this.refusal.code}، من estr_ref.py)، ويقرر بدله معتمد ثانٍ معلَن (substitute_for) بوظيفته ومكانه، فتبقى نتيجة القرار كما سُجّلت`);
    }
    if (this.declared.size) {
      next.declared_routes = [...this.declared.keys()];
      reason.push('BR-WF03: لا اعتماد بلا مسار. في إستر 5.0 أُرسل المستند بلا مسار فاعتُمد اعتمادًا واحدًا بصلاحية الشاشة (submits_without_a_route)؛ في إستر الجديد تعلن الحالة في given مسارًا بخطوة واحدة بوظيفة من قرر في التسجيل (approval_route، declared_for: BR-WF03)');
    }
    if (this.noRoute.length) {
      next.submit_without_route = errorOf(this.k.expectations.find(e => e.kind === 'reference' && e.call.function === 'submit_refusal').call.result);
      reason.push('BR-WF03: أُرسل المستند قبل أن يُنشأ له مسار، فيرفض إستر الجديد الإرسال (workflow.no_route) ولا يعتمده اعتمادًا واحدًا؛ ما بناه الاختبار القديم على ذلك المستند لا يحدث (steps_only_in_legacy)');
    }
    if (this.retargeted.length) reason.push('BR-WF08: صاحب الطلب لا يرى طلبه في صندوق القرار؛ القراءة التي أرته طلبه في إستر 5.0 يقوم بها المعتمد البديل (reads_by_the_creator)');
    return { legacy_actual: legacy, expected_new: next, reason: reason.join(' | '), lines };
  }
}

const applyDuties = (k, spec, ask, select) => new Duties(k, spec, ask, select).run();

module.exports = { applyDuties, reasonOf, decisionDoc, REASONS };
