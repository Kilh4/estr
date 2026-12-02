"""Recompute every golden case that has an independent reference and compare with its `expect`.

Usage:  python tools/reference-calcs/verify_cases.py [golden_dir]
Exit code 0 only when every computed case matches, every case file is schema-valid, and at least one case matched
(zero matches exits 1, so an empty or all-pending golden set cannot look green).
This is a check of the golden files themselves, not of the product (the product is checked
by tests/Estr.GoldenTests through the real API).
"""
from __future__ import annotations

import json
import sys
from decimal import Decimal as D
from pathlib import Path

import yaml
from jsonschema import Draft202012Validator

import estr_ref as ref
import verify_recorded as rec

ROOT = Path(__file__).resolve().parents[2]


def _given(case: dict) -> dict:
    merged: dict = {}
    for entry in case.get("given", []):
        merged.update(entry)
    return merged


def _expect(case: dict) -> dict:
    return case["then"][0]["expect"]


def check_cpm(case: dict) -> list[str]:
    g = _given(case)
    links = [(l["pred"], l["succ"], l["type"], l["lag"]) for l in g["links"]]
    pd, res = ref.cpm(g["activities"], links)
    exp = _expect(case)
    errors = []
    if pd != exp["project_duration"]:
        errors.append(f"project_duration: computed {pd}, case {exp['project_duration']}")
    critical = [a for a, v in res.items() if v["TF"] == 0]
    if critical != exp["critical_path"]:
        errors.append(f"critical_path: computed {critical}, case {exp['critical_path']}")
    for act, values in res.items():
        if values != exp[act]:
            errors.append(f"{act}: computed {values}, case {exp[act]}")
    # the refusal: adding F -> A must be detected as a cycle
    for refusal in case.get("refusals", []):
        w = refusal["with"]
        try:
            ref.cpm(g["activities"], links + [(w["pred"], w["succ"], w["type"], w["lag"])])
            errors.append("refusal: cycle was not detected by the reference calculator")
        except ValueError:
            pass
    return errors


def check_evm(case: dict) -> list[str]:
    g = _given(case)
    pvs = [D(x) for x in g["planned_value_cumulative_by_month"]]
    month = g["status_date_month"]
    bac, ev, ac = D(g["control_account"]["bac"]), D(g["earned_value"]), D(g["actual_cost"])
    pv = pvs[month]
    r = ref.evm(bac, pv, ev, ac)
    es = ref.earned_schedule(pvs, ev, month)
    computed = {
        "pv": f"{pv:.2f}", "cv": str(r["CV"]), "sv": str(r["SV"]), "cpi": str(r["CPI"]),
        "spi": str(r["SPI"]), "etc": str(r["ETC"]), "eac": str(r["EAC"]), "vac": str(r["VAC"]),
        "tcpi": str(r["TCPI"]), "earned_schedule": str(es["ES"]), "spi_t": str(es["SPIt"]),
    }
    return _diff(computed, _expect(case))


def check_certificate(case: dict) -> list[str]:
    g = _given(case)
    c, adv, w = g["contract"], g["advance_payment"], case["when"][0]["with"]
    r = ref.certificate(
        D(c["value"]), D(w["executed_cumulative"]), D(w["approved_materials_on_site"]),
        D(c["retention_rate"]), D(c["retention_cap_of_contract"]), D(adv["amount"]),
        D(adv["recovery_rate"]), D(adv["recovery_starts_at_executed_of_contract"]),
        D(g["previous_certificates_net_cumulative"]), D(w["penalties_cumulative"]),
    )
    computed = {
        "gross": str(r["gross"]), "retention_cumulative": str(r["retention"]),
        "advance_recovery_cumulative": str(r["advance_recovery"]),
        "net_cumulative": str(r["net_cumulative"]), "this_certificate": str(r["this_certificate"]),
    }
    return _diff(computed, _expect(case))


