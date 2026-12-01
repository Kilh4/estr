"""Layer 1 of the recorded golden cases: every value a case expects is read again from the trace line it cites.

The path language of tools/golden-extractor/emit-lib.cjs is implemented here a second time, so a case cannot drift from what legacy
ESTR 5.0 answered. Every step that expects something and every final check must have an evidence entry (W2: nothing is asserted
without saying where it came from). An entry is one of:
  value      the expected fields are the recorded response at `project` paths; a field the ESTR substitute changes says how in
             `adjusted` (the substitution, or an estr_ref.py call that is run again here)
  error      the step is refused like the recorded line, for the same reason (expect_error.reason from reasons.json)
  reference  ESTR behaviour asked of estr_ref.py (`call`), run again here; the recorded line is the legacy call it replaces
Lines named in difference.legacy_actual are checked against the trace too.
"""
from __future__ import annotations

import json
import re
from pathlib import Path

import estr_ref as ref

ROOT = Path(__file__).resolve().parents[2]
_TOKEN = re.compile(r"([^.\[\]]+)|\[([^\]]*)\]")
_REASONS = json.loads((ROOT / "tools" / "golden-extractor" / "reasons.json").read_text(encoding="utf-8"))["reasons"]


def eval_path(root, path):
    toks = [("key", m.group(1)) if m.group(1) is not None else ("sel", m.group(2)) for m in _TOKEN.finditer(path)]

    def step(value, tok):
        kind, t = tok
        if value is None:
            return None
        if kind == "key":
            if t == "length" and isinstance(value, list):
                return len(value)
            if t == "$keys" and isinstance(value, dict):
                return sorted(value.keys())
            return value.get(t) if isinstance(value, dict) else None
        if not isinstance(value, list):
            return None
        if t == "*":
            return ("each", value)
        if re.fullmatch(r"-?\d+", t):
            i = int(t)
            return value[i] if -len(value) <= i < len(value) else None
        k, v = t.split("=", 1)
        return next((x for x in value if isinstance(x, dict) and str(x.get(k)) == v), None)

    def run(value, i):
        if i == len(toks):
            return value
        if isinstance(value, tuple) and value[0] == "each":
            return [run(x, i) for x in value[1]]
        nxt = step(value, toks[i])
        if isinstance(nxt, tuple) and nxt[0] == "each":
            return nxt[1] if i + 1 == len(toks) else [run(x, i + 1) for x in nxt[1]]
        return run(nxt, i + 1)

    return run(root, 0)


_trace_cache: dict = {}


def trace(path: str):
    if path not in _trace_cache:
        _trace_cache[path] = [json.loads(l) for l in (ROOT / path).read_text(encoding="utf-8").strip().split("\n")]
    return _trace_cache[path]


def reason_of(call) -> str | None:
    """Why legacy refused: details.code, else the reasons.json key whose pattern the message matches (None when nothing does)."""
    body = call.get("response") if isinstance(call.get("response"), dict) else {}
    code = (body.get("details") or {}).get("code") if isinstance(body.get("details"), dict) else None
    if code:
        return code
    message = body.get("error") if isinstance(body.get("error"), str) else ""
    return next((r["reason"] for r in _REASONS if re.search(r["message"], message)), None)


def tests_of(evidence) -> list[str]:
    return evidence["test"] if isinstance(evidence["test"], list) else [evidence["test"]]


def _step_of(case, where):
    group, idx = re.fullmatch(r"(when|then)\[(\d+)\]", where).groups()
    return group, int(idx), case[group][int(idx)]


def _check_actor(case, where, item, call, errors):
    """The case's actor is the recorded one, or a declared substitute standing for the recorded one."""
    sub, actor = item.get("substitute"), item.get("as")
    if sub:
        declared = case["actors"].get(actor, {})
        if call.get("actor") != sub["for"] or declared.get("substitute_for") != sub["for"]:
            errors.append(f"{where}: substitute {actor} for {sub['for']}, but line actor is {call.get('actor')} and the actor stands for {declared.get('substitute_for')}")
    elif actor is not None and call.get("actor") != actor:
        errors.append(f"{where}: actor {actor}, but the trace line was sent by {call.get('actor')}")


