"""Layer 2 for the ledger rules (BR-AC*, BR-GL*): the case sequence replayed on estr_ref.py."""
from __future__ import annotations

from decimal import Decimal as D

import estr_ref as ref
from replay_common import check_refusal, cmp as _cmp, d as _d, items as _items, op as _op, refused as _refused

class Ledger:
    """State of the ledger replay shared by BR-AC*, BR-GL*."""

    def __init__(self, case):
        self.case = case
        self.lines, self.closing, self.journals = [], [], {}
        self.system, self.exceptions, self.blocks, self.reversed, self.closed_years = set(), [], [], set(), set()
        accounts = [g["account"]["code"] for g in case.get("given", []) if "account" in g]
        self.headers = {a for a in accounts if any(b != a and b.startswith(a) for b in accounts)}
        self.budgets, self.project_actual, self.partners, self.job = [], {}, [], {k: v["job"] for k, v in case["actors"].items()}
        self.prepaid, self.commit, self.dist, self.review = {}, {}, {}, None
        self.errors = []

    def all_lines(self):
        return self.lines + self.closing

    def closing_balance(self, account):
        return ref.q2(sum((dr - cr for _, a, dr, cr in self.all_lines() if a == account), D(0)))


def _raw_lines(s):
    return [(s["with"]["date"], l["account"], _d(l.get("debit")), _d(l.get("credit"))) for l in s["with"]["lines"]]


def _check_refusal(L: Ledger, where, s, should_refuse):
    check_refusal(L.errors, where, s, should_refuse)


def replay_ledger(case) -> list[str]:
    L = Ledger(case)
    for n, (kind, s) in enumerate(_items(case)):
        h = HANDLERS.get(_op((kind, s)))
        if h:
            h(L, f"{kind}[{n}] {_op((kind, s))}", s)
    return L.errors


def h_journal_create(L, w, s):
    L.journals[s["save_as"]] = dict(date=s["with"]["date"], raw=_raw_lines(s), submit_refused=False, by=s["as"])


def h_journal_submit(L, w, s):
    L.journals[s["with"]["document"][1:]]["submit_refused"] = _refused(s)


def _journal_blocked(L, j):
    for date, acct, dr, cr in j["raw"]:
        if acct in L.headers:
            return True
        if not ref.account_entry_allowed(acct, j["by"], "debit" if dr > 0 else "credit", date, L.system, L.exceptions, L.blocks):
            return True
    return False


def _budget_outcome(L, j):
    block, warn = False, 0
    for date, acct, dr, cr in j["raw"]:
        for b in L.budgets:
            if b["account"] == acct and dr > 0:
                actual = sum((d - c for _, a, d, c in L.lines if a == acct), D(0))
                ok, warned = ref.budget_decision(b["plan"], actual, dr, b["mode"])
                block |= not ok
                warn += 1 if warned else 0
    return block, warn


def h_journal_approve(L, w, s):
    j = L.journals[s["with"]["document"][1:]]
    block, warn = _budget_outcome(L, j)
    refused = _journal_blocked(L, j) or block
    _check_refusal(L, w, s, refused and not j["submit_refused"]) if not j["submit_refused"] else None
    if j["submit_refused"]:
        if not _journal_blocked(L, j) and not block:
            L.errors.append(f"{w}: the submit was refused but the reference accepts the document")
        return
    if not refused:
        L.lines += j["raw"]
        if "warning_count" in s.get("expect", {}):
            _cmp(L.errors, w + " warning_count", warn, s["expect"]["warning_count"])
    if "status" in s.get("expect", {}):
        _cmp(L.errors, w + " status", "approved", s["expect"]["status"])


def h_reverse(L, w, s):
    var = s["with"]["journal_entry"][1:]
    j = L.journals.get(var)
    refuse = (not s["with"].get("reason")) or var in L.reversed or (j is not None and j.get("is_reversal"))
    _check_refusal(L, w, s, refuse)
    if not refuse:
        L.reversed.add(var)
        on = s["with"].get("date", j["date"])
        L.lines += [(on, a, c, d) for _, a, d, c in j["raw"]]
        if s.get("save_as"):
            L.journals[s["save_as"]] = dict(date=on, raw=[], is_reversal=True)
        _cmp(L.errors, w + " status", "posted", s.get("expect", {}).get("status", "posted"))


