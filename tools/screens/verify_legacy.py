"""Validate every legacy catalog screen strictly against its own schema (no skipping, no loosening), and fail on a stale catalog.

Stale: a field or column whose `name` is not what docs/glossary.md gives its Arabic label TODAY (exact match, the rule of
tools/catalog-converter/convert.ts, implemented here a second time). A glossary edit without re-running the converter fails here.
Usage: python tools/screens/verify_legacy.py [--glossary PATH]   (the option exists for the self-check of this rule)
"""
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
GLOSSARY = SCREENS.parents[1] / "docs" / "glossary.md"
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


def glossary_names(path):
    """Arabic term -> field name (lower camel of the Code column), as convert.ts reads docs/glossary.md."""
    names = {}
    for line in path.read_text(encoding="utf-8").splitlines():
        cells = [c.strip() for c in line.split("|")]
        if len(cells) >= 4 and cells[1] and cells[2] and not cells[1].startswith("---") and cells[1] != "العربي":
            if not re.fullmatch(r"[A-Z][A-Za-z0-9]*", cells[2]):
                raise SystemExit(f"FAIL glossary: code {cells[2]!r} for {cells[1]!r} is not PascalCase")
            names[cells[1]] = cells[2][0].lower() + cells[2][1:]
    return names


def stale_names(screen, names, rel):
    out = []
    for tab in screen.get("tabs", []):
        fields = [f for sec in tab.get("sections", []) for f in sec.get("fields", [])]
        fields += [c for grid in tab.get("grids", []) for c in grid.get("columns", [])]
        for f in fields:
            want = names.get((f.get("label") or {}).get("ar"))
            if f.get("name") != want:
                out.append(f"{rel}: field «{f['label']['ar']}» is named {f.get('name')!r}, the glossary gives {want!r} (stale catalog: re-run convert.ts)")
    return out


def check_file(path, validator, index, names):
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
    return errors + stale_names(screen, names, rel)


def main():
    schema = json.loads((SCREENS / "legacy-screen.schema.json").read_text(encoding="utf-8"))
    Draft202012Validator.check_schema(schema)
    validator = Draft202012Validator(schema)
    expected, index = expected_from_reports()
    paths = sorted(CATALOG.glob("*/*.screen.json"))
    glossary = Path(sys.argv[sys.argv.index("--glossary") + 1]) if "--glossary" in sys.argv else GLOSSARY
    names = glossary_names(glossary)
    failures = [e for path in paths for e in check_file(path, validator, index, names)]
    print(f"legacy catalog: {len(paths)} files, {len(failures)} failures (reports list {expected})")
    for line in failures[:50]:
        print("FAIL", line)
    if failures or len(paths) != expected or expected < FLOOR:
        sys.exit(f"expected {expected} files (floor {FLOOR}) with 0 failures")


if __name__ == "__main__":
    main()
