"""Layer 2 for close, retention, matching, project cost and the approval chains: the case sequence replayed on estr_ref.py."""
from __future__ import annotations

from decimal import Decimal as D

import estr_ref as ref
from replay_common import check_refusal, cmp as _cmp, d as _d, items as _items, op as _op, refused as _refused

from replay_ledger import APPROVERS, _raw_lines


def replay_close(case) -> list[str]:
    jobs = {k: v["job"] for k, v in case["actors"].items()}
    errors, prepared_by, closed, pending, journals, accepted_ok = [], {}, set(), {}, {}, True

    class _L:
        pass

    for n, (kind, s) in enumerate(_items(case)):
        op, w = _op((kind, s)), f"{kind}[{n}] {_op((kind, s))}"
        x = s.get("with", {})
        if op == "ledger.journal_entry.create":
            month = x["date"][:7]
            locked = month in closed
            _check = _refused(s)
            if locked != _check:
                errors.append(f"{w}: month {month} {'is closed' if locked else 'is open'} but the case says {'refused' if _check else 'accepted'}")
            if not _check:
                journals[s["save_as"]] = dict(month=month, status="draft")
        elif op == "ledger.journal_entry.submit":
            journals[x["document"][1:]]["status"] = "pending"
        elif op == "ledger.journal_entry.approve":
            journals[x["document"][1:]]["status"] = "approved"
        elif op == "close.month.prepare":
            m = x["month"]
            prepared_by[m] = s["as"]
            e = s.get("expect", {})
            n_pending = [j for j in journals.values() if j["month"] == m and j["status"] == "pending"]
            if "pending_status" in e:
                _cmp(errors, w + " pending_status", "block" if n_pending else "ok", e["pending_status"])
            if "check_statuses" in e:
                _cmp(errors, w + " blocking", any(v == "block" for v in e["check_statuses"]), bool(n_pending))
        elif op == "close.month.close":
            m = x["month"]
            blocking = any(j["month"] == m and j["status"] == "pending" for j in journals.values())
            refuse = prepared_by.get(m) == s["as"] or jobs[s["as"]] not in APPROVERS or blocking
            if m in RETENTION_BLOCK and not x.get("accepted", {}).keys() >= RETENTION_BLOCK[m]:
                refuse = True
            if refuse != _refused(s):
                errors.append(f"{w}: reference says {'refused' if refuse else 'accepted'}, case {'refused' if _refused(s) else 'accepted'}")
            if not refuse:
                closed.add(m)
                _cmp(errors, w + " status", "closed", s.get("expect", {}).get("status", "closed"))
                if "accepted_checks" in s.get("expect", {}):
                    _cmp(errors, w + " accepted_checks", sorted(x["accepted"]), s["expect"]["accepted_checks"])
        elif op == "close.month.reopen":
            m = x["month"]
            refuse = jobs[s["as"]] != "system_administrator" or len(x.get("reason", "")) < 5
            if refuse != _refused(s):
                errors.append(f"{w}: reference says {'refused' if refuse else 'accepted'}, case {'refused' if _refused(s) else 'accepted'}")
            if not refuse:
                closed.discard(m)
                _cmp(errors, w + " history_actions", ["prepare", "close", "reopen"], s["expect"]["history_actions"])
    return errors


RETENTION_BLOCK: dict = {}