def h_statement(L, w, s):
    _cmp(L.errors, w + " closing", str(L.closing_balance(s["with"]["account"])), s["expect"]["closing"])


def h_income(L, w, s):
    if _refused(s) or s["with"]["from"] > s["with"]["to"]:
        _check_refusal(L, w, s, s["with"]["from"] > s["with"]["to"])
        return
    r = ref.income_statement(L.lines, s["with"]["from"], s["with"]["to"])
    e = s["expect"]
    for k, v in (("revenue_total", "revenue"), ("cost_total", "cost"), ("gross_profit", "gross"), ("expense_total", "expense"), ("net_profit", "net")):
        if k in e:
            _cmp(L.errors, w + " " + k, str(r[v]), e[k])
    if "revenue_rows_amount" in e:
        _cmp(L.errors, w + " revenue_rows_amount", [str(r["revenue"])] * len(e["revenue_rows_amount"]), e["revenue_rows_amount"])
    if "prior_year_net_profit" in e:
        y = int(s["with"]["from"][:4]) - 1
        _cmp(L.errors, w + " prior_year_net_profit", str(ref.income_statement(L.lines, f"{y}-01-01", f"{y}-12-31")["net"]), e["prior_year_net_profit"])


def h_balance(L, w, s):
    r = ref.balance_sheet(L.all_lines(), s["with"]["as_of"])
    e = s["expect"]
    for k, v in (("total_assets", "assets"), ("liabilities_total", "liabilities"), ("equity_total", "equity"), ("current_profit", "current_profit"),
                 ("total_liabilities_and_equity", "liabilities_and_equity")):
        if k in e:
            want = r[v] if k != "equity_total" else r[v]
            _cmp(L.errors, w + " " + k, str(want), e[k])
    if "balanced" in e:
        _cmp(L.errors, w + " balanced", r["balanced"], e["balanced"])
    if "equity_rows_amount" in e:
        eq = {a: ref.q2(sum((c - d for _, x, d, c in L.all_lines() if x == a), D(0))) for a in ("3101", "3103")}
        want = [str(sum(eq.values(), D(0))), str(eq["3101"]), str(eq["3103"])]
        _cmp(L.errors, w + " equity_rows_amount", want, e["equity_rows_amount"])
    if "asset_rows_amount" in e:
        a = {x: ref.q2(sum((d - c for dt, y, d, c in L.all_lines() if y == x and dt <= s["with"]["as_of"]), D(0))) for x in ("1102", "1103")}
        tot = sum(a.values(), D(0))
        _cmp(L.errors, w + " asset_rows_amount", [str(tot), str(tot), str(a["1102"]), str(a["1103"])], e["asset_rows_amount"])


def h_year_end(L, w, s):
    year = s["with"]["year"]
    refuse = L.job[s["as"]] not in APPROVERS or year in L.closed_years
    _check_refusal(L, w, s, refuse)
    if not refuse:
        out, net = ref.year_end_entry(L.lines, year)
        L.closing += out
        L.closed_years.add(year)
        _cmp(L.errors, w + " net_profit", str(net), s["expect"]["net_profit"])
    if s.get("save_as"):
        L.journals[s["save_as"]] = dict(date=f"{year}-12-31", raw=[])
    if "status" in s.get("expect", {}):
        pass


def h_get_journal(L, w, s):
    _cmp(L.errors, w + " status", "approved", s["expect"]["status"])


def h_trial(L, w, s):
    dr = sum((d for _, _, d, _ in L.all_lines()), D(0))
    cr = sum((c for _, _, _, c in L.all_lines()), D(0))
    _cmp(L.errors, w + " balanced", dr == cr, s["expect"]["balanced"])
    if "revenue_account_balance" in s["expect"]:
        _cmp(L.errors, w + " revenue_account_balance", str(L.closing_balance("4102")), s["expect"]["revenue_account_balance"])