def check_hourly_rate(case: dict) -> list[str]:
    g = _given(case)
    e, p, o = g["equipment"], g["policy"], g["operating"]
    r = ref.hourly_rate(
        D(e["purchase_price"]), D(e["salvage_value"]), D(e["life_hours"]), D(e["annual_hours"]),
        D(p["iit_rate"]), D(o["fuel_litres_per_hour"]), D(p["fuel_price_per_litre"]),
        D(p["lube_share_of_fuel"]), D(o["repairs_per_hour"]), D(o["tyres_per_hour"]),
        D(o["operator_per_hour"]),
    )
    computed = {
        "depreciation_per_hour": str(r["depreciation"]), "iit_per_hour": str(r["iit"]),
        "ownership_per_hour": str(r["ownership"]), "fuel_per_hour": str(r["fuel"]),
        "lube_per_hour": str(r["lube"]), "operating_per_hour": str(r["operating"]),
        "total_per_hour": str(r["total"]),
    }
    return _diff(computed, _expect(case))


def _saved(case: dict) -> dict:
    """save_as name -> the `with` of the step that created it."""
    return {step["save_as"]: step["with"] for step in case["when"] if "save_as" in step}


def _check_refusals(case: dict, refusal_of) -> list[str]:
    errors = []
    for r in case.get("refusals", []):
        w = r["with"]
        value = w.get("amount") or w.get("quantity") or w.get("unit_price")
        code = refusal_of(w)
        if code != r["expect_error"]["code"]:
            errors.append(f"refusal {value}: computed {code}, case {r['expect_error']['code']}")
    return errors


def check_money(case: dict) -> list[str]:
    saved, errors = _saved(case), []
    for c in case["then"]:
        amount = saved[c["with"]["money"].lstrip("$")]["amount"]
        errors += _diff({"amount": amount, "wire_text_after_rounding": str(ref.q2(D(amount)))}, c["expect"])
        if ref.money_refusal(amount) is not None:
            errors.append(f"{amount}: given as accepted but the reference refuses it")
    return errors + _check_refusals(case, lambda w: ref.money_refusal(w["amount"]))


def check_quantity(case: dict) -> list[str]:
    saved, errors = _saved(case), []
    for c in case["then"]:
        q = saved[c["with"]["quantity"].lstrip("$")]["quantity"]
        errors += _diff({"quantity": q}, c["expect"])
        if ref.quantity_refusal(q) is not None:
            errors.append(f"{q}: given as accepted but the reference refuses it")
    return errors + _check_refusals(case, lambda w: ref.quantity_refusal(w["quantity"]))


def check_unit_price(case: dict) -> list[str]:
    saved, errors = _saved(case), []
    for c in case["then"]:
        w = saved[c["with"]["line"].lstrip("$")]
        if ref.unit_price_refusal(w["unit_price"]) is not None:
            errors.append(f"{w['unit_price']}: given as accepted but the reference refuses it")
        errors += _diff({"line_total": str(ref.line_total(D(w["quantity"]), D(w["unit_price"])))}, c["expect"])
    return errors + _check_refusals(case, lambda w: ref.unit_price_refusal(w["unit_price"]))


def check_line_total(case: dict) -> list[str]:
    saved, errors = _saved(case), []
    for c in case["then"]:
        lines = saved[c["with"]["document"].lstrip("$")]["lines"]
        totals = [ref.line_total(D(x["quantity"]), D(x["unit_price"])) for x in lines]
        computed = {"line_totals": [str(t) for t in totals], "header_total": str(ref.header_total(totals))}
        errors += _diff(computed, c["expect"])
    return errors