def _check_value(case, where, item, call, ex, errors):
    expect = item.get("expect", {})
    if set(expect) != set(ex.get("project", {})):
        errors.append(f"{where}: expect keys {sorted(expect)} differ from the recorded projection {sorted(ex.get('project', {}))}")
    for key, path in ex.get("project", {}).items():
        got, adjusted = eval_path(call["response"], path), ex.get("adjusted", {}).get(key)
        if adjusted is None:
            want = got
        elif "substitute" in adjusted:
            pairs = adjusted["substitute"]
            for creator, sub in pairs.items():
                if case["actors"].get(sub, {}).get("substitute_for") != creator:
                    errors.append(f"{where}.{key}: {sub} is not a declared substitute for {creator}")
            swap = lambda v: [swap(x) for x in v] if isinstance(v, list) else pairs.get(v, v)  # noqa: E731
            want = swap(got)
        else:
            want = _adjusted_by_reference(case, where, key, adjusted["reference"], got, errors)
        if want != expect.get(key):
            errors.append(f"{where}.{key}: trace line {ex['line']} {path} = {got!r} gives {want!r}, case {expect.get(key)!r}")


def _adjusted_by_reference(case, where, key, call, recorded, errors):
    again = ref._cli(call["function"], call["args"])
    if again != call["result"]:
        errors.append(f"{where}.{key}: estr_ref.py {call['function']} now answers {again}, the case recorded {call['result']}")
    if call["function"] == "step_holders":
        jobs = [a["job"] for a in case["actors"].values()]
        if call["args"]["actor_jobs"] != jobs:
            errors.append(f"{where}.{key}: step_holders was asked for jobs {call['args']['actor_jobs']}, the case's actors hold {jobs}")
        legacy_jobs = [a["job"] for a in case["actors"].values() if "substitute_for" not in a]
        if ref.step_holders(call["args"]["step_jobs"], legacy_jobs) != recorded:
            errors.append(f"{where}.{key}: without the substitutes the reference gives {ref.step_holders(call['args']['step_jobs'], legacy_jobs)}, legacy recorded {recorded}")
        return again.get("holders")
    return again


def _check_error(where, item, call, ex, errors):
    want = item.get("expect_error", {})
    if call["status"] < 400 or want.get("status") != call["status"] or want.get("reason") != reason_of(call) or "code" in want:
        errors.append(f"{where}: expect_error {want} but trace line {ex['line']} answered {call['status']} reason {reason_of(call)}")


def _check_reference(where, item, ex, errors):
    call = ex.get("call") or {}
    again = ref._cli(call.get("function", ""), call.get("args", {}))
    if again != call.get("result"):
        errors.append(f"{where}: estr_ref.py {call.get('function')} now answers {again}, the case recorded {call.get('result')}")
    if again.get("allowed") is False and item.get("expect_error") != {"status": again["status"], "code": again["code"]}:
        errors.append(f"{where}: expect_error {item.get('expect_error')} is not what estr_ref.py answers ({again})")


def _check_expectations(case, calls, errors) -> set:
    ev, covered = case["evidence"], set()
    for ex in ev.get("expectations", []):
        group, idx, item = _step_of(case, ex["where"])
        covered.add((group, idx))
        call = calls[ex["line"] - 1]
        if ex["line"] not in ev["lines"]:
            errors.append(f"{ex['where']}: line {ex['line']} is not in evidence.lines")
        _check_actor(case, ex["where"], item, call, errors)
        if ex["kind"] == "error":
            _check_error(ex["where"], item, call, ex, errors)
        elif ex["kind"] == "reference":
            _check_reference(ex["where"], item, ex, errors)
        else:
            _check_value(case, ex["where"], item, call, ex, errors)
    return covered


