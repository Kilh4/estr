"""Writes golden/kernel/BR-MNY05-stored-amount-refused-never-rounded.case.yaml. Every expected value is asked of estr_ref.py
(money_column_refusal, money_column_stored); only the inputs are chosen here, one per edge the rule names.

Usage: python tools/reference-calcs/gen_mny05.py [--check]   (--check writes nothing and exits 1 if the file on disk differs)
"""
from __future__ import annotations

import json
import sys
from pathlib import Path

import estr_ref as ref

ROOT = Path(__file__).resolve().parents[2]
OUT = ROOT / "golden" / "kernel" / "BR-MNY05-stored-amount-refused-never-rounded.case.yaml"
PENDING = "PENDING: لم يوقّع المحاسب بعد (awaiting accountant signature)"
# Inputs: the edges of BR-MNY05. Accepted: a plain amount, the largest 15-digit amount at riyal scale, a negative one.
ACCEPTED = [("1.00", "SAR"), ("999999999999999.99", "SAR"), ("-0.5", "SAR")]
# Refused: fifth decimal, 16 integer digits, NaN, infinity, exponent, a space, an amount finer than the riyal, an unknown currency.
REFUSED = [("1.00001", "SAR"), ("1000000000000000.00", "SAR"), ("NaN", "SAR"), ("Infinity", "SAR"), ("1e5", "SAR"),
           (" 1.00", "SAR"), ("1.005", "SAR"), ("10.00", "USD")]


def y(v) -> str:
    return json.dumps(v, ensure_ascii=False)  # JSON is valid YAML flow style


def build() -> str:
    lines = ["# مولَّد بـ tools/reference-calcs/gen_mny05.py: كل قيمة متوقعة من estr_ref.py (money_column_refusal، money_column_stored). لا تُعدَّل يدويًا.",
             "id: BR-MNY05", "title: " + y("المبلغ المحفوظ يُرفض ولا يُقرَّب: خانة خامسة، أو أكثر من 15 خانة صحيحة، أو NaN ولانهاية، أو خانات أكثر من العملة"),
             "status: new_behaviour", "source:", "  rule: docs/business-rules/money.md#BR-MNY05", "  test: legacy/calc.js", "  legacy_version: 5.0.0",
             f"approved_by: {y(PENDING)}", "actors:", '  accountant: { job: accountant, place: "company:C-1" }',
             "given:", "  - currency: { code: SAR, minor_units: 2 }", "when:"]
    for i, (text, cur) in enumerate(ACCEPTED, 1):
        assert ref.money_column_refusal(text, cur) is None, text
        lines += ["  - as: accountant", "    do: kernel.money_column.store", f"    with: {{ amount: {y(text)}, currency: {cur} }}", f"    save_as: a{i}"]
    lines.append("then:")
    for i, (text, cur) in enumerate(ACCEPTED, 1):
        lines += ["  - as: accountant", "    query: kernel.money_column.get", f"    with: {{ amount: $a{i} }}",
                  f"    expect: {{ amount: {y(ref.money_column_stored(text, cur))} }}"]
    lines.append("refusals:")
    for text, cur in REFUSED:
        code = ref.money_column_refusal(text, cur)
        assert code is not None, text
        lines += ["  - as: accountant", "    do: kernel.money_column.store", f"    with: {{ amount: {y(text)}, currency: {cur} }}",
                  f"    expect_error: {{ status: 422, code: {code} }}"]
    # Not a value of legacy ESTR 5.0 (which rounds to two places, BR-MNY01): what ESTR's own columns did before migration 0013,
    # as the migration's header says (database/migrations/tenant/0013_workflow_money_currency_scale.sql).
    before = {"numeric(19,4) column before 0013": "a fifth decimal is rounded to four in silence; NaN is accepted"}
    lines += ["difference:", f"  legacy_actual: {y(before)}",
              f"  expected_new: {y({f'{t} {c}': ref.money_column_refusal(t, c) for t, c in REFUSED})}",
              "  reason: \"BR-MNY05 (قرار المالك 2026-11-27): القاعدة ترفض ولا تقرّب (ترحيل 0013، النطاق money_amount وقيد amount_at_currency_scale)، والمخزن يرفض قبلها (money.not_rounded)، وMoney.Parse يرفض الشكل غير الصريح (money.format) وما فوق 15 خانة صحيحة (money.range)\"",
              f"  approved_by: {y(PENDING)}"]
    return "\n".join(lines) + "\n"


def main() -> int:
    text = build()
    old = OUT.read_text(encoding="utf-8") if OUT.exists() else None
    if "--check" in sys.argv:
        print(f"gen_mny05: {'up to date' if old == text else 'differs'}")
        return 0 if old == text else 1
    OUT.write_text(text, encoding="utf-8", newline="\n")
    print(f"gen_mny05: wrote {OUT.relative_to(ROOT)}")
    return 0


if __name__ == "__main__":
    sys.exit(main())