def check_amountless_routing(case: dict) -> list[str]:
    """BR-WF17: step selection by amount (zero = all steps) and the approved amount of a full approval."""
    g = _given(case)
    steps = [(D(x["min"]), None if x.get("max") is None else D(x["max"])) for x in g["route"]["steps"]]
    saved, errors = _saved(case), []
    for c in case["then"]:
        amount = D(saved[c["with"]["request"].lstrip("$")]["amount"])
        computed = {"plan_at_submission": ref.step_selection(steps, amount)}
        if "approved_amount_after_full_approval" in c["expect"]:
            computed["approved_amount_after_full_approval"] = str(ref.full_approval_amount(amount))
        errors += _diff(computed, c["expect"])
    for r in case.get("refusals", []):
        try:
            ref.step_selection(steps, D(r["with"]["amount"]))
            errors.append(f"refusal {r['with']['amount']}: the reference accepted it")
        except ValueError as e:
            if str(e) != r["expect_error"]["code"].split(".")[-1]:
                errors.append(f"refusal {r['with']['amount']}: computed {e}, case {r['expect_error']['code']}")
    return errors


def check_money_column(case: dict) -> list[str]:
    """BR-MNY05: what a money_amount column of a currency accepts (read back at currency scale) and refuses (never rounds)."""
    saved, errors = _saved(case), []
    for c in case["then"]:
        w = saved[c["with"]["amount"].lstrip("$")]
        if ref.money_column_refusal(w["amount"], w["currency"]) is not None:
            errors.append(f"{w['amount']} {w['currency']}: given as accepted but the reference refuses it")
        else:
            errors += _diff({"amount": ref.money_column_stored(w["amount"], w["currency"])}, c["expect"])
    for r in case.get("refusals", []):
        code = ref.money_column_refusal(r["with"]["amount"], r["with"]["currency"])
        if code != r["expect_error"].get("code") or r["expect_error"].get("status") != 422:
            errors.append(f"refusal {r['with']['amount']!r} {r['with']['currency']}: computed {code}, case {r['expect_error']}")
    return errors


def _diff(computed: dict, expected: dict) -> list[str]:
    errors = [f"{k}: computed {computed.get(k)}, case {v}" for k, v in expected.items() if computed.get(k) != v]
    errors += [f"{k}: computed but missing from case" for k in computed if k not in expected]
    return errors


# ---------- Owner requirements, chapters 1, 2, 4, 6 (P0-10a). Inputs come from the case's given and steps; the rule from estr_ref.py ----------
def check_req_org(case: dict) -> list[str]:
    g, saved, errors = _given(case), _saved(case), []
    limit = D(g["project_manager_limit"])
    for c in case["then"]:
        if c["query"] == "project_control.project.list":
            errors += _diff({"visible": ref.visible_projects(g["tree"], c["with"]["unit"])}, c["expect"])
        else:
            amount = D(saved[c["with"]["request"].lstrip("$")]["amount"])
            errors += _diff({"decided_by": ref.deciding_level(amount, limit)}, c["expect"])
    return errors


def check_req_cost_plan(case: dict) -> list[str]:
    line, step = _given(case)["cost_plan_line"], case["when"][0]["with"]
    computed = ref.cost_plan_position(D(line["estimate"]), D(line["committed"]), D(line["actual"]), D(step["amount"]))
    return _diff(computed, case["then"][0]["expect"])


def check_req_downtime(case: dict) -> list[str]:
    record = next(s["with"] for s in case["when"] if s["do"] == "fleet.downtime.record")
    decision = next(s["with"] for s in case["when"] if s["do"] == "fleet.downtime.decide")
    errors = [] if record["reason"] in _given(case)["downtime_reasons"] else [f"reason {record['reason']} is not in the list"]
    computed = ref.downtime_review(record["duration_hours"], record["reason"], decision.get("approved_days"))
    return errors + _diff(computed, case["then"][0]["expect"])


def check_req_drawings(case: dict) -> list[str]:
    saved, payments, errors = _saved(case), [s["with"] for s in case["when"] if s["do"] == "treasury.payment.record"], []
    for c in case["then"]:
        if c["query"] == "treasury.payment.get":
            errors += _diff({"posted_to": ref.drawing_posting(saved[c["with"]["payment"].lstrip("$")]["kind"])}, c["expect"])
        else:
            errors += _diff({"payments": ref.unclassified_spend(payments)}, c["expect"])
    return errors


