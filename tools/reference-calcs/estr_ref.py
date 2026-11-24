"""Independent reference calculator for ESTR golden cases (not production code).

Every golden case under golden/<area>/ whose status is new_behaviour was computed
with these functions. A planner or accountant must still check each case by hand
before it is approved. Exact decimals only; no floats for money.
"""
from __future__ import annotations
from decimal import Decimal as D, ROUND_HALF_UP
from collections import defaultdict, deque
import hashlib, base64

# ---------- CPM (integer working days, day 0 = first working day) ----------
def cpm(durations: dict[str, int], links: list[tuple[str, str, str, int]]):
    """links: (pred, succ, type in FS|SS|FF|SF, lag). Returns per activity ES, EF, LS, LF, TF, FF."""
    succs, preds, indeg = defaultdict(list), defaultdict(list), {a: 0 for a in durations}
    for p, s, t, lag in links:
        succs[p].append((s, t, lag)); preds[s].append((p, t, lag)); indeg[s] += 1
    q = deque([a for a, d in indeg.items() if d == 0]); order = []
    while q:
        a = q.popleft(); order.append(a)
        for s, _, _ in succs[a]:
            indeg[s] -= 1
            if indeg[s] == 0: q.append(s)
    if len(order) != len(durations): raise ValueError("network has a cycle")
    ES, EF = {}, {}
    for a in order:
        T = durations[a]; es = 0
        for p, t, lag in preds[a]:
            if t == "FS": es = max(es, EF[p] + lag)
            elif t == "SS": es = max(es, ES[p] + lag)
            elif t == "FF": es = max(es, EF[p] + lag - T)
            elif t == "SF": es = max(es, ES[p] + lag - T)
        ES[a], EF[a] = es, es + T
    PD = max(EF.values()); LS, LF = {}, {}
    for a in reversed(order):
        T = durations[a]; lf = PD
        for s, t, lag in succs[a]:
            if t == "FS": lf = min(lf, LS[s] - lag)
            elif t == "SS": lf = min(lf, LS[s] - lag + T)
            elif t == "FF": lf = min(lf, LF[s] - lag)
            elif t == "SF": lf = min(lf, LF[s] - lag + T)
        LF[a], LS[a] = lf, lf - T
    out = {}
    for a in order:
        slack = [PD - EF[a]] if not succs[a] else []
        for s, t, lag in succs[a]:
            if t == "FS": slack.append(ES[s] - lag - EF[a])
            elif t == "SS": slack.append(ES[s] - lag - ES[a])
            elif t == "FF": slack.append(EF[s] - lag - EF[a])
            elif t == "SF": slack.append(EF[s] - lag - ES[a])
        out[a] = dict(ES=ES[a], EF=EF[a], LS=LS[a], LF=LF[a], TF=LS[a] - ES[a], FF=min(slack))
    return PD, out

# ---------- EVM ----------
def q2(x: D) -> D: return x.quantize(D("0.01"), rounding=ROUND_HALF_UP)
def q4(x: D) -> D: return x.quantize(D("0.0001"), rounding=ROUND_HALF_UP)
def evm(BAC: D, PV: D, EV: D, AC: D):
    CPI, SPI = q4(EV / AC), q4(EV / PV)
    ETC = q2((BAC - EV) / (EV / AC))
    EAC = q2(AC + ETC)
    return dict(CV=q2(EV - AC), SV=q2(EV - PV), CPI=CPI, SPI=SPI, ETC=ETC, EAC=EAC,
                VAC=q2(BAC - EAC), TCPI=q4((BAC - EV) / (BAC - AC)))

def earned_schedule(pv_cumulative: list[D], EV: D, AT: int):
    C = max(i for i, pv in enumerate(pv_cumulative) if pv <= EV)
    I = (EV - pv_cumulative[C]) / (pv_cumulative[C + 1] - pv_cumulative[C])
    ES = C + I
    return dict(C=C, ES=q4(ES), SPIt=q4(ES / AT))

# ---------- Payment certificate (cumulative netting) ----------
def certificate(contract_value, executed_cum, materials_on_site, retention_rate, retention_cap_rate,
                advance, advance_recovery_rate, advance_start_rate, previous_net_cum, penalties_cum):
    gross = executed_cum + materials_on_site
    retention = q2(min(gross * retention_rate, contract_value * retention_cap_rate))
    start = contract_value * advance_start_rate
    recovery = q2(min(max(executed_cum - start, D(0)) * advance_recovery_rate, advance))
    net_cum = gross - retention - recovery - penalties_cum
    return dict(gross=q2(gross), retention=retention, advance_recovery=recovery,
                net_cumulative=q2(net_cum), this_certificate=q2(net_cum - previous_net_cum))