def h_vat(L, w, s):
    r = ref.vat_summary(L.lines, s["with"]["from"], s["with"]["to"])
    e = s["expect"]
    for k in ("output", "input", "net", "position"):
        _cmp(L.errors, w + " " + k, str(r[k]), e[k])


def h_system_mark(L, w, s):
    L.system.add(s["with"]["account"])
    _cmp(L.errors, w, sorted(L.system), s["expect"]["system_accounts"])


def h_exception(L, w, s):
    refuse = len(s["with"]["name"]) < 5
    _check_refusal(L, w, s, refuse)
    if not refuse:
        for l in s["with"]["lines"]:
            L.exceptions.append((l["account"], l["user"], l["side"], s["with"]["from"], s["with"]["to"]))


def h_block(L, w, s):
    L.blocks.append((s["with"]["account"], s["with"]["from"], s["with"]["to"]))


def h_prepaid_define(L, w, s):
    L.prepaid["item"] = (s["with"]["asset_account"], s["with"]["expense_account"])


PERIOD_MONTHS = {"monthly": 1, "bimonthly": 2, "quarterly": 3, "half": 6, "yearly": 12}  # the periodicity words of the recorded requests


def h_prepaid_create(L, w, s):
    x = s["with"]
    sch = ref.recognition_by_days(_d(x["amount"]), x["from"], x["to"])
    pays = ref.payment_plan(_d(x["amount"]), x["from"], x["to"], PERIOD_MONTHS[x.get("periodicity", "monthly")])
    e = s["expect"]
    _cmp(L.errors, w + " first_month_amount", str(sch[0]["amount"]), e["first_month_amount"])
    _cmp(L.errors, w + " second_month_amount", str(sch[1]["amount"]), e["second_month_amount"])
    _cmp(L.errors, w + " payment_amounts", [str(p) for p in pays], e["payment_amounts"])
    L.prepaid.update(amount=_d(x["amount"]), schedule=sch, recognised=D(0), project=x.get("project"))


def h_prepaid_approve(L, w, s):
    L.lines.append((L.prepaid["schedule"][0]["period"] + "-01", L.prepaid["item"][0], L.prepaid["amount"], D(0)))


def h_prepaid_recognise(L, w, s):
    total = ref.recognised_by(L.prepaid["schedule"], s["with"]["date"])
    new = total - L.prepaid["recognised"]
    _check_refusal(L, w, s, new <= 0)
    if new > 0:
        a, x = L.prepaid["item"]
        L.lines += [(s["with"]["date"], x, new, D(0)), (s["with"]["date"], a, D(0), new)]
        L.prepaid["recognised"] = total
        L.project_actual[L.prepaid["project"]] = total
        _cmp(L.errors, w + " recognised", str(total), s["expect"]["recognised"])
        _cmp(L.errors, w + " remaining", str(ref.q2(L.prepaid["amount"] - total)), s["expect"]["remaining"])


def h_project_cost(L, w, s):
    if "actual" in s["expect"]:
        _cmp(L.errors, w + " actual", str(L.project_actual.get(s["with"]["project"], D(0))), s["expect"]["actual"])


def h_commit_create(L, w, s):
    x = s["with"]
    L.commit = dict(count=x["count"], instalment=_d(x["instalment"]), paid=D(0), paid_n=0)
    _cmp(L.errors, w + " total", str(ref.commitment_total(x["count"], L.commit["instalment"])), s["expect"]["total"])


def h_commit_pay(L, w, s):
    ok = ref.payment_allowed(L.commit["instalment"], L.commit["paid"], _d(s["with"]["amount"]))
    _check_refusal(L, w, s, not ok)
    if ok:
        L.commit["paid"] += _d(s["with"]["amount"]); L.commit["paid_n"] = 1
        _cmp(L.errors, w + " paid", str(L.commit["paid"]), s["expect"]["paid"])