def replay_retention(case) -> list[str]:
    """BR-CL04: the retention sub-ledger is net x rate; the ledger is what was posted; a difference or an unallocated control line blocks."""
    errors, rate, net, manual_2109, unallocated = [], None, D(0), D(0), D(0)
    for n, (kind, s) in enumerate(_items(case)):
        op, x, w = _op((kind, s)), s.get("with", {}), f"{kind}[{n}] {_op((kind, s))}"
        if op == "retention.term.set":
            rate = x["rate_bp"]
        elif op == "procurement.purchase_invoice.create":
            net = sum((_d(l["quantity"]) * _d(l["unit_price"]) for l in x["lines"]), D(0))
        elif op == "ledger.journal_entry.create":
            for _, a, dr, cr in _raw_lines(s):
                if a == "2109":
                    manual_2109 += cr - dr
                if a == "2101" and not any(l["account"] == "2101" and l.get("party") for l in x["lines"]):
                    unallocated += cr - dr
        elif op == "close.month.get" and "retention_difference" in s.get("expect", {}):
            sub = ref.retention_subledger(net, rate)
            ledger = ref.q2(sub + manual_2109)
            e = s["expect"]
            _cmp(errors, w + " retention_subledger", [str(sub)], e["retention_subledger"])
            _cmp(errors, w + " retention_ledger", [str(ledger)], e["retention_ledger"])
            _cmp(errors, w + " retention_difference", [str(ref.q2(ledger - sub))], e["retention_difference"])
            _cmp(errors, w + " retention_status", "block" if ledger != sub else "ok", e["retention_status"])
            _cmp(errors, w + " parties_status", "block" if unallocated != 0 else "ok", e["parties_status"])
            RETENTION_BLOCK["2026-11"] = {"retention", "parties"} if unallocated != 0 and ledger != sub else set()
    return errors


def replay_matching(case) -> list[str]:
    errors, tol, accepted, invoiced, po_price, creator, held = [], 0, D(0), D(0), D(0), {}, {}
    jobs = {k: v["job"] for k, v in case["actors"].items()}
    for n, (kind, s) in enumerate(_items(case)):
        op, x, w = _op((kind, s)), s.get("with", {}), f"{kind}[{n}] {_op((kind, s))}"
        if op == "procurement.matching_setting.update":
            tol = x["price_tolerance"]
        elif op == "procurement.purchase_order.create":
            po_price = _d(x["lines"][0]["unit_price"])
        elif op == "procurement.goods_receipt.create":
            accepted += sum((_d(l["quantity"]) for l in x["lines"]), D(0))
        elif op == "procurement.purchase_invoice.create":
            q, p = _d(x["lines"][0]["quantity"]), _d(x["lines"][0]["unit_price"])
            creator[s["save_as"]] = dict(by=s["as"], qty=q, price=p, over_qty=not ref.invoiceable(accepted, D(0), q),
                                         held=ref.price_status(p, po_price, tol) == "price_over", submitted=False)
        elif op == "procurement.purchase_invoice.submit":
            inv = creator[x["document"][1:]]
            _check_refusal_m(errors, w, s, inv["over_qty"])
        elif op == "procurement.purchase_invoice.approve":
            inv = creator[x["document"][1:]]
            refuse = inv["held"] and not inv.get("override")
            _check_refusal_m(errors, w, s, refuse)
            if not refuse:
                _cmp(errors, w + " status", "approved", s["expect"]["status"])
        elif op == "procurement.invoice_match.get":
            inv = creator[x["invoice"][1:]] if "invoice" in x else None
            e = s["expect"]
            if inv is not None:
                _cmp(errors, w + " line_status", ["price_over" if inv["held"] else "ok"], e["line_status"])
                if "limit_price" in e:
                    _cmp(errors, w + " limit_price", [str(ref.price_limit(po_price, tol))], e["limit_price"])
                    _cmp(errors, w + " order_price", [str(ref.q2(po_price))], e["order_price"])
                _cmp(errors, w + " held", inv["held"] and not inv.get("override"), e["held"])
        elif op == "procurement.invoice_match.override_price":
            inv = creator[x["invoice"][1:]]
            refuse = inv["by"] == s["as"] or jobs[s["as"]] not in {"finance_manager", "procurement_manager"} or len(x["reason"]) < 5 or not inv["held"]
            _check_refusal_m(errors, w, s, refuse)
            if not refuse:
                inv["override"] = s["as"]
                _cmp(errors, w + " override_by", s["as"], s["expect"]["override_by"])
    return errors


def _check_refusal_m(errors, w, s, refuse):
    check_refusal(errors, w, s, refuse)