def _check_legacy_actual(case, calls, tests, errors):
    """Every {line: ...} under difference.legacy_actual says what that recorded line really was."""
    def visit(node, where):
        if isinstance(node, list):
            for i, x in enumerate(node):
                visit(x, f"{where}[{i}]")
            return
        if not isinstance(node, dict):
            return
        if isinstance(node.get("line"), int):
            _check_legacy_line(node, where, calls, tests, case, errors)
        for k, v in node.items():
            visit(v, f"{where}.{k}")
    visit((case.get("difference") or {}).get("legacy_actual", {}), "legacy_actual")


def _check_legacy_line(node, where, calls, tests, case, errors):
    line = node["line"]
    if not 1 <= line <= len(calls):
        errors.append(f"{where}: line {line} is not in the trace")
        return
    call = calls[line - 1]
    checks = {
        "test": call.get("test"), "by": call.get("actor"), "as": call.get("actor"), "http_status": call.get("status"),
        "document_status": (call.get("response") or {}).get("status") if isinstance(call.get("response"), dict) else None,
        "reason": reason_of(call),
    }
    for key, actual in checks.items():
        if key in node and node[key] != actual:
            errors.append(f"{where}.{key}: {node[key]!r}, but trace line {line} has {actual!r}")
    if not any(t in (call.get("test") or "") for t in tests):
        errors.append(f"{where}: line {line} belongs to none of the tests of evidence.test")
    for key, path in (node.get("project") or {}).items():
        if eval_path(call["response"], path) != (node.get("expect") or {}).get(key):
            errors.append(f"{where}.expect.{key}: trace line {line} {path} = {eval_path(call['response'], path)!r}")
    if "key" in node and "legacy" in node:
        ex = next((e for e in case["evidence"].get("expectations", []) if e["line"] == line and node["key"] in e.get("project", {})), None)
        if ex is None or eval_path(call["response"], ex["project"][node["key"]]) != node["legacy"]:
            errors.append(f"{where}: the recorded {node['key']} at line {line} is not {node['legacy']!r}")


def check_evidence(case: dict) -> list[str]:
    ev, errors = case["evidence"], []
    calls, tests = trace(ev["trace"]), tests_of(ev)
    for line in ev["lines"]:
        if not (1 <= line <= len(calls)) or tests[0] not in calls[line - 1]["test"]:
            errors.append(f"evidence line {line}: not a call of the test «{tests[0][:40]}»")
    for line in ev.get("difference_lines", []):
        if not (1 <= line <= len(calls)) or not any(t in calls[line - 1]["test"] for t in tests):
            errors.append(f"difference line {line}: not a call of any test of evidence.test")
    covered = _check_expectations(case, calls, errors)
    for i, s in enumerate(case["when"]):
        if ("expect" in s or "expect_error" in s) and ("when", i) not in covered:
            errors.append(f"when[{i}] {s['do']}: expects something but has no evidence entry")
    for i, t in enumerate(case.get("then", [])):
        if ("then", i) not in covered:
            errors.append(f"then[{i}] {t['query']}: has no evidence entry")
    _check_legacy_actual(case, calls, tests, errors)
    errors += _check_references(case)
    errors += _check_variables(case)
    if not (any("expect" in s or "expect_error" in s for s in case["when"]) or case.get("then")):
        errors.append("the case checks nothing: no expect, expect_error or then")
    return errors


def _check_references(case: dict) -> list[str]:
    errors = []
    for call in case["evidence"].get("reference_calls", []):
        again = ref._cli(call["function"], call["args"])
        if again != call["result"]:
            errors.append(f"reference {call['function']}: estr_ref.py now answers {again}, the case recorded {call['result']}")
    return errors


def _check_variables(case: dict) -> list[str]:
    defined, errors = set(), []
    for i, s in enumerate(case["when"]):
        for v in re.findall(r"\$(\w+)", json.dumps(s.get("with", {}), ensure_ascii=False)):
            if v not in defined:
                errors.append(f"when[{i}] uses ${v} before a step saves it")
        if s.get("as") not in case["actors"]:
            errors.append(f"when[{i}]: actor {s.get('as')} is not declared")
        if s.get("save_as"):
            defined.add(s["save_as"])
    return errors