# ---------- Equipment hourly rate ----------
def hourly_rate(P, S, life_hours, annual_hours, iit_rate, fuel_lph, fuel_price, lube_pct_of_fuel,
                repair_per_hour, tyres_per_hour, operator_per_hour):
    dep = (P - S) / life_hours
    iit = ((P + S) / 2 * iit_rate) / annual_hours
    fuel = fuel_lph * fuel_price
    lube = fuel * lube_pct_of_fuel
    own, op = dep + iit, fuel + lube + repair_per_hour + tyres_per_hour + operator_per_hour
    return dict(depreciation=q2(dep), iit=q2(iit), ownership=q2(own), fuel=q2(fuel), lube=q2(lube),
                operating=q2(op), total=q2(own + op))

# ---------- Money kernel (BR-MNY01..04): refuse, never round, an over-precise operand ----------
MONEY_SCALE, QUANTITY_SCALE, UNIT_PRICE_SCALE = 4, 6, 6
MONEY_MAX, QUANTITY_MAX, UNIT_PRICE_MAX = D("999999999999999.9999"), D("999999999999.999999"), D("999999999999.999999")

def fits_scale(x: D, scale: int) -> bool:
    """Exact test, no rounding: x has no more than `scale` decimals (trailing zeros do not count)."""
    return x % (D(1).scaleb(-scale)) == 0

def money_refusal(text: str):
    """None when the amount is a legal Money, else the stable refusal code."""
    x = D(text)
    if not fits_scale(x, MONEY_SCALE): return "money.precision"
    return "money.range" if abs(x) > MONEY_MAX else None

def quantity_refusal(text: str):
    x = D(text)
    if not fits_scale(x, QUANTITY_SCALE): return "quantity.precision"
    return "quantity.range" if abs(x) > QUANTITY_MAX else None

def unit_price_refusal(text: str):
    x = D(text)
    if not fits_scale(x, UNIT_PRICE_SCALE): return "unit_price.precision"
    return "unit_price.range" if abs(x) > UNIT_PRICE_MAX else None

def line_total(quantity: D, unit_price: D) -> D:
    """quantity x unit price, half up (away from zero on ties) to the halala, per line."""
    return q2(quantity * unit_price)

def header_total(lines: list[D]) -> D:
    """The header is the sum of the rounded lines, never the rounding of the unrounded sum."""
    return sum(lines, D("0.00"))

# ---------- Approval workflow (BR-WF03, BR-WF17): which steps of a route a request passes ----------
def step_applies(min_amount: D, max_amount, amount: D) -> bool:
    """BR-WF03: a step applies from its minimum up to its maximum, both included (max None = no upper limit)."""
    return amount >= min_amount and (max_amount is None or amount <= max_amount)

def step_selection(steps: list[tuple[D, "D | None"]], amount: D) -> list[str]:
    """BR-WF17: the plan of a request. An amountless (zero) request passes EVERY step; otherwise steps outside the amount are skipped.
    The first step that applies is pending, the later ones wait. No step applying raises (never an automatic approval)."""
    out, first = [], True
    for lo, hi in steps:
        if not (amount == 0 or step_applies(lo, hi, amount)):
            out.append("skipped")
        else:
            out.append("pending" if first else "waiting")
            first = False
    if first:
        raise ValueError("no_applicable_step")
    return out

def full_approval_amount(requested: D) -> D:
    """BR-WF17: a full approval lets through exactly what was requested, so a zero request is approved at 0.00."""
    return q2(requested)

# ---------- ZATCA first-invoice PIH candidates ----------
def pih_candidates():
    h = hashlib.sha256(b"0")
    return dict(b64_of_bytes=base64.b64encode(h.digest()).decode(),
                b64_of_hex=base64.b64encode(h.hexdigest().encode()).decode(),
                wrong_empty_string=base64.b64encode(hashlib.sha256(b"").digest()).decode())

if __name__ == "__main__":
    import json
    PD, r = cpm({"A": 3, "B": 5, "C": 4, "D": 6, "E": 2, "F": 3},
                [("A","B","FS",0),("A","C","SS",1),("B","D","FS",2),("C","D","FF",1),
                 ("C","E","FS",-1),("D","F","FS",0),("E","F","FS",0)])
    print("PD", PD); print(json.dumps(r, indent=1))
    print(evm(D("1000000.00"), D("400000.00"), D("360000.00"), D("390000.00")))
    print(earned_schedule([D(x) for x in ("0","100000","250000","400000","600000","800000","1000000")], D("360000.00"), 3))
    print(certificate(D("5000000.00"), D("1800000.00"), D("120000.00"), D("0.10"), D("0.05"),
                      D("500000.00"), D("0.10"), D("0.00"), D("1250000.00"), D("0.00")))
    print(hourly_rate(D("650000"), D("130000"), D("12000"), D("2000"), D("0.12"), D("18"),
                      D("1.66"), D("0.10"), D("35"), D("8"), D("25")))
    print(pih_candidates())