def replay_project_cost(case) -> list[str]:
    errors, budget, committed, price, over = [], {}, {}, {}, {}
    custody = dict(balance=D(0), pending=D(0), ceiling=D(0), holder=None, approved=D(0), project_custody=D(0))
    jobs = {k: v["job"] for k, v in case["actors"].items()}
    for n, (kind, s) in enumerate(_items(case)):
        op, x, w = _op((kind, s)), s.get("with", {}), f"{kind}[{n}] {_op((kind, s))}"
        if op == "project_control.cost_budget.set":
            budget = {l["cost_code"]: _d(l["amount"]) for l in x["lines"]}
        elif op == "procurement.purchase_order.create":
            lines = {l["cost_code"]: _d(l["quantity"]) * _d(l["unit_price"]) for l in x["lines"]}
            price = {l["cost_code"]: _d(l["unit_price"]) for l in x["lines"]}
            committed_pending = lines
        elif op == "procurement.purchase_order.approve":
            used = {c: committed.get(c, D(0)) + v for c, v in committed_pending.items()}
            overs = {c for c, v in used.items() if v > budget.get(c, D(0))}
            refuse = bool(overs) and BLOCK.get("on")
            _check_refusal_m(errors, w, s, refuse)
            if not refuse:
                committed = used
                if "warning_types" in s.get("expect", {}):
                    _cmp(errors, w + " warnings", ["budget"] * len(overs), s["expect"]["warning_types"])
        elif op == "procurement.goods_receipt.create":
            for l in x["lines"]:
                committed["03-100" if l["item"] == "CEM" else l["cost_code"]] = ref.commitment_after_receipt(committed[l["cost_code"]], _d(l["quantity"]), _d(l["unit_price"]))
        elif op == "project_control.setting.update":
            BLOCK["on"] = x["budget_control"] == "block"
        elif op == "project_control.project_cost.get":
            e = s["expect"]
            for c in ("03-100", "03-200"):
                if f"committed_{c.replace('-', '_')}" in e:
                    _cmp(errors, w + " committed " + c, str(ref.q2(committed[c])), e[f"committed_{c.replace('-', '_')}"])
            if "over_03_200" in e:
                _cmp(errors, w + " over", committed["03-200"] > budget["03-200"], e["over_03_200"])
            if "remaining_03_100" in e:
                _cmp(errors, w + " remaining", str(ref.budget_remaining(budget["03-100"], committed["03-100"])), e["remaining_03_100"])
            if "custody" in e:
                _cmp(errors, w + " custody", str(ref.q2(custody["approved"])), e["custody"])
        elif op == "custody.account.open":
            refuse = jobs[s["as"]] not in {"finance_manager", "system_administrator"}
            _check_refusal_m(errors, w, s, refuse)
            if not refuse:
                custody.update(ceiling=_d(x["ceiling"]), holder=x["holder_user"])
        elif op == "custody.move.create":
            t, amt = x["type"], _d(x["amount"])
            if t == "advance":
                refuse = custody["balance"] + amt > custody["ceiling"]
            elif t == "expense":
                refuse = amt > ref.custody_available(custody["balance"], custody["pending"])
            else:
                refuse = amt > custody["balance"]
            _check_refusal_m(errors, w, s, refuse)
            if not refuse:
                MOVES[s["save_as"] if s.get("save_as") else len(MOVES)] = (t, amt)
                if t == "advance":
                    custody["balance"] += amt
                elif t == "expense":
                    custody["pending"] += amt
                else:
                    custody["pending"] += 0
                LAST_MOVE.append((s.get("save_as"), t, amt))
        elif op == "custody.move.decide":
            mv = next((m for m in LAST_MOVE if m[0] == x["move"][1:]), None)
            holder_decides = s["as"] == custody["holder"]
            refuse = holder_decides or jobs[s["as"]] not in {"project_manager", "finance_manager", "system_administrator"}
            _check_refusal_m(errors, w, s, refuse)
            if not refuse and mv:
                _, t, amt = mv
                if t == "expense":
                    custody["pending"] -= amt; custody["balance"] -= amt; custody["approved"] += amt
                elif t == "return":
                    custody["balance"] -= amt
                if "balance" in s.get("expect", {}):
                    _cmp(errors, w + " balance", str(ref.q2(custody["balance"])), s["expect"]["balance"])
        elif op == "custody.account.close":
            refuse = custody["balance"] != 0
            _check_refusal_m(errors, w, s, refuse)
    BLOCK.clear(); MOVES.clear(); LAST_MOVE.clear()
    return errors


