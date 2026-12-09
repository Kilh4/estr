"""Helpers shared by the reference replays (replay_ledger.py, replay_flows.py) of the recorded golden cases."""
from __future__ import annotations

from decimal import Decimal as D

# Refusals that ESTR's separation of duties gives (BR-WF03, BR-WF04). They are checked by verify_duties.py on every case; the
# domain replays skip those steps, because the refused attempt changes nothing in the domain.
DUTY_CODES = {"workflow.self_approval", "workflow.no_route", "workflow.no_applicable_step"}


def duty_refusal(step) -> bool:
    return (step.get("expect_error") or {}).get("code") in DUTY_CODES


def d(x) -> D:
    return D(str(x)) if x not in (None, "") else D(0)


def items(case, keep_duty_refusals: bool = False):
    """Steps in the order they happened, then the final checks."""
    steps = [("step", s) for s in case["when"] if keep_duty_refusals or not duty_refusal(s)]
    return steps + [("then", t) for t in case.get("then", [])]


def cmp(errors, where, got, want):
    if got != want:
        errors.append(f"{where}: reference {got!r}, case {want!r}")


def op(item):
    return item[1].get("do") or item[1].get("query")


def refused(s):
    return "expect_error" in s


def check_refusal(errors, where, s, refuse):
    if bool(refuse) != refused(s):
        errors.append(f"{where}: reference says {'refused' if refuse else 'accepted'}, case {'refused' if refused(s) else 'accepted'}")
