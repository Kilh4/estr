'use strict';
// Writes golden/<domain>/BR-xxx-<slug>.case.yaml from what legacy ESTR 5.0 really did (golden/_recorded/traces/*.jsonl).
//
//   node tools/golden-extractor/emit-cases.cjs --recorded golden/_recorded --scope golden/scope/phase-2-3.json --out golden
//        [--legacy ../legacy] [--only BR-GL01,BR-GL02] [--check]
//
// Rules of the tool (AGENTS.md: no expected value is typed by hand):
//   * Inputs (given / when) are the recorded requests, renamed with the glossary words of emit-routes.cjs.
//   * Every `expect` value is the value the legacy server answered, read from the recorded response by a path (emit-lib.cjs).
//     The case records the trace line and the path of each expectation (evidence.expectations) so verify_cases.py re-reads it.
//   * Every refusal keeps WHY legacy refused (expect_error.reason, from details.code or reasons.json), not only the HTTP status.
//   * The body is ESTR behaviour. Where ESTR intentionally differs (status new_behaviour) the new value comes from
//     tools/reference-calcs/estr_ref.py, asked through its command line, and the legacy value goes ONLY to difference.legacy_actual.
//     BR-WF04 / BR-WF03 on every approval (owner decision 2026-11-26) are applied by emit-duties.cjs: declared substitute approvers,
//     the creator's refused attempt, declared routes.
//   * --check writes nothing and exits 1 if a file on disk differs from what the tool would write.
const fs = require('node:fs');
const path = require('node:path');
const { spawnSync } = require('node:child_process');
const { evalPath, toYaml, snake } = require('./emit-lib.cjs');
const { ENTITY, FIELD, COLUMN, DECIMALS, CENTS, route } = require('./emit-routes.cjs');
const { SPECS } = require('./emit-specs.cjs');
const { applyDuties, reasonOf } = require('./emit-duties.cjs');

const argv = Object.fromEntries(process.argv.slice(2).reduce((a, v, i, all) => (v.startsWith('--') ? a.push([v.slice(2), all[i + 1] && !all[i + 1].startsWith('--') ? all[i + 1] : true]) : 0, a), []));
const repo = path.resolve(__dirname, '..', '..');
const recorded = path.resolve(argv.recorded || path.join(repo, 'golden', '_recorded'));
const scopeFile = path.resolve(argv.scope || path.join(repo, 'golden', 'scope', 'phase-2-3.json'));
const out = path.resolve(argv.out || path.join(repo, 'golden'));
const legacy = path.resolve(argv.legacy || path.join(repo, '..', 'legacy'));
const only = typeof argv.only === 'string' ? new Set(argv.only.split(',')) : null;
const PENDING = 'PENDING: لم يوقّع المحاسب بعد (awaiting accountant signature)';
const PENDING_PM = 'PENDING: بالمعنى لا بالاسم؛ يراجعها المحاسب أولًا ثم مدير المشروع (awaiting accountant signature, then project manager review)';

// ---------- the legacy catalog (screen id -> name, form labels) ----------
// Read from ../legacy (data.js through model.js) when it is there. The labels of the screens the cases use are also kept in
// legacy-labels.json, so `--check` gives the same answer where ../legacy is not checked out (CI); with ../legacy present the
// snapshot itself is checked against the catalog and rewritten by a normal run.
const LABELS_FILE = path.join(__dirname, 'legacy-labels.json');
const hasLegacy = fs.existsSync(path.join(legacy, 'data.js')) && fs.existsSync(path.join(legacy, 'model.js'));
const snapshot = fs.existsSync(LABELS_FILE) ? JSON.parse(fs.readFileSync(LABELS_FILE, 'utf8')).screens : {};
const usedScreens = {};
const fromLegacy = (() => {
  if (!hasLegacy) return null;
  const catalog = JSON.parse(fs.readFileSync(path.join(legacy, 'data.js'), 'utf8').replace(/^window\.ERP_DATA=/, '').replace(/;\s*$/, ''));
  const screens = new Map(catalog.screens.map(s => [s.id, s]));
  const { schema } = require(path.join(legacy, 'model.js'));
  return id => {
    const s = screens.get(id);
    if (!s) return null;
    const f = schema(s);
    return { name: s.n, fields: Object.fromEntries([...f.fields].map(([k, v]) => [k, v.l])), grids: Object.fromEntries([...f.grids].map(([k, cols]) => [k, cols.map(c => c.l)])) };
  };
})();
function screenOf(id) {
  if (!usedScreens[id]) {
    const s = fromLegacy ? fromLegacy(id) : snapshot[id];
    if (!s) throw new Error(`screen ${id} is in neither ${legacy}/data.js nor legacy-labels.json`);
    usedScreens[id] = s;
  }
  return usedScreens[id];
}
const labelsOf = id => { const s = screenOf(id); return { fields: new Map(Object.entries(s.fields)), grids: new Map(Object.entries(s.grids)) }; };
const entityOf = id => { const s = screenOf(id); const e = ENTITY[s.name]; if (!e) throw new Error(`screen ${id} (${s.name}) is not in ENTITY (emit-routes.cjs)`); return e; };
const labelsText = () => JSON.stringify({
  description: 'Labels of the legacy ESTR 5.0 screens the golden cases use, from legacy/data.js through legacy/model.js schema(). Written by emit-cases.cjs; never edited by hand.',
  screens: Object.fromEntries(Object.keys(usedScreens).sort().map(id => [id, usedScreens[id]])),
}, null, 1) + '\n';