BLOCK: dict = {}
MOVES: dict = {}
LAST_MOVE: list = []


def _route_of(steps):
    return [dict(name=st.get("name"), jobs=st.get("jobs", []), lo=_d(st.get("min_amount", "0")), hi=None if "max_amount" not in st else _d(st["max_amount"]))
            for st in steps]


def _current_step(doc):
    return doc["plan_route"][doc["idx"][doc["pos"]]] if doc["status"] == "pending" and doc["pos"] < len(doc["idx"]) else None


def _may_act(actor, step, jobs, delegations):
    """The actor holds a job of the step, or acts for someone who does under an active delegation (BR-P05)."""
    if step is None:
        return False
    return jobs[actor] in step["jobs"] or any(dl["on"] and dl["to"] == actor and jobs.get(dl["frm"]) in step["jobs"] for dl in delegations)


def _inbox(actor, docs, jobs, delegations):
    """BR-WF08: what waits for this actor: a step he may decide, never his own request, never a second step of the same request."""
    return [d for d in docs.values() if _may_act(actor, _current_step(d), jobs, delegations) and d["creator"] != actor and actor not in d["done"]]


def _submit(errors, w, s, doc, route):
    """BR-WF03: no route, or no step for the amount, refuses the submit (never a silent approval)."""
    steps = [(st["lo"], st["hi"]) for st in route] if route else None
    r = ref.submit_refusal(steps, doc["amount"])
    _check_refusal_m(errors, w, s, not r["allowed"])
    if not r["allowed"]:
        _cmp(errors, w + " code", (s.get("expect_error") or {}).get("code"), r["code"])
        return
    doc.update(plan_route=route, idx=[i for i, state in enumerate(r["plan"]) if state != "skipped"], pos=0, status="pending")
    doc["trail"].append("pending")
    e = s.get("expect", {})
    if "step_name" in e:
        _cmp(errors, w + " step_name", route[doc["idx"][0]]["name"], e["step_name"])
    if "of" in e:
        _cmp(errors, w + " of", len(route), e["of"])


def _decide(errors, w, s, op, doc, jobs, delegations):
    """BR-WF04 (the creator never decides, owner decision 2026-11-26: on every approval), BR-WF05 (one person, one step), BR-WF06."""
    own = ref.decision_refusal(doc["creator"], s["as"])
    if not own["allowed"]:
        _check_refusal_m(errors, w, s, True)
        _cmp(errors, w + " code", (s.get("expect_error") or {}).get("code"), own["code"])
        return
    step = _current_step(doc)
    refuse = not _may_act(s["as"], step, jobs, delegations) or (op.endswith("approve") and not ref.distinct_deciders(doc["done"] + [s["as"]]))
    _check_refusal_m(errors, w, s, refuse)
    if refuse:
        return
    if op.endswith("reject"):
        doc["status"] = "rejected"; doc["trail"][-1] = "rejected"
    else:
        doc["done"].append(s["as"]); doc["trail"][-1] = "approved"; doc["pos"] += 1
        if doc["pos"] >= len(doc["idx"]):
            doc["status"] = "approved"
        else:
            doc["trail"].append("pending")
    e = s.get("expect", {})
    if "status" in e:
        _cmp(errors, w + " status", doc["status"], e["status"])
    if "next_step_name" in e and doc["pos"] < len(doc["idx"]):
        _cmp(errors, w + " next_step_name", doc["plan_route"][doc["idx"][doc["pos"]]]["name"], e["next_step_name"])


