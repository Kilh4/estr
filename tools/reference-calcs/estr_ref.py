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

# BR-MNY05 (docs/business-rules/money.md, owner-approved 2026-11-27): a stored amount is refused, never rounded. Written from the
# rule text: text that is not "sign, English digits, point" (NaN, Infinity, exponent, spaces) is money.format; more than 15 integer
# digits money.range; a fifth decimal money.precision (the money_amount domain); a currency the system does not work in
# currency.unsupported; more decimals than the currency has money.not_rounded (amount_at_currency_scale).
CURRENCY_SCALE = {"SAR": 2}
_PLAIN_DECIMAL = __import__("re").compile(r"-?[0-9]+(\.[0-9]+)?")


def money_column_refusal(text: str, currency: str):
    """None when the amount may be stored in a money_amount column of that currency, else the stable refusal code."""
    if not isinstance(text, str) or not _PLAIN_DECIMAL.fullmatch(text):
        return "money.format"
    x = D(text)
    if len(str(abs(x).to_integral_value(rounding="ROUND_DOWN"))) > 15:
        return "money.range"
    if not fits_scale(x, MONEY_SCALE):
        return "money.precision"
    if currency not in CURRENCY_SCALE:
        return "currency.unsupported"
    return None if fits_scale(x, CURRENCY_SCALE[currency]) else "money.not_rounded"


def money_column_stored(text: str, currency: str) -> str:
    """What an accepted amount reads back as: the value at its currency's scale (nothing is rounded: it already fits)."""
    return str(D(text).quantize(D(1).scaleb(-CURRENCY_SCALE[currency])))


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

# ---------- Approval chains, legacy equivalence (BR-P01..P08 onto BR-WF03/WF04/WF05) ----------
def self_decision_allowed(created_by: str, decided_by: str) -> bool:
    """BR-WF04 (constitution 6): nobody decides his own request, whatever role he holds, the administrator included."""
    return created_by != decided_by

def distinct_deciders(deciders: list[str]) -> bool:
    """BR-WF05: one person does not decide two steps of the same request."""
    return len(set(deciders)) == len(deciders)

def applicable_steps(steps: list[tuple[D, "D | None"]], amount: D) -> list[bool]:
    """Which steps of a route cover a non-zero amount (BR-WF03). The zero case is BR-WF17 (step_selection)."""
    return [step_applies(lo, hi, amount) for lo, hi in steps]

# ---------- Ledger arithmetic (BR-AC01..AC05, BR-GL03): statements from posted lines ----------
# Each line is (date "YYYY-MM-DD", account code, debit D, credit D). The class is the first digit of the account code
# (1 asset, 2 liability, 3 equity, 4 revenue, 5 direct cost, 6 expense), as legacy accounts.cjs does by default.
def _net(lines, prefix, side, lo=None, hi=None):
    s = D(0)
    for date, acct, dr, cr in lines:
        if acct.startswith(prefix) and (lo is None or date >= lo) and (hi is None or date <= hi):
            s += (dr - cr) if side == "debit" else (cr - dr)
    return s

def income_statement(lines, lo, hi):
    rev, cost, exp = _net(lines, "4", "credit", lo, hi), _net(lines, "5", "debit", lo, hi), _net(lines, "6", "debit", lo, hi)
    return dict(revenue=q2(rev), cost=q2(cost), gross=q2(rev - cost), expense=q2(exp), net=q2(rev - cost - exp))

def balance_sheet(lines, as_of, closed_years=()):
    """Assets = liabilities + equity + the profit of periods not yet closed to retained earnings."""
    a, l, e = _net(lines, "1", "debit", None, as_of), _net(lines, "2", "credit", None, as_of), _net(lines, "3", "credit", None, as_of)
    profit = _net(lines, "4", "credit", None, as_of) - _net(lines, "5", "debit", None, as_of) - _net(lines, "6", "debit", None, as_of)
    return dict(assets=q2(a), liabilities=q2(l), equity=q2(e), current_profit=q2(profit), liabilities_and_equity=q2(l + e + profit), balanced=(a == l + e + profit))

