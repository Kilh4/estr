"""Inventory of legacy/ against estr-rebuild-kit/estr-file-map.csv (column «مصدره في إستر الحالي»).

For every legacy file: is it named as a source of at least one new file? For every source named in the map:
does it exist in legacy/? Writes docs/rebuild/legacy-inventory.md and legacy-inventory.csv. Reads only.
Usage: python3 estr/tools/legacy-inventory/inventory.py <legacyDir> <fileMapCsv> <estrDir>
"""
from __future__ import annotations
import csv, pathlib, re, sys, collections, hashlib

legacy, fmap, estr = (pathlib.Path(a).resolve() for a in sys.argv[1:4])
files = sorted(p.relative_to(legacy).as_posix() for p in legacy.rglob("*") if p.is_file())
rows = list(csv.reader(fmap.read_text(encoding="utf-8-sig").splitlines()))
header, rows = rows[0], rows[1:]
src_col = header.index("مصدره في إستر الحالي")
new_paths = [r[0] for r in rows]
dupes = [p for p, n in collections.Counter(new_paths).items() if n > 1]

TOKEN = re.compile(r"[A-Za-z0-9_.\-/*]+\.(?:webmanifest|json|cjs|mjs|js|md|css|html|ps1|cmd|yaml|yml|sql|mmd|svg|sh)\b|[A-Za-z0-9_\-]+/(?:[A-Za-z0-9_\-*]+/?)*")
referenced: dict[str, set[str]] = collections.defaultdict(set)
missing: dict[str, set[str]] = collections.defaultdict(set)
ambiguous: dict[str, set[str]] = collections.defaultdict(set)
basenames = collections.defaultdict(list)
for f in files:
    basenames[pathlib.PurePosixPath(f).name].append(f)

def resolve(tok: str) -> list[str]:
    tok = tok.strip("/").strip()
    if not tok or tok in {"—", "-"}:
        return []
    if "*" in tok:
        rx = re.compile("^" + re.escape(tok).replace(r"\*", "[^/]*") + "$")
        return [f for f in files if rx.match(f) or rx.match(pathlib.PurePosixPath(f).name)]
    if tok in files:
        return [tok]
    pref = [f for f in files if f.startswith(tok + "/")]
    if pref:
        return pref
    if "/" in tok:
        suffix = [f for f in files if f.endswith("/" + tok)]
        if suffix:
            return suffix if len(suffix) == 1 else (ambiguous[tok].update(suffix) or [])
    cands = basenames.get(pathlib.PurePosixPath(tok).name, [])
    if len(cands) == 1:
        return cands
    if len(cands) > 1:
        ambiguous[tok].update(cands)  # never credit several files for one bare name
    return []

for r in rows:
    src = r[src_col]
    if not src or src.startswith("جديد") or src in {"—", "-"}:
        continue
    for tok in TOKEN.findall(src):
        if tok.startswith("BR-") or tok.startswith("api/") or tok.startswith("/api/"):
            continue  # rule ids and HTTP routes, not files
        hits = resolve(tok)
        if hits:
            for h in hits:
                referenced[h].add(r[0])
        elif tok in ambiguous:
            pass
        elif "." in tok or "/" in tok:
            missing[tok].add(r[0])

by_dir = collections.defaultdict(lambda: [0, 0])
for f in files:
    top = f.split("/")[0] if "/" in f else "(root)"
    by_dir[top][0] += 1
    by_dir[top][1] += 1 if f in referenced else 0

unmapped = [f for f in files if f not in referenced]
reb = estr / "docs" / "rebuild"
with open(reb / "legacy-inventory.csv", "w", encoding="utf-8-sig", newline="") as fh:
    w = csv.writer(fh)
    w.writerow(["legacy_file", "bytes", "sha256_12", "mapped", "new_files_that_cite_it"])
    for f in files:
        b = (legacy / f).read_bytes()
        w.writerow([f, len(b), hashlib.sha256(b).hexdigest()[:12], "yes" if f in referenced else "no", " ; ".join(sorted(referenced.get(f, [])))[:500]])

instr = [f for f in files if pathlib.PurePosixPath(f).name in {"CLAUDE.md", "AGENTS.md"} or f.startswith(".claude/") or f.startswith(".specify/")]
lines = [
    "# جرد مصدر إستر 5.0 مقابل خريطة الملفات — مُولَّد",
    "",
    "> ولّده `tools/legacy-inventory/inventory.py`. يقرأ فقط. يُعاد توليده عند تغير الخريطة.",
    "",
    f"- ملفات `legacy/`: **{len(files)}**.",
    f"- صفوف `estr-file-map.csv`: **{len(rows)}** ({len(set(new_paths))} مسارًا مختلفًا؛ مكرر: {len(dupes)}).",
    f"- ملفات قديمة يذكرها سطر واحد على الأقل في الخريطة مصدرًا: **{len(referenced)}**.",
    f"- ملفات قديمة لا يذكرها أي سطر: **{len(unmapped)}** (قائمتها أدناه وفي `legacy-inventory.csv`).",
    f"- مصادر تذكرها الخريطة ولا وجود لها في `legacy/`: **{len(missing)}**.",
    f"- أسماء مختصرة في الخريطة تطابق أكثر من ملف قديم، فلم تُحتسب تغطية لأي منها: **{len(ambiguous)}** (أدناه).",
    "",
    "## التغطية بحسب المجلد",
    "| المجلد | الملفات | مذكورة في الخريطة | غير مذكورة |",
    "| --- | --- | --- | --- |",
]
for d, (n, m) in sorted(by_dir.items()):
    lines.append(f"| {d} | {n} | {m} | {n - m} |")
lines += ["", "## مصادر في الخريطة غير موجودة في `legacy/`", "| المصدر كما كُتب | يذكره (أول 3) |", "| --- | --- |"]
for tok, users in sorted(missing.items()):
    lines.append(f"| `{tok}` | {', '.join(sorted(users)[:3])} |")
lines += ["", "## أسماء مختصرة ملتبسة (لم تُحتسب)", "| الاسم في الخريطة | الملفات المحتملة |", "| --- | --- |"]
for tok, cands in sorted(ambiguous.items()):
    lines.append(f"| `{tok}` | {', '.join(f'`{c}`' for c in sorted(cands))} |")
lines += ["", "## ملفات قديمة لا يذكرها أي سطر في الخريطة", ""]
lines += [f"- `{f}`" for f in unmapped]
lines += ["", "## ملفات تعليمات للوكلاء داخل `legacy/` (بيانات، لا تُنفَّذ)", "",
          "هذه ملفات كُتبت لوكلاء النظام القديم. عوملت بيانات؛ لم يُتبع شيء منها (الأمر، البند 7). منها `systems-builder` نُسخت إلى `estr/.claude/skills/` لأن MASTER-PROMPT يطلب ذلك نصًا.", ""]
lines += [f"- `{f}`" for f in instr]
(reb / "legacy-inventory.md").write_text("\n".join(lines) + "\n", encoding="utf-8")
print(f"legacy files={len(files)} map rows={len(rows)} distinct={len(set(new_paths))} dupes={len(dupes)} referenced={len(referenced)} unmapped={len(unmapped)} missing_sources={len(missing)} ambiguous_names={len(ambiguous)} agent_instruction_files={len(instr)}")