# ---------- Owner requirements, chapters 7 to 13 and 12-B (P0-10b): recompute each expect from the case's inputs ----------
def _w(case, op):
    return next(s["with"] for s in case["when"] if s["do"] == op)


def check_req_07(case):
    w = _w(case, "workforce.settlement.prepare")
    computed = {**ref.settlement_net(*(D(w[k]) for k in ("entitlements", "leave", "advances", "deductions"))), "project_cost_line": _given(case)["employee"]["project"]}
    return _diff(computed, case["then"][0]["expect"])


def check_req_08(case):
    tree, part = _given(case)["part_tree"]["tree"], _w(case, "maintenance.fault_report.create")["part"]
    return _diff({"part_path": ref.part_path(tree, part), "work_order_created": True}, case["then"][0]["expect"]) + \
        _diff({"status": _given(case)["equipment"]["status"], "history_kept": True}, case["then"][1]["expect"])


def check_req_09(case):
    opts, errors = _given(case)["choice_list"]["options"], []
    for step in case["when"]:
        w = {k: v for k, v in step["with"].items() if k not in ("unit", "reason", "free_text")}
        problems = ref.choice_valid(opts, step["with"].get("reason"), w)
        if "expect_error" in step and step["expect_error"]["code"] != "choices." + problems[0].replace(":", "."):
            errors.append(f"refusal {step['expect_error']['code']} vs reference {problems}")
    ok = next(s["with"] for s in case["when"] if s.get("save_as") == "ok")
    return errors + _diff({"reason": ok["reason"], "problems": ref.choice_valid(opts, ok["reason"], {"photo": ok.get("photo")})}, case["then"][0]["expect"])


def check_req_10(case):
    # Every deciding action must be attempted by the assistant and refused (a missing attempt is a gap, not a pass).
    deciding = {"workflow.request.approve", "treasury.payment.record", "close.month.close"}
    tried = {s["do"]: s for s in case["when"] if s["as"] == "assistant" and s["do"] in deciding}
    errors = [f"{op}: the assistant's attempt is missing" for op in sorted(deciding - tried.keys())]
    errors += [f"{op} must be refused" for op, s in tried.items() if "expect_error" not in s]
    return errors + _diff({"may_approve": ref.ai_may("approve"), "may_pay": ref.ai_may("pay"), "may_close_period": ref.ai_may("close_period")}, case["then"][0]["expect"])


def check_req_11(case):
    c, w = _given(case)["rent_out_contract"], _w(case, "fleet.rent_out.close_month")
    if c["per"] != "hour" or w["unit"] != c["unit"]:
        # The meter reading and the minimum are hours: a rate per day or month, or another unit's month, is a different case.
        return [f"rate basis {c['per']} / unit {w['unit']} does not match an hourly meter for {c['unit']}"]
    ours = [k for k, v in c["matrix"].items() if v == "us"]
    computed = ref.rent_out_result(D(c["rate"]), c["per"], D(w["meter_hours"]), D(c["minimum_hours"]), {k: D(v) for k, v in w["costs"].items()}, ours)
    return _diff(computed, case["then"][0]["expect"])


def check_req_12(case):
    vehicle, saved, errors = _given(case)["vehicle"], _saved(case), []
    custody = vehicle["custody"]
    for c in case["then"]:
        v = saved[c["with"]["violation"].lstrip("$")]
        if v["plate"] != vehicle["plate"]:
            errors.append(f"violation {v['number']} is for {v['plate']}, not {vehicle['plate']}")
            continue
        at = v["at"]
        errors += _diff({"holder": ref.holder_at(custody, at), "awaiting_decision": True}, c["expect"])
    return errors


def check_req_12b(case):
    po = _given(case)["client_po"]
    changes = [D(s["with"]["amount"]) for s in case["when"] if s["do"] == "contracting.change_order.approve" and s["with"]["po"] == po["number"]]
    computed = ref.po_position(D(po["original"]), changes, D(po["cost_plan"]), D(po["actual"]), D(po["committed"]))
    return _diff(computed, case["then"][0]["expect"])


