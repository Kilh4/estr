"""Checks of the cases that tools/golden-extractor/emit-cases.cjs writes from the recorded legacy traces (used by verify_cases.py).

Three independent layers, each in its own module:
  1. EVIDENCE  (verify_evidence.py) every expectation is read again from the cited trace line; every step that expects something
               has an evidence entry; the legacy values in the difference block are what those lines recorded.
  2. REFERENCE (replay_ledger.py, replay_flows.py) the sequence of the case is replayed on estr_ref.py (written from the rule text,
               not from legacy code) and every expected value and refusal must come out the same.
  3. DUTIES    (verify_duties.py) ESTR's separation of duties on every approval (BR-WF03, BR-WF04; owner decision 2026-11-26).
A rule with no arithmetic or state to replay has layers 1 and 3 only.
"""
from __future__ import annotations

from replay_flows import replay_approvals, replay_close, replay_conflicting_jobs, replay_matching, replay_project_cost, replay_retention
from replay_ledger import LEDGER_RULES, replay_ledger
from verify_duties import check_duties
from verify_evidence import check_evidence, eval_path, reason_of, trace

REFERENCE_CHECKS = {r: replay_ledger for r in LEDGER_RULES}
REFERENCE_CHECKS.update({
    "BR-CL01": replay_close, "BR-CL02": replay_close, "BR-CL03": replay_close, "BR-CL04": lambda c: replay_retention(c) + replay_close(c),
    "BR-M01": replay_matching, "BR-M02": replay_matching, "BR-M03": replay_matching,
    "BR-F06": replay_project_cost, "BR-F07": replay_project_cost,
    "BR-P01": replay_approvals, "BR-P02": replay_approvals, "BR-P03": replay_approvals, "BR-P04": replay_approvals,
    "BR-P05": replay_approvals, "BR-P06": replay_approvals, "BR-P08": replay_approvals, "BR-P07": replay_conflicting_jobs,
})

__all__ = ["REFERENCE_CHECKS", "check_duties", "check_evidence", "eval_path", "reason_of", "trace"]
