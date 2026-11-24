"""Recompute every golden case that has a reference formula and compare with its `expect`.

Slice 0.4 (delivery-plan §4): golden cases must have an independent reference.
Exit code 0 only if every comparable case matches exactly (amounts compared as text).
Cases with status needs_example are listed as pending, never counted as passing.
Usage: python3 tools/reference-calcs/verify_golden.py
"""
from __future__ import annotations
import pathlib, sys
from decimal import Decimal as D
import yaml  # PyYAML, dev-only dependency of this tool

HERE = pathlib.Path(__file__).resolve().parent
sys.path.insert(0, str(HERE))
import estr_ref as R  # noqa: E402

ROOT = HERE.parent.parent
GOLDEN = ROOT / "golden"


def given(case: dict) -> dict:
    out: dict = {}
    for item in case.get("given", []):
        out.update(item)
    return out


def text(v) -> str:
    return str(v)


def check_cpm(case):
    g = given(case)
    links = [(l["pred"], l["succ"], l["type"], int(l["lag"])) for l in g["links"]]
    pd, res = R.cpm({k: int(v) for k, v in g["activities"].items()}, links)
    exp = case["then"][0]["expect"]
    got = {"project_duration": pd, "critical_path": [a for a in g["activities"] if res[a]["TF"] == 0]}
    for a in g["activities"]:
        got[a] = {k: res[a][k] for k in ("ES", "EF", "LS", "LF", "TF", "FF")}
    return exp, got


def check_evm(case):
    g = given(case)
    pvs = [D(x) for x in g["planned_value_cumulative_by_month"]]
    m = int(g["status_date_month"])
    pv, ev, ac = pvs[m], D(g["earned_value"]), D(g["actual_cost"])
    e = R.evm(D(g["control_account"]["bac"]), pv, ev, ac)
    es = R.earned_schedule(pvs, ev, m)
    got = {"pv": text(pv), "cv": text(e["CV"]), "sv": text(e["SV"]), "cpi": text(e["CPI"]), "spi": text(e["SPI"]),
           "etc": text(e["ETC"]), "eac": text(e["EAC"]), "vac": text(e["VAC"]), "tcpi": text(e["TCPI"]),
           "earned_schedule": text(es["ES"]), "spi_t": text(es["SPIt"])}
    return case["then"][0]["expect"], got


def check_certificate(case):
    g = given(case)
    c, adv = g["contract"], g["advance_payment"]
    w = case["when"][0]["with"]
    r = R.certificate(D(c["value"]), D(w["executed_cumulative"]), D(w["approved_materials_on_site"]), D(c["retention_rate"]),
                      D(c["retention_cap_of_contract"]), D(adv["amount"]), D(adv["recovery_rate"]),
                      D(adv["recovery_starts_at_executed_of_contract"]), D(g["previous_certificates_net_cumulative"]),
                      D(w["penalties_cumulative"]))
    got = {"gross": text(r["gross"]), "retention_cumulative": text(r["retention"]),
           "advance_recovery_cumulative": text(r["advance_recovery"]), "net_cumulative": text(r["net_cumulative"]),
           "this_certificate": text(r["this_certificate"])}
    return case["then"][0]["expect"], got


def check_hourly(case):
    g = given(case)
    e, p, o = g["equipment"], g["policy"], g["operating"]
    r = R.hourly_rate(D(e["purchase_price"]), D(e["salvage_value"]), D(e["life_hours"]), D(e["annual_hours"]), D(p["iit_rate"]),
                      D(o["fuel_litres_per_hour"]), D(p["fuel_price_per_litre"]), D(p["lube_share_of_fuel"]),
                      D(o["repairs_per_hour"]), D(o["tyres_per_hour"]), D(o["operator_per_hour"]))
    got = {"depreciation_per_hour": text(r["depreciation"]), "iit_per_hour": text(r["iit"]), "ownership_per_hour": text(r["ownership"]),
           "fuel_per_hour": text(r["fuel"]), "lube_per_hour": text(r["lube"]), "operating_per_hour": text(r["operating"]),
           "total_per_hour": text(r["total"])}
    return case["then"][0]["expect"], got


CHECKS = {"BR-SCH01": check_cpm, "BR-EVM01": check_evm, "BR-CRT01": check_certificate, "BR-EQR01": check_hourly}


def main() -> int:
    passed, failed, pending = [], [], []
    for path in sorted(GOLDEN.rglob("*.case.yaml")):
        case = yaml.safe_load(path.read_text(encoding="utf-8"))
        cid, status = case.get("id"), case.get("status")
        rel = path.relative_to(ROOT)
        if status == "needs_example":
            pending.append(f"{cid} ({rel}): needs_example")
            continue
        fn = CHECKS.get(cid)
        if fn is None:
            pending.append(f"{cid} ({rel}): no reference formula (status {status})")
            continue
        exp, got = fn(case)
        diffs = [f"{k}: expected {exp[k]!r} got {got.get(k)!r}" for k in exp if (got.get(k) if isinstance(exp[k], (list, dict, int)) else text(got.get(k))) != exp[k]]
        (failed if diffs else passed).append(f"{cid} ({rel})" + (": " + "; ".join(diffs) if diffs else ""))
    for p in passed:
        print("MATCH  ", p)
    for f in failed:
        print("DIFFER ", f)
    for p in pending:
        print("PENDING", p)
    print(f"reference check: {len(passed)} match, {len(failed)} differ, {len(pending)} pending")
    return 1 if failed or not passed else 0


if __name__ == "__main__":
    sys.exit(main())