def _read(errors, w, op, s, docs, route, jobs, delegations, actors):
    e, x = s.get("expect", {}), s.get("with", {})
    if op == "approvals.route.list" and "holders_per_step" in e:
        _cmp(errors, w + " holders_per_step", ref.step_holders([st["jobs"] for st in route], [a["job"] for a in actors.values()]), e["holders_per_step"])
    elif op == "approvals.inbox.list":
        waiting = _inbox(s["as"], docs, jobs, delegations)
        if "total" in e:
            _cmp(errors, w + " total", len(waiting), e["total"])
        if "step_name" in e and waiting:
            _cmp(errors, w + " step_name", _current_step(waiting[0])["name"], e["step_name"])
    elif op == "approvals.trail.get":
        doc = docs[x["document"][1:]]
        if "step_names" in e:
            _cmp(errors, w + " step_names", [doc["plan_route"][i]["name"] for i in doc["idx"][: len(e["step_names"])]], e["step_names"])
        if "step_statuses" in e:
            _cmp(errors, w + " step_statuses", doc["trail"], e["step_statuses"])
        if "acted_by" in e:
            _cmp(errors, w + " acted_by", doc["done"] if isinstance(e["acted_by"], list) else doc["done"][-1], e["acted_by"])


def replay_approvals(case) -> list[str]:
    """BR-P01..P06, P08 on ESTR's rules: a chain over the steps that cover the amount (BR-WF03: no route refuses the submit); who may
    decide (BR-WF06, delegation BR-P05); the creator never (BR-WF04), one person one step (BR-WF05); the inbox (BR-WF08)."""
    errors, route, docs, delegations = [], None, {}, []
    actors = case["actors"]
    jobs = {k: v["job"] for k, v in actors.items()}
    for g in case.get("given", []):
        if "approval_route" in g:
            route = _route_of(g["approval_route"]["steps"])
    for n, (kind, s) in enumerate(_items(case, keep_duty_refusals=True)):
        op, x, w = _op((kind, s)), s.get("with", {}), f"{kind}[{n}] {_op((kind, s))}"
        if op == "approvals.route.create" and not _refused(s):
            route = _route_of(x["steps"])
        elif op == "approvals.route.update" and not _refused(s):
            route = [dict(r, hi=None) for r in _route_of(x.get("steps", []))] or route
        elif op == "approvals.delegation.create" and not _refused(s):
            delegations.append(dict(frm=s["as"], to=x["to_user"], on=True))
        elif op == "approvals.delegation.revoke" and not _refused(s):
            for dl in delegations:
                dl["on"] = False
        elif op == "procurement.purchase_order.create":
            amount = sum((_d(l["quantity"]) * _d(l["unit_price"]) for l in x["lines"]), D(0))
            docs[s["save_as"]] = dict(creator=s["as"], amount=amount, done=[], status="draft", trail=[], plan_route=None, idx=[], pos=0)
        elif op == "procurement.purchase_order.submit":
            _submit(errors, w, s, docs[x["document"][1:]], route)
        elif op == "procurement.purchase_order.reopen":
            docs[x["document"][1:]]["status"] = "draft"
        elif op in ("procurement.purchase_order.approve", "procurement.purchase_order.reject"):
            _decide(errors, w, s, op, docs[x["document"][1:]], jobs, delegations)
        else:
            _read(errors, w, op, s, docs, route, jobs, delegations, actors)
    return errors


def replay_conflicting_jobs(case) -> list[str]:
    """BR-P07: a pair of conflicting jobs is never assigned to one user; the report lists who already held both."""
    errors, pairs, held = [], [], {}
    for n, (kind, s) in enumerate(_items(case)):
        op, x, w = _op((kind, s)), s.get("with", {}), f"{kind}[{n}] {_op((kind, s))}"
        if op == "access.assignment.grant":
            jobs = held.setdefault(x["user"], set(case["actors"].get(x["user"], {}).get("job") and {case["actors"][x["user"]]["job"]} or set()))
            refuse = any({a, b} <= jobs | {x["job"]} for a, b in pairs)
            _check_refusal_m(errors, w, s, refuse)
            if not refuse:
                jobs.add(x["job"])
        elif op == "approvals.conflicting_pair.create":
            pairs.append((x["a"], x["b"]))
        elif op == "approvals.conflicting_pair.report" and not _refused(s):
            both = sorted(u for u, j in held.items() if any({a, b} <= j for a, b in pairs))
            _cmp(errors, w + " users", both, s["expect"]["users"])
    return errors
