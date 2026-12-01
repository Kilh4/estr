"""Layer 3 of the recorded golden cases: ESTR's separation of duties, replayed on estr_ref.py for EVERY case.

Owner decision 2026-11-26 (binding): BR-WF04, no one decides on his own request, not even the system administrator, applies to all
approvals, accounting and procurement included. With BR-WF03 (no route, no approval) this layer checks, in the order of the case:
  * a submit before any route for its document type (given approval_route or an accepted approvals.route.create) is refused exactly
    as estr_ref.submit_refusal answers, and a submit that has a route is not refused for that;
  * a decision on a document by the actor who created it is refused exactly as estr_ref.decision_refusal answers; nobody else is
    refused for that reason;
  * a substitute (actor with substitute_for) has the job and place of the one it stands for and acts only in steps that say so;
  * a declared route is declared for BR-WF03 and names jobs the case's actors hold;
  * a case that differs from legacy for these reasons is new_behaviour and carries the difference block.
"""
from __future__ import annotations

import re

import estr_ref as ref

_DECIDES = re.compile(r"\.(approve|reject)$")
_DOC_KEYS = ("document", "prepaid", "custody", "move")


def decision_doc(step):
    """The saved variable a step decides on (same rule as tools/golden-extractor/emit-duties.cjs decisionDoc), or None."""
    op = step.get("do", "")
    if op.startswith("approvals.") or not (_DECIDES.search(op) or op in ("custody.account.close", "custody.move.decide")):
        return None
    w = step.get("with", {})
    key = next((k for k in _DOC_KEYS if isinstance(w.get(k), str) and w[k].startswith("$")), None)
    return w[key][1:] if key else None


def _expect_refusal(errors, where, step, answer):
    want = {"status": answer["status"], "code": answer["code"]}
    if step.get("expect_error") != want:
        errors.append(f"{where}: estr_ref.py refuses this ({want}); the case says {step.get('expect_error') or 'accepted'}")


def _not_refused_for(errors, where, step, code):
    if (step.get("expect_error") or {}).get("code") == code:
        errors.append(f"{where}: refused with {code}, but estr_ref.py lets this step through")


def _check_routes(case, errors) -> set:
    routes, actor_jobs = set(), {a["job"] for a in case["actors"].values()}
    for n, g in enumerate(case.get("given", [])):
        r = g.get("approval_route")
        if r is None:
            continue
        routes.add(r["document_type"])
        if r.get("declared_for") != "BR-WF03":
            errors.append(f"given[{n}]: a route the recording did not have must say declared_for: BR-WF03")
        if not all(set(st.get("jobs", [])) & actor_jobs for st in r["steps"]):
            errors.append(f"given[{n}]: a step of the declared route has no job any actor holds")
    return routes


def _check_substitutes(case, errors):
    actors = case["actors"]
    for name, a in actors.items():
        stands_for = a.get("substitute_for")
        if stands_for is None:
            continue
        other = actors.get(stands_for)
        if other is None or (other["job"], other["place"]) != (a["job"], a["place"]):
            errors.append(f"actor {name}: a substitute has the job and place of {stands_for}")
        for i, s in enumerate(case["when"]):
            if s["as"] == name and (s.get("substitute") or {}).get("for") != stands_for:
                errors.append(f"when[{i}]: {name} acts without a substitute block for {stands_for}")
    for i, s in enumerate(case["when"]):
        sub = s.get("substitute")
        if sub and (actors.get(s["as"], {}).get("substitute_for") != sub["for"] or sub.get("rule") not in ("BR-WF04", "BR-WF08")):
            errors.append(f"when[{i}]: substitute {sub} does not match actor {s['as']}")


def check_duties(case: dict) -> list[str]:
    errors, creators = [], {}
    routes = _check_routes(case, errors)
    _check_substitutes(case, errors)
    changed = any("substitute_for" in a for a in case["actors"].values()) or any("approval_route" in g for g in case.get("given", []))
    for i, s in enumerate(case["when"]):
        where, op, w = f"when[{i}] {s['do']}", s["do"], s.get("with", {})
        if op.endswith(".submit"):
            if op.split(".")[1] in routes:
                _not_refused_for(errors, where, s, ref.NO_ROUTE["code"])
            else:
                _expect_refusal(errors, where, s, ref.submit_refusal(None, None))
                changed = True
        variable = decision_doc(s)
        if variable in creators:
            answer = ref.decision_refusal(creators[variable], s["as"])
            if answer["allowed"]:
                _not_refused_for(errors, where, s, ref.SELF_APPROVAL["code"])
            else:
                _expect_refusal(errors, where, s, answer)
                changed = True
        if s.get("save_as"):
            creators[s["save_as"]] = s["as"]
        if op == "approvals.route.create" and "expect_error" not in s:
            routes.add(w["document_type"])
    if changed and (case.get("status") != "new_behaviour" or "difference" not in case):
        errors.append("ESTR's separation of duties changes this case (substitute, declared route or refusal): it must be new_behaviour with a difference block")
    return errors