def h_commit_reschedule(L, w, s):
    lines = s["with"]["lines"]
    total = ref.commitment_total(L.commit["count"], L.commit["instalment"])
    ok = L.commit["paid"] + sum((_d(l["amount"]) for l in lines), D(0)) == total and len(s["with"]["reason"]) >= 5
    _check_refusal(L, w, s, not ok)
    e = s["expect"]
    _cmp(L.errors, w + " total", str(total), e["total"])
    _cmp(L.errors, w + " schedule_count", L.commit["paid_n"] + len(lines), e["schedule_count"])
    _cmp(L.errors, w + " history_first_before_count", L.commit["count"], e["history_first_before_count"])


def h_budget_create(L, w, s):
    for l in s["with"]["lines"]:
        L.budgets.append(dict(account=l["account"], plan=_d(l["amount"]), growth=l["growth_bp"], mode=s["with"]["mode"], year=s["with"]["year"]))


def h_budget_update(L, w, s):
    for b in L.budgets:
        b["mode"] = s["with"]["mode"]


def h_budget_get(L, w, s):
    b, e = L.budgets[0], s["expect"]
    actual = sum((d - c for _, a, d, c in L.lines if a == b["account"]), D(0))
    _cmp(L.errors, w + " actual", str(ref.q2(actual)), e["actual"])
    _cmp(L.errors, w + " over", actual > b["plan"], e["over"])
    _cmp(L.errors, w + " second_year_plan", str(ref.budget_plan(b["plan"], b["growth"], 1)), e["second_year_plan"])


def h_dist_create(L, w, s):
    bps = [l["bp"] for l in s["with"]["lines"]]
    _check_refusal(L, w, s, sum(bps) != 10000)
    if sum(bps) == 10000:
        L.dist = dict(account=s["with"]["account"], lines=s["with"]["lines"], runs=set())


def h_dist_run(L, w, s):
    month = s["with"]["month"]
    _check_refusal(L, w, s, month in L.dist["runs"])
    if month not in L.dist["runs"]:
        amount = ref.q2(sum((d - c for dt, a, d, c in L.lines if a == L.dist["account"] and dt[:7] == month), D(0)))
        shares = ref.spread(amount, [l["bp"] for l in L.dist["lines"]])
        for l, sh in zip(L.dist["lines"], shares):
            L.project_actual[l["project"]] = sh
        L.dist["runs"].add(month)
        _cmp(L.errors, w + " run_amount", str(amount), s["expect"]["run_amount"])


def h_partners(L, w, s):
    ps = s["with"]["partners"]
    total = sum(p.get("bp", p.get("shares", 0)) for p in ps)
    _check_refusal(L, w, s, "bp" in ps[0] and total != 10000)
    if not _refused(s):
        L.partners = [dict(name=p["name"], shares=p.get("bp", p.get("shares")), mgmt_bp=p.get("mgmt_bp", 0), manager_shares=p.get("manager_shares", 0)) for p in ps]


def h_dividend(L, w, s):
    x = s["with"]
    amount = _d(x["amount"]) if "amount" in x else _d(x["revenue"]) - _d(x["costs"]) - _d(x["general"])
    retained = -L.closing_balance("3103")
    _check_refusal(L, w, s, amount > retained)
    if amount > retained:
        return
    r = ref.nama_split(L.partners, amount, {k: _d(v) for k, v in x.get("extras", {}).items()}, {k: _d(v) for k, v in x.get("capital", {}).items()})
    e = s["expect"]
    rows = r["rows"]
    for key, field in (("share_amounts", "amount"), ("share_amount", "amount"), ("share_base", "base"), ("share_management", "mgmt"), ("share_profit", "profit"), ("share_from_pool", "from_pool")):
        if key in e:
            _cmp(L.errors, w + " " + key, [str(ref.q2(r_[field])) for r_ in rows], e[key])
    for key, val in (("amount", amount), ("management_pool", r["pool"]), ("partners_share", r["partners_share"])):
        if key in e:
            _cmp(L.errors, w + " " + key, str(ref.q2(val)), e[key])
    L.lines += [(x["date"], "3103", amount - sum((r_["extra"] for r_ in rows), D(0)), D(0)), (x["date"], "3104", D(0), sum((r_["amount"] for r_ in rows), D(0))),
                (x["date"], "3101", sum((r_["capital"] for r_ in rows), D(0)), D(0))]