def year_end_entry(lines, year, retained="3103"):
    """Closes revenue, cost and expense balances of the year to retained earnings. Returns the closing lines and the net profit."""
    lo, hi, out = f"{year}-01-01", f"{year}-12-31", []
    accts = sorted({acct for _, acct, _, _ in lines if acct[0] in "456"})
    for acct in accts:
        bal = _net(lines, acct, "debit", lo, hi)  # debit minus credit
        if bal > 0: out.append((hi, acct, D(0), bal))
        elif bal < 0: out.append((hi, acct, -bal, D(0)))
    net = sum(((dr - cr) for _, _, dr, cr in out), D(0))  # the closing lines zero each balance, so their net debit is the profit
    out.append((hi, retained, D(0) if net > 0 else -net, net if net > 0 else D(0)))
    return out, q2(net)

def vat_summary(lines, lo, hi, output="2103", inp="1106"):
    o, i = _net(lines, output, "credit", lo, hi), _net(lines, inp, "debit", lo, hi)
    net = o - i
    return dict(output=q2(o), input=q2(i), net=q2(net), position="payable" if net > 0 else "refundable")

# ---------- Prepaid expense by days, instalments, commitments (BR-GL04, BR-GL05) ----------
# Written from the rule text alone (docs/business-rules/ledger-controls.md BR-GL04: "posted as an asset, then recognised monthly
# by days (36,500 for a year -> January 3,100, February 2,800); payment plan by periodicity"). Not from legacy gl.cjs: the legacy
# code rounds each month and gives the rest to the last one, and counts months as round(days / 30.4). This reference spreads an
# amount by CUMULATIVE rounding (each share is the rounded running total minus the rounded running total before it, so the shares
# always add up to the amount and no share carries all the rounding) and counts CALENDAR months. On the recorded example both
# give the same numbers; where they would not, verify_cases.py fails and the case goes to the accountant (BR-GL04 notes).
from calendar import monthrange as _monthrange
from datetime import date as _date


def _day(text: str) -> _date:
    return _date.fromisoformat(text)


def _calendar_windows(first: _date, last: _date):
    """(window start, window end) of every calendar month the period touches, clipped to the period."""
    year, month, out = first.year, first.month, []
    while (year, month) <= (last.year, last.month):
        start = max(first, _date(year, month, 1))
        end = min(last, _date(year, month, _monthrange(year, month)[1]))
        out.append((start, end))
        year, month = (year + 1, 1) if month == 12 else (year, month + 1)
    return out


def allocate_cumulatively(total: D, weights: list[int]) -> list[D]:
    """Split total in proportion to integer weights; share i = q2(total x running weight / all) - the same for i - 1."""
    whole, running, before, shares = sum(weights), 0, D("0.00"), []
    for w in weights:
        running += w
        upto = q2(total * running / whole)
        shares.append(upto - before)
        before = upto
    return shares


def recognition_by_days(total: D, first_day: str, last_day: str):
    """BR-GL04: the expense of each calendar month is the amount in proportion to the days of the month inside the period."""
    windows = _calendar_windows(_day(first_day), _day(last_day))
    days = [(end - start).days + 1 for start, end in windows]
    return [dict(period=start.isoformat()[:7], ends=end.isoformat(), days=n, amount=share)
            for (start, end), n, share in zip(windows, days, allocate_cumulatively(total, days))]


def recognised_by(plan, on: str) -> D:
    """What is recognised once every month that ends on or before `on` is posted."""
    return q2(sum((m["amount"] for m in plan if m["ends"] <= on), D(0)))


def calendar_months(first_day: str, last_day: str) -> int:
    """How many calendar months the period touches (2026-01-01 .. 2026-12-31 is 12)."""
    return len(_calendar_windows(_day(first_day), _day(last_day)))


def payment_plan(total: D, first_day: str, last_day: str, months_per_payment: int) -> list[D]:
    """BR-GL04 payment plan by periodicity: one payment per `months_per_payment` calendar months, the last one covering what is left;
    each payment is the amount in proportion to the months it covers. (Legacy counts months as round(days / 30.4): accountant question.)"""
    months = calendar_months(first_day, last_day)
    covered = [min(months_per_payment, months - start) for start in range(0, months, months_per_payment)]
    return allocate_cumulatively(total, covered)