def check_req_13(case):
    g = _given(case)
    return _diff({"plates": ref.daily_watch(g["vehicles"], _w(case, "watch.daily.run")["date"], g["monthly_check_limit_days"])}, case["then"][0]["expect"])


# ---------- Owner requirements, chapters 16 to 19 (P0-10c) ----------
def check_req_16(case):
    g = _given(case)
    return _diff(ref.tender_outcome(g["tender"]["lines"], True, None), case["then"][0]["expect"]) + \
        _diff(ref.tender_outcome(g["tender_lost"]["lines"], False, _w(case, "tendering.tender.mark_lost")["reason"]), case["then"][1]["expect"])


def check_req_17(case):
    sc, w = _given(case)["subcontract"], _w(case, "subcontracting.certificate.prepare")
    computed = ref.subcontract_certificate(D(w["gross"]), D(sc["retention_rate"]), D(sc["advance_recovery_rate"]), D(sc["advance_balance"]), D(w["penalty"]))
    return _diff(computed, case["then"][0]["expect"])


def check_req_18(case):
    g, opened = _given(case), [s["as"] for s in case["when"] if s["do"] == "documents.document.open"]
    visible = [d["ref"] for d in g["documents"] if ref.document_visible(g["user_access"], d)]
    return _diff({"visible": visible}, case["then"][0]["expect"]) + _diff({"opened_by": opened}, case["then"][1]["expect"])


def check_req_19(case):
    granter, errors, granted = _given(case)["granter"], [], []
    for s in case["when"]:
        reason = ref.grant_allowed(granter, s["with"])
        got = s.get("expect_error", {}).get("code")
        if (reason and got != f"access.{reason}") or (not reason and got):
            errors.append(f"grant {s['with']}: reference {reason}, case {got}")
        if not reason:
            granted.append(f"{s['with']['permission']}@{s['with']['scope']}")
    return errors + _diff({"granted": granted, "audit_lines": len(case["when"])}, case["then"][0]["expect"])


# ---------- Owner requirements, chapters 20 to 22 (P0-10d) ----------
def check_req_20(case):
    return _diff(ref.surplus_at_close(_w(case, "project_control.project.close")["surplus_decisions"]), case["then"][0]["expect"])


def check_req_21(case):
    g, saved, errors = _given(case), _saved(case), []
    for c in case["then"]:
        basis = saved[c["with"]["allocation"].lstrip("$")]["basis"]
        errors += _diff({"shares": ref.allocate_indirect(D(g["indirect_cost"]["total"]), g[basis])}, c["expect"])
    return errors


def check_req_22(case):
    moves = [s["with"] for s in case["when"] if s["do"] == "site.gate.log"]
    return _diff({"outside": ref.outside_the_gate(moves)}, case["then"][0]["expect"])


CHECKS = {
    "BR-SCH01": check_cpm,
    "BR-EVM01": check_evm,
    "BR-CRT01": check_certificate,
    "BR-EQR01": check_hourly_rate,
    "BR-MNY01": check_money,
    "BR-MNY02": check_quantity,
    "BR-MNY03": check_unit_price,
    "BR-MNY04": check_line_total,
    "BR-MNY05": check_money_column,
    "BR-WF17": check_amountless_routing,
    "BR-REQ-01": check_req_org,
    "BR-REQ-02": check_req_cost_plan,
    "BR-REQ-04": check_req_downtime,
    "BR-REQ-06": check_req_drawings,
    "BR-REQ-07": check_req_07,
    "BR-REQ-08": check_req_08,
    "BR-REQ-09": check_req_09,
    "BR-REQ-10": check_req_10,
    "BR-REQ-11": check_req_11,
    "BR-REQ-12": check_req_12,
    "BR-REQ-12B": check_req_12b,
    "BR-REQ-13": check_req_13,
    "BR-REQ-16": check_req_16,
    "BR-REQ-17": check_req_17,
    "BR-REQ-18": check_req_18,
    "BR-REQ-19": check_req_19,
    "BR-REQ-20": check_req_20,
    "BR-REQ-21": check_req_21,
    "BR-REQ-22": check_req_22,
}