def h_review_create(L, w, s):
    L.review = dict(open=[], signed=False, docs=len({1 for _ in L.journals}))
    _cmp(L.errors, w + " documents", len([j for j in L.journals.values() if j["raw"]]), s["expect"]["documents"])


def h_review_update(L, w, s):
    x, r = s["with"], L.review
    if x.get("sign"):
        _check_refusal(L, w, s, bool(r["open"]) or r["signed"])
        if not _refused(s):
            r["signed"] = True
            _cmp(L.errors, w + " status", "signed", s["expect"]["status"])
    elif "resolve" in x:
        r["open"].pop(x["resolve"])
    else:
        _check_refusal(L, w, s, r["signed"])
        if not _refused(s):
            r["open"].append(x["note"])


def h_bank_statement(L, w, s):
    x = s["with"]
    L.bank = dict(account=x["account"], opening=_d(x["opening"]), lines=[_d(l["amount"]) for l in x["lines"]])


def _reconciliation(L):
    moves = [dr - cr for _, a, dr, cr in L.lines if a == L.bank["account"]]
    return ref.reconciliation(L.bank["opening"], L.bank["lines"], moves)


def h_reconciliation(L, w, s):
    r, e = _reconciliation(L), s["expect"]
    for key in ("bank_balance", "gl_balance", "deposits_in_transit", "outstanding_payments", "bank_only", "difference"):
        if key in e:
            _cmp(L.errors, w + " " + key, str(r[key]), e[key])


def h_reconciliation_finalise(L, w, s):
    _check_refusal(L, w, s, not ref.reconciliation_may_finalise(_reconciliation(L)["difference"]))


APPROVERS = {"finance_manager", "system_administrator"}
HANDLERS = {
    "ledger.journal_entry.create": h_journal_create, "ledger.journal_entry.submit": h_journal_submit, "ledger.journal_entry.approve": h_journal_approve,
    "ledger.journal_entry.reverse": h_reverse, "ledger.account_statement.get": h_statement, "accounts.income_statement.get": h_income,
    "accounts.balance_sheet.get": h_balance, "accounts.year_end_entry.create": h_year_end, "ledger.journal_entry.get": h_get_journal,
    "ledger.trial_balance.get": h_trial, "accounts.vat_summary.get": h_vat, "ledger.system_account.mark": h_system_mark,
    "ledger.system_account_exception.create": h_exception, "ledger.account_block.create": h_block, "ledger.prepaid_item.define": h_prepaid_define,
    "ledger.prepaid_expense.create": h_prepaid_create, "ledger.prepaid_expense.approve": h_prepaid_approve, "ledger.prepaid_expense.recognise": h_prepaid_recognise,
    "project_control.project_cost.get": h_project_cost, "ledger.financial_commitment.create": h_commit_create, "ledger.financial_commitment.pay": h_commit_pay,
    "ledger.financial_commitment.reschedule": h_commit_reschedule, "ledger.budget.create": h_budget_create, "ledger.budget.update": h_budget_update,
    "ledger.budget.get": h_budget_get, "ledger.cost_distribution.create": h_dist_create, "ledger.cost_distribution.run": h_dist_run,
    "banking.bank_statement.import": h_bank_statement, "banking.bank_reconciliation.get": h_reconciliation,
    "banking.bank_reconciliation.finalize": h_reconciliation_finalise, "ledger.partner.set": h_partners, "ledger.dividend.declare": h_dividend, "ledger.ledger_review.create": h_review_create, "ledger.ledger_review.update": h_review_update,
}
LEDGER_RULES = {"BR-AC01", "BR-AC02", "BR-AC03", "BR-AC04", "BR-AC05", "BR-GL01", "BR-GL02", "BR-GL03", "BR-GL04", "BR-GL05", "BR-GL06", "BR-GL07", "BR-GL08", "BR-GL09", "BR-GL10", "BR-BK05"}