def commitment_total(count: int, instalment: D) -> D: return q2(count * instalment)
def payment_allowed(instalment: D, paid_before: D, pay: D) -> bool: return paid_before + pay <= instalment

# ---------- Budget (BR-GL06), cost distribution (BR-GL07), dividends (BR-GL08, BR-GL10) ----------
def budget_plan(amount: D, growth_bp: int, year_index: int) -> D:
    return q2(amount * (1 + D(growth_bp) / D(10000)) ** year_index)

def budget_decision(plan: D, actual_before: D, posting: D, mode: str):
    """Only a debit to the account is checked. Returns (accepted, warned)."""
    over = actual_before + posting > plan
    return (not (over and mode == "block"), over and mode == "warn")

def spread(amount: D, bps: list[int]):
    """Shares by basis points that must add up to 10000; the last takes the rest (legacy gl.cjs distributions)."""
    if sum(bps) != 10000: raise ValueError("shares_not_100")
    out, given = [], D(0)
    for i, bp in enumerate(bps):
        share = amount - given if i == len(bps) - 1 else q2(amount * bp / 10000)
        out.append(share); given += share
    return out

# Written from the rule text alone (BR-GL08: "dividends by the partners' shares, which add up to 100%, never above the available
# profit"; BR-GL10 "the Nama way": base by shares, each partner's extra expenses charged to him, a management percentage of the
# profit goes to a pool shared by the managers, capital returned on top; 10,000 with a pool of 850 -> partners 8,650). Not from
# legacy gl.cjs: shares are allocated by the LARGEST REMAINDER (Hamilton) method, where legacy rounds each partner and gives the
# rest to the last one. The two agree whenever the split is exact to the halala, as in the recorded examples.
def largest_remainder(total: D, weights: list[int]) -> list[D]:
    """Split total (to the halala) by integer weights: everyone gets the floor of his exact share, the halalas left over go one each
    to the largest fractional remainders (ties to the earlier weight)."""
    halalas, whole = int((total * 100).to_integral_value()), sum(weights)
    exact = [halalas * w for w in weights]
    floors = [e // whole for e in exact]
    left = halalas - sum(floors)
    order = sorted(range(len(weights)), key=lambda i: (-(exact[i] % whole), i))
    for i in order[:left]:
        floors[i] += 1
    return [(D(f) / 100).quantize(D("0.01")) for f in floors]


def nama_split(partners, profit: D, own_expenses: dict, capital_back: dict):
    """partners: [dict(name, shares, mgmt_bp, manager_shares)]. Returns the per-partner lines and the pool (all D, two places)."""
    bases = largest_remainder(profit, [p["shares"] for p in partners])
    lines = []
    for p, base in zip(partners, bases):
        charged = q2(D(own_expenses.get(p["name"], 0)))
        after_expenses = base - charged
        to_pool = q2(after_expenses * D(p.get("mgmt_bp", 0)) / D(10000))
        lines.append(dict(name=p["name"], base=base, extra=charged, mgmt=to_pool, profit=after_expenses - to_pool,
                          capital=q2(D(capital_back.get(p["name"], 0))), from_pool=D("0.00")))
    pool = sum((line["mgmt"] for line in lines), D("0.00"))
    managers = [(i, p["manager_shares"]) for i, p in enumerate(partners) if p.get("manager_shares")]
    if managers:
        for (i, _), share in zip(managers, largest_remainder(pool, [w for _, w in managers])):
            lines[i]["from_pool"] = share
    for line in lines:
        line["amount"] = line["profit"] + line["from_pool"] + line["capital"]
    partners_share = profit - sum((line["extra"] for line in lines), D("0.00")) - pool
    return dict(rows=lines, pool=pool, partners_share=partners_share)

# ---------- Matching (BR-M01, BR-M02), retention reconciliation (BR-CL04), custody (BR-F06, BR-F07) ----------
def invoiceable(accepted: D, already_invoiced: D, invoice_qty: D) -> bool: return already_invoiced + invoice_qty <= accepted
def price_limit(order_price: D, tolerance_pct: int) -> D: return q2(order_price * (100 + tolerance_pct) / 100)
def price_status(price: D, order_price: D, tolerance_pct: int) -> str: return "price_over" if price > price_limit(order_price, tolerance_pct) else "ok"
def retention_subledger(net: D, rate_bp: int) -> D: return q2(net * rate_bp / 10000)
def commitment_after_receipt(committed: D, received_qty: D, unit_price: D) -> D: return q2(committed - received_qty * unit_price)
def budget_remaining(budget: D, committed: D) -> D: return q2(budget - committed)
def custody_available(balance: D, pending_expenses: D) -> D: return q2(balance - pending_expenses)

# ---------- Bank reconciliation (BR-BK05: finalised only when the unexplained difference is zero) ----------
def reconciliation(opening: D, statement_lines: list[D], ledger_moves: list[D]):
    """Written from the rule text (BR-BK05) and the standard reconciliation layout: bank balance = opening + statement lines; each
    ledger move is matched to one statement line of the same signed amount; an unmatched ledger receipt is a deposit in transit, an
    unmatched ledger payment an outstanding payment, an unmatched statement line is bank-only. adjusted bank = bank + in transit -
    outstanding; adjusted ledger = ledger + bank-only; the unexplained difference is adjusted bank - adjusted ledger."""
    left = list(statement_lines)
    in_transit = outstanding = D(0)
    for move in ledger_moves:
        if move in left:
            left.remove(move)
        elif move > 0:
            in_transit += move
        else:
            outstanding -= move
    bank, ledger, bank_only = opening + sum(statement_lines, D(0)), sum(ledger_moves, D(0)), sum(left, D(0))
    adjusted_bank, adjusted_ledger = bank + in_transit - outstanding, ledger + bank_only
    return dict(bank_balance=q2(bank), gl_balance=q2(ledger), deposits_in_transit=q2(in_transit), outstanding_payments=q2(outstanding),
                bank_only=q2(bank_only), adjusted_bank=q2(adjusted_bank), adjusted_ledger=q2(adjusted_ledger),
                difference=q2(adjusted_bank - adjusted_ledger))


def reconciliation_may_finalise(difference: D) -> bool:
    return difference == 0


# ---------- Account controls (BR-GL01, BR-GL02) ----------
def account_entry_allowed(account, user, side, on, system_accounts, exceptions, blocks):
    """exceptions: (account, user, side in debit|credit|both, from, to). blocks: (account, from, to)."""
    if any(a == account and lo <= on <= hi for a, lo, hi in blocks): return False
    if account not in system_accounts: return True
    return any(a == account and u == user and s in (side, "both") and lo <= on <= hi for a, u, s, lo, hi in exceptions)

# ---------- ZATCA first-invoice PIH candidates ----------
def pih_candidates():
    h = hashlib.sha256(b"0")
    return dict(b64_of_bytes=base64.b64encode(h.digest()).decode(),
                b64_of_hex=base64.b64encode(h.hexdigest().encode()).decode(),
                wrong_empty_string=base64.b64encode(hashlib.sha256(b"").digest()).decode())

# ---------- ESTR separation of duties on every approval (BR-WF03, BR-WF04; owner decision 2026-11-26) ----------
# The refusal codes are ESTR's contract, named in docs/business-rules/workflow.md (BR-WF03, BR-WF04): a business refusal is
# HTTP 422 with its code (src/BuildingBlocks/Estr.Web, UseEstrErrors). The owner decided on 2026-11-26 that BR-WF04 binds EVERY
# approval: journal entries, purchase orders, goods receipts, purchase invoices, prepaid expenses and custody close included.
SELF_APPROVAL = {"status": 422, "code": "workflow.self_approval"}
NO_ROUTE = {"status": 422, "code": "workflow.no_route"}
NO_APPLICABLE_STEP = {"status": 422, "code": "workflow.no_applicable_step"}


def decision_refusal(created_by: str, decided_by: str) -> dict:
    """BR-WF04: the creator of a document never decides it; anybody else passes this check (his role is checked elsewhere)."""
    return {"allowed": True} if self_decision_allowed(created_by, decided_by) else {"allowed": False, **SELF_APPROVAL}


def submit_refusal(route_steps, amount: D) -> dict:
    """BR-WF03: a submit with no route, or with no step for its amount, is refused, never approved silently."""
    if not route_steps:
        return {"allowed": False, **NO_ROUTE}
    try:
        return {"allowed": True, "plan": step_selection(route_steps, amount)}
    except ValueError:
        return {"allowed": False, **NO_APPLICABLE_STEP}


def step_holders(step_jobs: list[list[str]], actor_jobs: list[str]) -> list[int]:
    """How many of the case's actors hold a job of each step (the holders column of the route list)."""
    return [sum(1 for job in actor_jobs if job in jobs) for jobs in step_jobs]


def _cli(fn: str, args: dict):
    """python estr_ref.py --call <function> '<json arguments>' -> one JSON line. Used by tools/golden-extractor/emit-cases.cjs so a
    case's new-behaviour value is asked of this reference and never typed in the case generator."""
    if fn == "step_selection":
        steps = [(D(lo), None if hi is None else D(hi)) for lo, hi in args["steps"]]
        try:
            return {"plan": step_selection(steps, D(args["amount"]))}
        except ValueError as e:
            return {"error": str(e)}
    if fn == "self_decision_allowed":
        return {"allowed": self_decision_allowed(args["created_by"], args["decided_by"])}
    if fn == "decision_refusal":
        return decision_refusal(args["created_by"], args["decided_by"])
    if fn == "submit_refusal":
        steps = None if args["steps"] is None else [(D(lo), None if hi is None else D(hi)) for lo, hi in args["steps"]]
        return submit_refusal(steps, None if args.get("amount") is None else D(args["amount"]))
    if fn == "step_holders":
        return {"holders": step_holders(args["step_jobs"], args["actor_jobs"])}
    if fn == "distinct_deciders":
        return {"allowed": distinct_deciders(args["deciders"])}
    raise SystemExit(f"unknown reference function {fn}")

if __name__ == "__main__":
    import json, sys
    if len(sys.argv) >= 4 and sys.argv[1] == "--call":
        print(json.dumps(_cli(sys.argv[2], json.loads(sys.argv[3])), ensure_ascii=False))
        raise SystemExit(0)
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


# ---------- Owner requirements, chapters 1, 2, 4, 6 (BR-REQ-01, 02, 04, 06; P0-10a) ----------
# Inputs a case gives (limits, thresholds, the tree) are configuration chosen by the case; only the rule is the owner's.

def visible_projects(tree: dict[str, str | None], unit: str) -> list[str]:
    """BR-REQ-01: a unit sees itself and everything under it in the company tree (child -> parent). Projects are tree leaves named P-*."""
    def under(u: str) -> bool:
        while u is not None:
            if u == unit:
                return True
            u = tree.get(u)
        return False
    return sorted(u for u in tree if u.startswith("P-") and under(u))


def deciding_level(amount: D, project_manager_limit: D) -> str:
    """BR-REQ-01: the project manager decides up to the limit; above it the regional management decides."""
    return "project_manager" if amount <= project_manager_limit else "regional_management"


def cost_plan_position(estimate: D, committed: D, actual: D, request: D) -> dict:
    """BR-REQ-02: a cost plan line after a new request is counted against it (committed + actual + request vs the estimate)."""
    used = committed + actual + request
    over = max(D("0"), used - estimate)
    return {"used_after": str(q2(used)), "remaining_after": str(q2(estimate - used)), "overrun": str(q2(over)),
            "overrun_percent": str(q2(over * 100 / estimate)) if estimate else None, "alert_at_submission": over > 0}


def downtime_review(duration_hours: int, reason: str, approved_days: int | None) -> dict:
    """BR-REQ-04: longer than a day needs a justification; a lessor delay opens a deduction claim for the approved days."""
    return {"justification_required": duration_hours > 24, "deduction_claim": reason == "lessor_delay",
            "claim_days": approved_days if reason == "lessor_delay" else None}


def drawing_posting(kind: str) -> str:
    """BR-REQ-06: an owner's or manager's personal withdrawal goes to the partner current account, never to an expense."""
    return "partner_current_account" if kind == "personal_withdrawal" else "expense"


def unclassified_spend(payments: list[dict]) -> list[str]:
    """BR-REQ-06: a payment with no counterparty stays on the «spend without classification» report until classified. A personal
    withdrawal is not on it: its counterparty is the partner (it goes to the partner current account, drawing_posting)."""
    return [p["ref"] for p in payments
            if not p.get("party") and not p.get("classified") and drawing_posting(p.get("kind", "")) != "partner_current_account"]


# ---------- Owner requirements, chapters 7 to 13 and 12-B (BR-REQ-07 .. 13, 12B; P0-10b) ----------

def settlement_net(entitlements: D, leave: D, advances: D, deductions: D) -> dict:
    """BR-REQ-07: an old employee's settlement: what is owed (entitlements + leave) less advances and deductions. How the
    entitlement itself is computed (labour law, policy, waiver) is chapter 19's question, not this rule's."""
    gross = entitlements + leave
    return {"gross": str(q2(gross)), "net": str(q2(gross - advances - deductions))}


def part_path(tree: dict[str, str | None], part: str) -> list[str]:
    """BR-REQ-08: the path of a spare part in the equipment's part tree, from the top assembly down to the part."""
    path, node = [], part
    while node is not None:
        path.append(node)
        node = tree[node]
    return list(reversed(path))


def choice_valid(options: dict[str, list[str]], choice: str | None, fields: dict) -> list[str]:
    """BR-REQ-09: a scenario starts from a list; free text is optional at the end. Returns the problems (empty = accepted)."""
    if choice is None or choice not in options:
        return ["choice_required"]
    return [f"missing:{f}" for f in options[choice] if not fields.get(f)]


def ai_may(action: str) -> bool:
    """BR-REQ-10: the assistant drafts, summarises and proposes; it never approves, pays or closes a period."""
    return action in {"draft", "summarise", "propose_order"}


def rent_out_result(rate: D, unit: str, used: D, minimum: D, our_costs: dict[str, D], ours: list[str]) -> dict:
    """BR-REQ-11: revenue = rate x max(used, minimum); our costs are only the matrix items marked «on us»; profit of the unit."""
    billable = max(used, minimum)
    revenue = rate * billable
    cost = sum((v for k, v in our_costs.items() if k in ours), D("0"))
    return {"billable": str(billable), "revenue": str(q2(revenue)), "our_cost": str(q2(cost)), "profit": str(q2(revenue - cost))}


def holder_at(custody: list[dict], when: str) -> str | None:
    """BR-REQ-12: who held the vehicle at the moment of a violation (custody periods [from, to), ISO times, to = None open)."""
    for c in custody:
        if c["from"] <= when and (c["to"] is None or when < c["to"]):
            return c["holder"]
    return None


def po_position(original: D, changes: list[D], cost_plan: D, actual: D, committed: D) -> dict:
    """BR-REQ-12B: a client PO: current value = original + approved changes; expected profit against its cost plan;
    actual profit so far is not invoiced revenue here, so it is the margin of current value over actual + committed."""
    current = original + sum(changes, D("0"))
    return {"current_value": str(q2(current)), "expected_profit": str(q2(current - cost_plan)),
            "exposure": str(q2(actual + committed)), "headroom": str(q2(cost_plan - actual - committed))}


def daily_watch(vehicles: list[dict], today: str, max_days_without_check: int) -> list[str]:
    """BR-REQ-13: the daily watch raises an exception for every vehicle whose last monthly check is older than the limit."""
    from datetime import date
    t = date.fromisoformat(today)
    return sorted(v["plate"] for v in vehicles if (t - date.fromisoformat(v["last_check"])).days > max_days_without_check)



# ---------- Owner requirements, chapters 16 to 19 (BR-REQ-16 .. 19; P0-10c) ----------

def tender_outcome(lines: list[dict], won: bool, loss_reason: str | None) -> dict:
    """BR-REQ-16: «رسا علينا» turns the tender into a contract and a project with the same lines, whose cost plan is the tender's
    estimated cost (quantity x unit cost per line); a lost tender is kept with its loss reason for later analysis."""
    if not won:
        return {"status": "lost", "loss_reason": loss_reason, "project_created": False}
    plan = sum((D(l["quantity"]) * D(l["unit_cost"]) for l in lines), D("0"))
    return {"status": "awarded", "project_created": True, "project_lines": [l["item"] for l in lines], "cost_plan_total": str(q2(plan))}


def subcontract_certificate(gross: D, retention_rate: D, advance_recovery_rate: D, advance_balance: D, penalty: D) -> dict:
    """BR-REQ-17: a subcontractor's certificate deducts the retention, the advance recovery (never more than what is left of the
    advance) and the penalty from the gross value of the work done in the period."""
    retention = q2(gross * retention_rate / 100)
    recovery = min(q2(gross * advance_recovery_rate / 100), advance_balance)
    return {"retention": str(retention), "advance_recovery": str(q2(recovery)), "penalty": str(q2(penalty)),
            "net": str(q2(gross - retention - recovery - penalty)), "advance_left": str(q2(advance_balance - recovery))}


LEVELS = ["normal", "secret", "top_secret"]


def document_visible(user: dict, doc: dict) -> bool:
    """BR-REQ-18: a document shows only when the user covers its project AND its department AND has at least its level."""
    return doc["project"] in user["projects"] and doc["department"] in user["departments"] and \
        LEVELS.index(user["clearance"]) >= LEVELS.index(doc["level"])


def grant_allowed(granter: dict, grant: dict) -> str | None:
    """BR-REQ-19: nobody grants a permission he does not hold, above his own limit, or outside his scope. None = allowed,
    otherwise the reason of the refusal."""
    if grant["permission"] not in granter["permissions"]:
        return "not_held"
    if D(grant.get("limit", "0")) > D(granter["limits"].get(grant["permission"], "0")):
        return "above_own_limit"
    if grant["scope"] not in granter["scopes"]:
        return "outside_scope"
    return None



# ---------- Owner requirements, chapters 20 to 22 (BR-REQ-20 .. 22; P0-10d) ----------

def surplus_at_close(items: list[dict]) -> dict:
    """BR-REQ-20: at project close every surplus item gets a decision (transfer, sell, return to supplier); a transfer moves its
    cost to the receiving project; an item without a decision goes to the exception list."""
    moved = {}
    for i in items:
        if i.get("decision") == "transfer":
            moved[i["to"]] = str(q2(D(moved.get(i["to"], "0")) + D(i["cost"])))
    return {"exceptions": sorted(i["item"] for i in items if not i.get("decision")),
            "cost_moved_to": moved,
            "sold_value": str(q2(sum((D(i["price"]) for i in items if i.get("decision") == "sell"), D("0"))))}


def allocate_indirect(total: D, basis: dict[str, int]) -> dict[str, str]:
    """BR-REQ-21: a month's indirect cost is shared by the projects' actual use (active days or headcount), never by a fixed
    share of value; the last project takes the rounding remainder so the shares add up to the total."""
    keys = sorted(basis)
    whole = sum(basis.values())
    shares, given = {}, D("0")
    for k in keys[:-1]:
        shares[k] = q2(total * basis[k] / whole)
        given += shares[k]
    shares[keys[-1]] = q2(total - given)
    return {k: str(v) for k, v in shares.items()}


def outside_the_gate(moves: list[dict]) -> list[str]:
    """BR-REQ-22: the gate log; an item that went out and has not come back is still outside."""
    state: dict[str, str] = {}
    for m in sorted(moves, key=lambda m: m["at"]):
        state[m["item"]] = m["direction"]
    return sorted(k for k, v in state.items() if v == "out")