def verify_recorded_case(case: dict, rel, status: str, counts: dict) -> int:
    """A case written by emit-cases.cjs: layer 1 (expectations re-read from the cited trace lines), layer 3 (separation of duties on
    estr_ref.py) and layer 2 (the sequence replayed on estr_ref.py) where the rule has a replay."""
    errors = rec.check_evidence(case) + rec.check_duties(case)
    replay = rec.REFERENCE_CHECKS.get(case["id"])
    if replay:
        errors += replay(case)
    counts["trace_checked"] += 1
    counts["reference_replayed"] += 1 if replay else 0
    layers = "trace+duties+reference" if replay else "trace+duties"
    if errors:
        counts["mismatch"] += 1
        print(f"MISMATCH       {rel} ({case['id']}) [{layers}]")
        for e in errors:
            print(f"    {e}")
        return 1
    if status == "needs_example":
        counts["needs_example"] += 1
        print(f"NEEDS-EXAMPLE  {rel} ({case['id']}) [{layers}] evidence kind={case['evidence']['kind']}: {case['difference']['reason'][:110]}...")
    else:
        counts["match"] += 1
        print(f"MATCH          {rel} ({case['id']}) [{layers}] status={status}")
    return 0


def main() -> int:
    sys.stdout.reconfigure(encoding="utf-8")  # case titles and reasons are Arabic
    golden = Path(sys.argv[1]) if len(sys.argv) > 1 else ROOT / "golden"
    schema = json.loads((golden / "schema" / "case.schema.json").read_text(encoding="utf-8"))
    validator = Draft202012Validator(schema)
    failed = 0
    counts = {"match": 0, "mismatch": 0, "needs_example": 0, "no_reference": 0, "decision": 0, "schema_invalid": 0, "trace_checked": 0, "reference_replayed": 0}
    for path in sorted(golden.rglob("*.case.yaml")):
        case = yaml.safe_load(path.read_text(encoding="utf-8"))
        rel = path.relative_to(golden)
        schema_errors = [f"{'/'.join(map(str, e.path))}: {e.message}" for e in validator.iter_errors(case)]
        if schema_errors:
            counts["schema_invalid"] += 1
            failed += 1
            print(f"SCHEMA-INVALID {rel} ({case.get('id')})")
            for e in schema_errors:
                print(f"    {e}")
            continue
        status = case.get("status", "recorded")
        if case.get("kind") == "decision":
            # A decision-register case (P0-10): no numbers to compute; the schema already required its decisions and their sources.
            counts["decision"] += 1
            open_items = sum(1 for i in case["decision"]["items"] if i["status"] == "open")
            print(f"DECISION       {rel} ({case['id']}, {len(case['decision']['items'])} items, {open_items} open)")
            continue
        if "evidence" in case:
            failed += verify_recorded_case(case, rel, status, counts)
            continue
        check = CHECKS.get(case["id"])
        if status == "needs_example":
            counts["needs_example"] += 1
            print(f"NEEDS-EXAMPLE  {rel} ({case['id']})")
        elif check is None:
            counts["no_reference"] += 1
            print(f"NO-REFERENCE   {rel} ({case['id']}, status={status})")
        else:
            errors = check(case)
            if errors:
                counts["mismatch"] += 1
                failed += 1
                print(f"MISMATCH       {rel} ({case['id']})")
                for e in errors:
                    print(f"    {e}")
            else:
                counts["match"] += 1
                print(f"MATCH          {rel} ({case['id']})")
    print("summary:", json.dumps(counts))
    if counts["match"] == 0:
        # An empty directory, or one where every case is pending or has no reference, must not look green.
        print("FAIL: no golden case matched its independent reference (0 matches); an empty or all-pending set proves nothing", file=sys.stderr)
        return 1
    return 1 if failed else 0


if __name__ == "__main__":
    sys.exit(main())
