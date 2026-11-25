"""Validate every legacy catalog screen strictly against its own schema (no skipping, no loosening)."""
import csv
import json
import re
import sys
from collections import Counter
from pathlib import Path

from jsonschema import Draft202012Validator

SCREENS = Path(__file__).resolve().parents[2] / "contracts" / "screens"
CATALOG = SCREENS / "_legacy-catalog"
REBUILD = SCREENS.parents[1] / "docs" / "rebuild"
FLOOR = 978  # the legacy catalog size; losing files must stay loud even if the CSV is edited


def expected_from_reports():
    """Count and tier split from the generated tier table, cross-checked with catalog-tiers.md."""
    with (REBUILD / "catalog-tiers.csv").open(encoding="utf-8-sig", newline="") as handle:
        rows = list(csv.DictReader(handle))
    tiers = Counter(row["tier"] for row in rows)
    text = (REBUILD / "catalog-tiers.md").read_text(encoding="utf-8")
    total = re.search(r"\*\*المجموع\*\* \| \| \*\*(\d+)\*\* \| \*\*(\d+)\*\* \| \*\*(\d+)\*\*", text)
    if not total:
        raise SystemExit("FAIL catalog-tiers.md: totals row not found")
    md = dict(zip("ABC", map(int, total.groups())))
    if md != {k: tiers.get(k, 0) for k in "ABC"}:
        raise SystemExit(f"FAIL tier counts differ: csv {dict(tiers)} vs md {md}")
    return len(rows), {row["legacy_id"]: (row["module"], row["tier"]) for row in rows}


def check_file(path, validator, index):
    rel = path.relative_to(CATALOG)
    try:
        screen = json.loads(path.read_text(encoding="utf-8"))
    except ValueError as error:
        return [f"{rel}: invalid JSON: {error}"]
    errors = [f"{rel}: {'/'.join(map(str, e.absolute_path))}: {e.message[:120]}"
              for e in validator.iter_errors(screen)]
    if errors or not isinstance(screen, dict) or not isinstance(screen.get("legacy"), dict):
        return errors or [f"{rel}: legacy must be an object"]
    legacy_id, module = screen["legacy"]["id"], screen["module"]
    if path.name != f"{legacy_id}.screen.json":
        errors.append(f"{rel}: file name must match legacy.id")
    if path.parent.name != module:
        errors.append(f"{rel}: folder must match module")
    if screen["id"] != f"legacy.{module}.{legacy_id}":
        errors.append(f"{rel}: id must be legacy.<module>.<legacy id>")
    if index.get(legacy_id) != (module, screen["tier"]):
        errors.append(f"{rel}: module/tier disagree with catalog-tiers.csv")
    return errors


def main():
    schema = json.loads((SCREENS / "legacy-screen.schema.json").read_text(encoding="utf-8"))
    Draft202012Validator.check_schema(schema)
    validator = Draft202012Validator(schema)
    expected, index = expected_from_reports()
    paths = sorted(CATALOG.glob("*/*.screen.json"))
    failures = [e for path in paths for e in check_file(path, validator, index)]
    print(f"legacy catalog: {len(paths)} files, {len(failures)} failures (reports list {expected})")
    for line in failures[:50]:
        print("FAIL", line)
    if failures or len(paths) != expected or expected < FLOOR:
        sys.exit(f"expected {expected} files (floor {FLOOR}) with 0 failures")


if __name__ == "__main__":
    main()