// ---------- helpers ----------
const text = (n, places) => {
  const s = String(n).trim();
  const m = /^(-?)(\d+)(?:\.(\d+))?$/.exec(s);
  if (!m) return s;
  return `${m[1]}${m[2]}.${(m[3] || '').padEnd(places, '0')}`;
};
const cents = n => (Number.isInteger(n) ? `${n < 0 ? '-' : ''}${Math.floor(Math.abs(n) / 100)}.${String(Math.abs(n) % 100).padStart(2, '0')}` : n);
const usedVars = new Set();

function parseSel(sel) {
  const m = /^(?:L(\d+) )?(GET|POST|PUT|DELETE) (\S+?)(?:#(-?\d+|\*))?$/.exec(sel);
  if (!m) throw new Error(`bad selector ${sel}`);
  return { line: m[1] ? Number(m[1]) : null, method: m[2], prefix: m[3], n: m[4] === undefined ? 0 : m[4] === '*' ? '*' : Number(m[4]) };
}
// 'L88 GET /api/x' is the call on trace line 88 and fails if that line is not a GET of /api/x (so a re-recorded trace cannot
// silently shift a case); '<METHOD> <prefix>#n' is the n-th call of the rule's test that starts like that (-1 = last, * = all).
function select(calls, sel) {
  const s = parseSel(sel);
  if (s.line !== null) {
    const c = calls.find(x => x.line === s.line);
    if (!c || c.method !== s.method || !c.path.startsWith(s.prefix)) throw new Error(`selector "${sel}": trace line ${s.line} is ${c ? c.method + ' ' + c.path : 'not in this test'}`);
    return [c];
  }
  const hits = calls.filter(c => c.method === s.method && c.path.startsWith(s.prefix));
  const pick = s.n === '*' ? hits : [hits.at(s.n)];
  if (!pick.length || pick.some(x => !x)) throw new Error(`selector "${sel}" matches nothing (${hits.length} candidates)`);
  return pick;
}

// ---------- translating one recorded call ----------
class Case {
  constructor(id, spec, calls) {
    this.id = id; this.spec = spec; this.calls = calls;
    this.users = { admin: { job: 'system_administrator', place: 'company:C-1' } };
    this.refs = { record: new Map(), user: new Map([[1, 'admin']]) };   // legacy's built-in administrator is user 1 (control5 BR-F05)
    this.counters = {};
    this.given = []; this.steps = []; this.dropped = new Set(); this.lines = []; this.keepVersion = false; this.codes = new Map();
  }

  ref(kind, id) {
    const hit = (this.refs[kind] || new Map()).get(Number(id));
    const learned = this.learned && this.learned.get(`${kind}:${Number(id)}`);
    if (!hit && learned) {
      const step = this.steps.find(s => s._line === learned.fromLine);
      if (!step) throw new Error(`${this.id}: learned id ${id} comes from line ${learned.fromLine}, which is not a step`);
      step.save_as = learned.name; usedVars.add(`${this.id}:${learned.name}`);
      return `$${learned.name}`;
    }
    if (!hit) throw new Error(`${this.id}: ${kind} ${id} was never created in this test`);
    if (hit.startsWith('$')) usedVars.add(`${this.id}:${hit.slice(1)}`);
    return hit;
  }

  name(entityKey) { this.counters[entityKey] = (this.counters[entityKey] || 0) + 1; return `${entityKey}_${this.counters[entityKey]}`; }

  convert(value, hint = '', centsKeys = [], inCents = false) {
    if (Array.isArray(value)) return value.map(x => this.convert(x, hint, centsKeys, inCents));
    if (value && typeof value === 'object') {
      const o = {};
      for (const [k, v] of Object.entries(value)) {
        if (k === 'password' || (k === 'version' && !this.keepVersion)) continue;
        const [key, val] = this.convertEntry(k, v, centsKeys, inCents);
        o[key] = val;
      }
      return o;
    }
    return inCents && typeof value === 'number' ? cents(value) : value;
  }

  convertEntry(k, v, centsKeys, inCents) {
    const isCents = inCents || centsKeys.includes(k);
    if (k === 'unitId') return ['place', v ? `project:${this.ref('record', v)}` : 'company:C-1'];
    if (k === 'version') return ['expected_version', v];
    if (k === 'template') return ['job', v];
    if (k === 'templates') return ['jobs', v];
    if (/Id$/.test(k) && Number.isInteger(v) && v > 0) return [snake(k.replace(/Id$/, '')), this.ref(/user/i.test(k) ? 'user' : 'record', v)];
    if (/^(toUser|userId)$/.test(k) && Number.isInteger(v)) return [snake(k.replace(/Id$/, '')), this.ref('user', v)];
    return [snake(k), this.convert(v, k, centsKeys, isCents)];
  }

  grid(screenId, rows, gridKey) {
    const labels = labelsOf(screenId).grids.get(gridKey) || [];
    return rows.map(row => {
      const line = {};
      row.forEach((cell, i) => {
        if (cell === '' || cell === false || cell === null) return;
        const alias = COLUMN[labels[i]];
        if (!alias) { this.dropped.add(`${labels[i]} (column)`); return; }
        line[alias] = DECIMALS[alias] ? text(cell, DECIMALS[alias]) : cell;
      });
      return line;
    });
  }

  fieldsOf(screenId, fields) {
    const labels = labelsOf(screenId).fields;
    const o = {};
    for (const [k, v] of Object.entries(fields || {})) {
      if (v === '' || v === null || v === false) continue;
      const alias = { 'الكود': 'code', 'الاسم العربي': 'name', ...FIELD }[labels.get(k)];
      if (!alias) { this.dropped.add(`${labels.get(k)} (field)`); continue; }
      if (alias === 'based_on' && this.codes.has(v)) {
        usedVars.add(`${this.id}:${this.codes.get(v).slice(1)}`);
        o[alias] = this.codes.get(v);
        continue;
      }
      o[alias] = v;
    }
    return o;
  }
}

// ---------- building the steps of one rule ----------
function build(id, spec, all, index) {
  const calls = all.map((c, i) => ({ ...c, line: i + 1 })).filter(c => c.test.includes(spec.test));
  if (!calls.length) throw new Error(`${id}: no recorded call of a test containing "${spec.test}"`);
  const k = new Case(id, spec, calls);
  k.learned = new Map();
  for (const l of spec.learn || []) {
    const from = select(calls, l.from)[0], at = select(calls, l.at)[0];
    const id = evalPath(at.response, l.path);
    if (!Number.isInteger(id)) throw new Error(`${k.id}: learn ${l.path} at line ${at.line} is not an id`);
    k.learned.set(`${l.kind || 'record'}:${id}`, { fromLine: from.line, name: l.name });
  }
  const dropLines = new Set((spec.drop || []).flatMap(s => select(calls, s).map(c => c.line)));
  for (const call of calls) {
    if (dropLines.has(call.line)) continue;
    translate(k, call);
  }
  attachExpectations(k, calls);
  k.duties = applyDuties(k, spec, reference, sel => select(calls, sel));
  return k;
}

function actorOf(k, call) {
  if (!k.users[call.actor] && !/^(unknown|bearer|anonymous)/.test(call.actor)) throw new Error(`${k.id}: actor ${call.actor} was never created`);
  if (/^(unknown|bearer|anonymous)/.test(call.actor)) throw new Error(`${k.id}: line ${call.line} has no named actor (${call.actor})`);
  return call.actor;
}

function translate(k, call) {
  const r = route(call.method, call.path);
  const o = r.opts;
  const q = Object.fromEntries(new URLSearchParams(call.path.split('?')[1] || '').entries());
  if (o.login) return;
  if (o.drop) return;
  if (o.user) return addUser(k, call);
  if (o.screenCreate) return screenCreate(k, call, r.groups[0]);
  const step = { _line: call.line, _call: call, as: actorOf(k, call) };
  Object.assign(step, stepOf(k, call, r, q));
  k.steps.push(step);
}

function addUser(k, call) {
  const b = call.request;
  const unit = b.unitId ? `project:${k.ref('record', b.unitId)}` : 'company:C-1';
  if (call.status === 201) {
    // /api/access/users answers { user } and takes a template; the older /api/users (audit14) answers the user and takes a role.
    k.users[b.username] = { job: b.template || b.role, place: unit };
    k.refs.user.set((call.response.user || call.response).id, b.username);
    k.lines.push({ line: call.line, role: 'given' });
  }
}

function screenCreate(k, call, sid) {
  const e = entityOf(sid);
  const b = call.request;
  if (e.master && call.status === 201) {
    const fields = k.fieldsOf(sid, b.fields);
    k.refs.record.set(call.response.id, fields.code);
    k.given.push({ [e.key]: fields });
    k.lines.push({ line: call.line, role: 'given' });
    return;
  }
  const w = { ...k.fieldsOf(sid, b.fields) };
  const lines = Object.entries(b.grids || {}).flatMap(([gk, rows]) => k.grid(sid, rows, gk));
  if (lines.length) w.lines = lines;
  const step = { _line: call.line, _call: call, as: actorOf(k, call), do: `${e.module}.${e.key}.create`, with: w };
  if (call.status < 400 && call.response.id) {
    const v = k.name(e.key);
    k.refs.record.set(call.response.id, `$${v}`);
    step.save_as = v;
    if (call.response.code) k.codes.set(call.response.code, `$${v}`);
  }
  k.steps.push(step);
}

function docRef(k, kind, id) { return k.ref(kind, id); }

function stepOf(k, call, r, q) {
  const o = r.opts, g = r.groups;
  const withQ = Object.fromEntries(Object.entries(q).map(([a, b]) => [snake(a), b]));
  if (o.screenAction) return actionStep(k, call, g);
  if (o.screenGet) { const e = entityOf(g[0]); return { do: `${e.module}.${e.key}.get`, with: { document: docRef(k, 'record', g[1]) }, _read: true }; }
  if (o.screenAudit) { const e = entityOf(g[0]); return { do: `${e.module}.${e.key}.audit_trail`, with: { document: docRef(k, 'record', g[1]) }, _read: true }; }
  if (o.screenTrail) { const e = entityOf(g[0]); return { do: 'approvals.trail.get', with: { document_type: e.key, document: docRef(k, 'record', g[1]) }, _read: true }; }
  let op = r.op;
  const w = { ...withQ };
  if (o.action) { op += snake(call.request.action); }
  if (o.monthParam) w.month = g[0];
  if (o.yearParam) w.year = g[0];
  (o.params || []).forEach((kind, i) => { w[kind === 'record' ? 'project' in w ? 'document' : paramName(op) : kind] = docRef(k, kind, g[i]); });
  if (call.request && typeof call.request === 'object') {
    const body = { ...call.request }; if (o.action) delete body.action;
    if (o.screenIdKey && body[o.screenIdKey]) { w.document_type = entityOf(body[o.screenIdKey]).key; delete body[o.screenIdKey]; }
    k.keepVersion = op === 'approvals.route.update';
    Object.assign(w, k.convert(body, '', o.cents ? CENTS[o.cents] : []));
    k.keepVersion = false;
  }
  const step = { do: op, with: w, _read: !!o.query };
  if (o.creates && call.status < 400) {
    const id = call.response[o.createsKey || 'id'];
    const v = k.name(o.creates); k.refs[o.creates] = k.refs[o.creates] || new Map(); k.refs[o.creates].set(id, `$${v}`); step.save_as = v;
  }
  return step;
}

const paramName = op => (/project_cost|cost_budget/.test(op) ? 'project' : /journal_entry\.reverse/.test(op) ? 'journal_entry' : /invoice_match/.test(op) ? 'invoice' : 'document');

function actionStep(k, call, g) {
  const e = entityOf(g[0]);
  const b = { ...call.request };
  const action = b.action; delete b.action;
  const w = { document: docRef(k, 'record', g[1]), ...k.convert(b) };
  return { do: `${e.module}.${e.key}.${snake(action)}`, with: w };
}

// ---------- expectations ----------
function attachExpectations(k, calls) {
  const spec = k.spec;
  k.expectations = [];
  for (const step of k.steps) {
    const call = step._call;
    if (call.status >= 400) {
      step.expect_error = { status: call.status, reason: reasonOf(call).reason };
      k.expectations.push({ where: step, line: call.line, kind: 'error' });
    }
  }
  for (const ex of spec.expects || []) {
    for (const call of select(calls, ex.at)) {
      const step = k.steps.find(s => s._line === call.line);
      if (!step) throw new Error(`${k.id}: ${ex.at} (line ${call.line}) is not a step of the case`);
      const o = {};
      for (const [key, p] of Object.entries(ex.project)) {
        const v = evalPath(call.response, p);
        if (v === undefined) throw new Error(`${k.id}: line ${call.line} has nothing at ${p}`);
        o[key] = v;
      }
      step.expect = { ...(step.expect || {}), ...o };
      k.expectations.push({ where: step, line: call.line, kind: 'value', project: ex.project });
    }
  }
  k.steps = k.steps.filter(s => !(s._read && !s.expect && !s.expect_error));
  k.lines.push(...k.steps.map(s => ({ line: s._line })));
}

// ---------- reference calculations (estr_ref.py through its command line) ----------
function reference(fn, args) {
  const python = process.env.ESTR_PYTHON || 'python';
  const r = spawnSync(python, ['-I', path.join(repo, 'tools', 'reference-calcs', 'estr_ref.py'), '--call', fn, JSON.stringify(args)], { encoding: 'utf8' });
  if (r.status !== 0) throw new Error(`estr_ref.py ${fn} failed: ${r.stderr || r.stdout}`);
  return JSON.parse(r.stdout);
}

// ---------- where ESTR intentionally differs (status new_behaviour) ----------
// legacy_actual is read from the recording; expected_new is asked of estr_ref.py; the reason is the written decision it rests on.
// The BR-WF03 / BR-WF04 part comes from emit-duties.cjs; the recipes below add what is particular to one rule.
function at(all, sel) {
  const calls = all.map((c, i) => ({ ...c, line: i + 1 }));
  const s = parseSel(sel);
  const c = calls[s.line - 1];
  if (!c || c.method !== s.method || !c.path.startsWith(s.prefix)) throw new Error(`difference evidence "${sel}" is not that call`);
  return c;
}

function differenceOf(k, spec, all) {
  const refs = [];
  const ask = (fn, args) => { const result = reference(fn, args); refs.push({ function: fn, args, result }); return result; };
  const parts = [k.duties.difference(), ...(spec.difference ? spec.difference.recipes : []).map(key => RECIPES[key](k, all, ask))].filter(Boolean);
  if (!parts.length) return null;
  k.references = refs;
  k.reasonLines = [...new Set(parts.flatMap(p => p.lines))].sort((a, b) => a - b);
  k.otherTests = [...new Set(parts.flatMap(p => p.tests || []))];
  return {
    legacy_actual: Object.assign({}, ...parts.map(p => p.legacy_actual)),
    expected_new: Object.assign({}, ...parts.map(p => p.expected_new)),
    reason: parts.map(p => p.reason).join(' | '),
    approved_by: PENDING,
  };
}

const RECIPES = {
  // BR-P02's rule text keeps the legacy single approval without a route; the recording of that is in the BR-P05 test.
  P02(k, all, ask) {
    const submit = at(all, 'L86 POST /api/screens/s6b615f7/records/7/action'), approve = at(all, 'L93 POST /api/screens/s6b615f7/records/7/action');
    const r = ask('submit_refusal', { steps: null, amount: null });
    return {
      legacy_actual: { submit_without_a_route: { line: submit.line, test: submit.test, document_status: evalPath(submit.response, 'status') },
        one_approval_without_a_route: { line: approve.line, test: approve.test, document_status: evalPath(approve.response, 'status') } },
      expected_new: { submit_without_a_route: { status: r.status, code: r.code } },
      reason: 'BR-WF03 (docs/business-rules/workflow.md): لا اعتماد صامت. نص BR-P02 في إستر 5.0 يقبل الإرسال بلا مسار ويكتفي باعتماد واحد على صلاحية الشاشة؛ التسجيل في اختبار BR-P05 (السطران 86 و93، قبل أن يُنشأ أي مسار). في إستر الجديد يُرفض ذلك الإرسال (workflow.no_route)، وحالة BR-P05 تقول الشيء نفسه في متنها',
      lines: [submit.line, approve.line], tests: [submit.test, approve.test],
    };
  },
  // BR-P06: legacy refuses the creator only after an administrator turns creatorCannotApprove on.
  P06(k, all) {
    const denied = at(all, 'L122 PUT /api/approvals/settings'), on = at(all, 'L123 PUT /api/approvals/settings');
    return {
      legacy_actual: { creator_cannot_approve_setting: { refused_to_the_creator: { line: denied.line, http_status: denied.status }, turned_on: { line: on.line, http_status: on.status, value: evalPath(on.response, 'creatorCannotApprove') } } },
      expected_new: {},
      reason: 'في إستر 5.0 «لا يعتمد المنشئ» إعداد يُفعّله مدير النظام (السطران 122 و123، والافتراضي مطفأ)؛ في إستر الجديد القاعدة دائمة بلا إعداد، فلا يحمل متن الحالة خطوة الإعداد',
      lines: [denied.line, on.line],
    };
  },
};

// ---------- writing ----------
function split(k) {
  const inWhen = s => !s._read || s.expect_error;
  const lastWrite = k.steps.map((s, i) => (inWhen(s) ? i : -1)).reduce((a, b) => Math.max(a, b), -1);
  const when = [], then = [];
  k.steps.forEach((s, i) => { (inWhen(s) || i < lastWrite ? when : then).push(s); });
  return { when, then };
}

function clean(s) {
  const o = { as: s.as, do: s.do };
  if (s.substitute) o.substitute = s.substitute;
  if (Object.keys(s.with || {}).length) o.with = s.with;
  if (s.save_as && usedVars.has(`${s.__id}:${s.save_as}`)) o.save_as = s.save_as;
  if (s.expect) o.expect = s.expect;
  if (s.expect_error) o.expect_error = s.expect_error;
  return o;
}

const entityName = key => Object.entries(ENTITY).find(([, e]) => e.key === key)[0];

function actorsOf(k) {
  const used = u => k.steps.some(s => s.as === u || JSON.stringify(s.with || {}).includes(JSON.stringify(u)));
  return Object.fromEntries(Object.entries(k.users).filter(([u]) => used(u)));
}

function expectationOut(e, when, fixedThen, then) {
  return {
    where: locate(e.where, when, fixedThen, then), line: e.line, kind: e.kind,
    ...(e.project ? { project: e.project } : {}), ...(e.adjusted ? { adjusted: e.adjusted } : {}), ...(e.call ? { call: e.call } : {}),
  };
}

function emit(id, scopeRule, spec, k, index) {
  k.steps.forEach(s => { s.__id = id; });
  const actors = actorsOf(k);
  const { when, then } = split(k);
  const fixedThen = then.map(s => ({ as: s.as, query: s.do, ...(Object.keys(s.with || {}).length ? { with: s.with } : {}), expect: s.expect }));
  const testFile = `${scopeRule.legacy_tests.find(t => t === spec.file) || spec.file}.test.cjs`;
  const fileLine = (index.files || []).find(f => f.file === `${spec.file}.test.cjs`) || {};
  const recordedAt = fileLine.recordedAt || index.recordedAt;
  const tests = [k.calls[0].test, ...(k.otherTests || []).filter(t => t !== k.calls[0].test)];
  const doc = {
    id, title: spec.title, status: spec.status || (k.difference ? 'new_behaviour' : 'recorded'),
    source: { rule: `docs/business-rules/${spec.doc}.md#${id}`, test: `legacy/test/${testFile}`, legacy_version: index.legacyVersion, recorded_at: recordedAt },
    approved_by: spec.approvedBy === 'PENDING_PM' ? PENDING_PM : PENDING,
    evidence: {
      kind: spec.evidence || 'recorded',
      trace: `golden/_recorded/traces/${spec.file}.jsonl`,
      test: tests.length === 1 ? tests[0] : tests,
      lines: [...new Set(k.lines.map(l => l.line))].sort((a, b) => a - b),
      expectations: k.expectations.map(e => expectationOut(e, when, fixedThen, then)),
      ...(k.dropped.size ? { legacy_only_fields_not_carried: [...k.dropped].sort() } : {}),
    },
    actors,
    given: [...(spec.clock ? [{ clock: { today: recordedAt } }] : []), ...k.given, ...k.duties.routesGiven(entityName)],
    when: when.map(s => clean(s)),
    then: fixedThen,
  };
  if (!doc.given.length) delete doc.given;
  if (k.difference) {
    doc.difference = k.difference;
    doc.evidence.difference_lines = k.reasonLines;
    if (k.references && k.references.length) doc.evidence.reference_calls = k.references;
  }
  if (spec.notes) doc.notes = spec.notes;
  return doc;
}

function locate(step, when, thenList, thenSteps) {
  const w = when.indexOf(step);
  if (w >= 0) return `when[${w}]`;
  const t = thenSteps.indexOf(step);
  if (t >= 0) return `then[${t}]`;
  throw new Error('expectation on a step that was not written');
}

/** Case files of a rule other than the one the tool writes (a renamed slug leaves one behind). */
function strays(id, keep) {
  const found = [];
  const walk = dir => { for (const e of fs.readdirSync(dir, { withFileTypes: true })) { const p = path.join(dir, e.name); if (e.isDirectory()) walk(p); else if (e.name.startsWith(`${id}-`) && e.name.endsWith('.case.yaml') && p !== keep) found.push(p); } };
  walk(out);
  return found;
}

function main() {
  const scope = JSON.parse(fs.readFileSync(scopeFile, 'utf8'));
  const index = JSON.parse(fs.readFileSync(path.join(recorded, 'index.json'), 'utf8'));
  const traces = {};
  const load = f => (traces[f] = traces[f] || fs.readFileSync(path.join(recorded, 'traces', `${f}.jsonl`), 'utf8').trim().split('\n').map(JSON.parse));
  let written = 0, changed = 0;
  const skipped = [];
  for (const rule of scope.rules.filter(r => r.evidence !== 'to_record')) {
    if (only && !only.has(rule.id)) continue;
    const spec = SPECS[rule.id];
    if (!spec) throw new Error(`${rule.id} is in scope with recorded evidence but has no entry in emit-specs.cjs`);
    // A rule whose recording holds no step that shows the behaviour (audit14 BR-AU02 plants rows by SQL and runs the check in process)
    // gets no case file rather than an invented one: the spec says why, and the coverage report shows the rule as missing.
    if (spec.noCase) {
      skipped.push(rule.id);
      for (const stray of strays(rule.id, null)) { changed++; if (argv.check) console.error(`stray case file: ${stray}`); else fs.rmSync(stray); }
      continue;
    }
    const k = build(rule.id, spec, load(spec.file), index);
    k.duties.adjust(actorsOf(k));
    k.difference = differenceOf(k, spec, load(spec.file));
    const doc = emit(rule.id, rule, spec, k, index);
    const header = `# مولَّد بـ tools/golden-extractor/emit-cases.cjs من ${doc.evidence.trace}. لا تُعدَّل القيم المتوقعة يدويًا: القاعدة أن تُقرأ من التسجيل (evidence) أو من estr_ref.py.\n`;
    const file = path.join(out, spec.dir, `${rule.id}-${spec.slug}.case.yaml`);
    const body = header + toYaml(doc) + '\n';
    const old = fs.existsSync(file) ? fs.readFileSync(file, 'utf8') : null;
    written++;
    if (old !== body) { changed++; if (!argv.check) { fs.mkdirSync(path.dirname(file), { recursive: true }); fs.writeFileSync(file, body); } else console.error(`differs: ${file}`); }
    for (const stray of strays(rule.id, file)) { changed++; if (argv.check) console.error(`stray case file: ${stray}`); else fs.rmSync(stray); }
  }
  if (!only) {
    const old = fs.existsSync(LABELS_FILE) ? fs.readFileSync(LABELS_FILE, 'utf8') : null, next = labelsText();
    if (old !== next) { changed++; if (argv.check) console.error(`differs: ${LABELS_FILE}${hasLegacy ? '' : ' (no ../legacy here)'}`); else fs.writeFileSync(LABELS_FILE, next); }
  }
  console.log(`emit-cases: ${written} cases${argv.check ? ' checked' : ' written'}, ${changed} ${argv.check ? 'differ' : 'changed'}${skipped.length ? `, no case by design: ${skipped.join(', ')}` : ''}`);
  if (argv.check && changed) process.exit(1);
}

if (require.main === module) main();
module.exports = { parseSel, select, build, differenceOf, Case };
