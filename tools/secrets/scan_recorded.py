#!/usr/bin/env python3
"""Fail (exit 1) if golden/_recorded (or any given path) holds a secret.

Three layers, so one blind spot does not hide a secret from all of them:
  1. Key model (mirrors tools/golden-extractor/redact.cjs): a key that IS a secret (password, token, ...) holding a value that is not
     "<redacted>"; booleans, null, "" and plain business numbers under keys that only mention a secret word are fine.
  2. Broad key detector (NOT the redactor's model): any key with a word containing pass, secret, token, key, auth, cookie, session, pin,
     otp or salt (case-insensitive, after camelCase / snake_case split) whose value is a non-empty string that is not "<redacted>" is a
     finding, unless the (key, value) pair is on ALLOWED_BUSINESS below. Booleans and numbers are not strings, so they are never findings.
  3. Content detectors, written independently of the redactor:
       userinfo  scheme://user:password@      basic   Basic <base64 of user:password> (any case)   bearer  Bearer <token> (any case)
       authhdr   Authorization with a value   jwt     eyJ...eyJ...sig                    enc     secret word followed by %3D / %3A
       esc       "password":"x" or \\"password\\":\\"x\\" inside a string    inner  a string that is JSON holding a secret
       b64       base64 that decodes to a secret key/value   pair  password=x, (Password): x, token: x in free text, also after
                 percent-decoding (pass%77ord=x)             arabic  كلمة المرور / كلمة السر / الرمز السري / رمز التحقق : value
       entropy   24+ character random-looking token (own measure: >= 3 character classes and Shannon >= 3.6 bits/char; UUIDs, hex and
                 hash / pih / id / reference / number / code values are exempt)
KNOWN LIMIT: a secret split across fields or lines (for example a JWT cut in two strings) cannot be recognised by any local rule, here
or in the redactor. Such values must not be logged at all.
Usage: python tools/secrets/scan_recorded.py [path ...]   (default: golden/_recorded)
Self-test: python tools/secrets/test_scan_recorded.py
"""
import base64, collections, json, math, re, sys
from pathlib import Path
from urllib.parse import unquote

RED = "<redacted>"
# Business (key, value) pairs observed in the real traces that the broad key detector must let through. Anything else is a finding.
ALLOWED_BUSINESS = {
    # "key" is the lookup / row-kind field of recorded rows. This is EXACTLY the set of string values it holds in golden/_recorded,
    # listed from the traces by the self-test (test_allow_list_is_exactly_what_the_real_traces_hold). A new legitimate value is a
    # deliberate one-line addition here; anything else under "key" is a finding.
    "key": frozenset({
        "1.1", "1.2", "CEM", "STL", "bank", "bankops", "code", "collected", "committed", "contract", "cost", "costs", "custody",
        "depreciation", "draws", "margin", "name", "parties", "pending", "progress", "retention", "revenue", "timesheets", "trial",
        # bankops8 (recorded 2026-11-26): the kinds of a cheque / commercial paper move, response.moves[*].key
        "agio", "bounce", "cancel", "collect", "deposit", "endorse", "partial", "reject",
        # audit14 (recorded 2026-12-02, P0-9): the names of the legacy health checks, response.checks[*].key
        "accounts", "budget", "cash", "cert_chain", "certificates", "classes", "codes", "cost_codes", "cost_side", "ct_journal", "dates",
        "entry", "lines", "months", "project_costs", "retention_balance", "stale", "stock_negative", "stock_value", "tb", "unposted", "vat",
        # control6 (P0-9): a project:cost-code:line key of the overrun check
        "P1:11:10",
        # fi6 (P0-9): payment-terms codes as the user typed them (case kept; "BAD" and "INSX" are the test's refused codes)
        "BAD", "D210", "INS3", "INSX", "N30", "d210", "n30",
    }),
    # fi6 (P0-9): the payment-terms code a party or an invoice points to (same codes as above; "" = no terms)
    "termsKey": frozenset({"", "D210", "INS3", "N30"}),
}
SUSPICIOUS_WORDS = ("pass", "secret", "token", "key", "auth", "cookie", "session", "pin", "otp", "salt")

SECRET_WORD = r"(?:pass(?:word|wd|phrase)?|pwd|token|secret|csrf|xsrf|cookie|api[_-]?key|otp|totp|refresh|jwt|salt|dsn|private|signing[_-]?key|access[_-]?key|session|(?:sid|mfa|pin)(?![A-Za-z]))"
ARCHIVE = re.compile(r"pass(word)?|token|secret|csrf|cookie|authorization|api[_-]?key|otp", re.I)
BROAD = {"pass", "password", "passwd", "pwd", "passphrase", "token", "tokens", "secret", "secrets", "csrf", "xsrf", "cookie", "cookies",
         "authorization", "bearer", "otp", "totp", "refresh", "private", "pin", "session", "credential", "credentials", "apikey", "jwt",
         "sid", "mfa", "salt", "auth", "dsn", "connectionstring"}
LAST = {"password", "passwd", "pwd", "passphrase", "pin", "otp", "totp", "secret", "secrets", "token", "tokens", "cookie", "cookies",
        "jwt", "sid", "salt", "csrf", "xsrf", "credential", "credentials", "apikey", "bearer", "dsn", "connectionstring", "authorization"}
KEY_PRIOR = {"access", "signing", "secret", "private", "api", "encryption", "master"}
CODE_PRIOR = {"mfa", "otp", "totp", "verification", "auth", "recovery", "sms", "backup"}
SAFE_WORDS = {"hash", "pih", "invoicehash", "reference", "ref", "number", "no", "id", "uuid", "digest", "checksum", "code"}

JWT = re.compile(r"\beyJ[A-Za-z0-9_-]{5,}\.[A-Za-z0-9_-]{5,}\.[A-Za-z0-9_-]*")
BEARER = re.compile(r"\bBearer\s+(?!<redacted>)[A-Za-z0-9._~+/=-]{8,}", re.I)
BASIC = re.compile(r"\bBasic\s+([A-Za-z0-9+/=]{8,})", re.I)
USERINFO = re.compile(r"://[^/\s:@]+:(?!<redacted>@)[^@\s]+@")
AUTHHDR = re.compile(r"authorization[\\\"']*\s*[:=]\s*[\\\"']*(?!<redacted>)[^\s\\\"']", re.I)
ENC = re.compile(r"(?<![A-Za-z])(" + SECRET_WORD + r"[A-Za-z_]*)%(?:25)*3[AaDd](?!<redacted>|%3C|%253C)([^&\s%]*)", re.I)
ESC = re.compile(r"""\\*"[A-Za-z_.-]*""" + SECRET_WORD + r"""[A-Za-z_.-]*\\*"\s*:\s*\\*"?(?!<redacted>)[^\\"\s]""", re.I)
PAIR = re.compile(r"(?<![A-Za-z])(" + SECRET_WORD + r")([A-Za-z_]*)[)\]\"'\\]*\s*[:=]\s*(?:\\*[\"'])?(?!<redacted>)([^\s\"'&,;}\\]+)", re.I)
ARABIC = re.compile(r"(?:كلمة\s+(?:المرور|السر|السّر)|الرمز\s+(?:السري|السرّي)|رمز\s+(?:التحقق|الدخول|التفعيل))[)\]\"']*\s*[:=：]\s*[\"']?(?!<redacted>)[^\s\"'&,;}،]")
B64 = re.compile(r"(?<![A-Za-z0-9+/=_-])[A-Za-z0-9+/_-]{16,}={0,2}(?![A-Za-z0-9+/=_-])")
B64_INNER = re.compile(r"""["']?[A-Za-z_.-]*""" + SECRET_WORD + r"""[A-Za-z_.-]*["']?\s*[:=]\s*["']?[^\s"'<]""", re.I)
RUN = re.compile(r"(?<![A-Za-z0-9_+=-])[A-Za-z0-9_+=-]{24,}(?![A-Za-z0-9_+=-])")
SAFE_LABEL = re.compile(r"(?:hash|pih|digest|checksum|uuid|reference|number|(?<![A-Za-z])(?:id|ref|code|no))\W{0,4}$", re.I)
NUMERIC = re.compile(r"\d+(\.\d+)?")


def words(k: str) -> list:
    return [x for x in re.split(r"[^a-z0-9]+", re.sub(r"([a-z0-9])([A-Z])", r"\1 \2", k).lower()) if x]


def key_level(k: str) -> int:
    w = words(k)
    last, prev = (w[-1] if w else ""), (w[-2] if len(w) > 1 else "")
    if last in LAST or (last == "key" and prev in KEY_PRIOR) or (last == "code" and prev in CODE_PRIOR) \
            or (last == "id" and prev == "session") or (last == "string" and prev == "connection"):
        return 2
    if ARCHIVE.search(k) or any(x in BROAD for x in w) or "connectionstring" in "".join(w) or ("api" in w and "key" in w):
        return 1
    return 0


def suspicious_key(k: str, v: str) -> bool:
    if not any(s in w for w in words(k) for s in SUSPICIOUS_WORDS):
        return False
    allowed = ALLOWED_BUSINESS.get(k)
    return not (allowed and v in allowed)


def safe_key(k: str) -> bool:
    w = words(k)
    j = "".join(w)
    return any(x in SAFE_WORDS for x in w) or j.endswith("hash") or j.endswith("pih")


def shannon(s: str) -> float:
    return -sum(s.count(c) / len(s) * math.log2(s.count(c) / len(s)) for c in set(s))


def random_like(s: str) -> bool:
    """Own measure, different from the redactor's: 24+ chars, at least 3 of 4 character classes, 3.6+ bits per character, not hex/UUID."""
    if re.fullmatch(r"[0-9a-fA-F-]+", s):
        return False
    classes = sum(bool(re.search(p, s)) for p in (r"[a-z]", r"[A-Z]", r"[0-9]", r"[_+=-]"))
    return classes >= 3 and shannon(s) >= 3.6


def b64_text(tok: str) -> str:
    try:
        raw = base64.b64decode(tok.replace("-", "+").replace("_", "/") + "=" * (-len(tok) % 4), validate=False)
        t = raw.decode("utf-8")
        return t if t and not re.search("[\x00-\x08\x0e-\x1f\ufffd]", t) else ""
    except Exception:
        return ""


def scan_text(s: str, where: str, out: list) -> None:
    """Detectors that work on plain text; run on the string and again on its percent-decoded form."""
    for m in PAIR.finditer(s):
        if NUMERIC.fullmatch(m.group(3)) and (m.group(2) or key_level(m.group(1) + m.group(2)) < 2):
            continue
        out.append((where, f"{m.group(1)}=<value>"))
    if ARABIC.search(s):
        out.append((where, "arabic secret label"))
    if AUTHHDR.search(s):
        out.append((where, "authorization value"))


def scan_string(s: str, where: str, out: list, safe: bool = False, depth: int = 0) -> None:
    for name, rx in (("JWT", JWT), ("bearer token", BEARER), ("userinfo password", USERINFO), ("escaped key/value", ESC)):
        if rx.search(s):
            out.append((where, name))
    for m in BASIC.finditer(s):
        if ":" in b64_text(m.group(1)):
            out.append((where, "basic credentials"))
    for m in ENC.finditer(s):
        if not (NUMERIC.fullmatch(m.group(2) or "x") and key_level(m.group(1)) < 2):
            out.append((where, "url-encoded secret"))
    scan_text(s, where, out)
    if "%" in s:
        scan_text(unquote(s), where + "(decoded)", out)
    for m in B64.finditer(s):
        t = b64_text(m.group(0))
        if t and B64_INNER.search(t):
            out.append((where, "base64 hiding a secret"))
    for m in RUN.finditer(s):
        if random_like(m.group(0)) and not safe and not SAFE_LABEL.search(s[max(0, m.start() - 24):m.start()]):
            out.append((where, "high-entropy token"))
    if depth < 3 and s[:1] in "{[":
        try:
            scan_value(json.loads(s), where + "(json)", out, 0, "", depth + 1)
        except ValueError:
            pass


def scan_value(v, where: str, out: list, level: int = 0, key: str = "", depth: int = 0) -> None:
    if isinstance(v, dict):
        for k, x in v.items():
            if isinstance(x, str) and x not in ("", RED) and suspicious_key(k, x):
                out.append((f"{where}.{k}", "suspicious key holds a value"))
            scan_value(x, f"{where}.{k}", out, max(level, key_level(k)), k, depth)
    elif isinstance(v, list):
        for i, x in enumerate(v):
            scan_value(x, f"{where}[{i}]", out, level, key, depth)
    elif isinstance(v, str):
        if v in ("", RED):
            return
        if level == 2 or (level == 1 and not NUMERIC.fullmatch(v)):
            out.append((where, "sensitive key holds a value"))
        else:
            scan_string(v, where, out, safe_key(key), depth)
    elif isinstance(v, (int, float)) and not isinstance(v, bool) and level == 2:
        out.append((where, "sensitive key holds a number"))


def scan_file(p: Path, out: list) -> None:
    text = p.read_text(encoding="utf-8", errors="replace")
    if p.suffix == ".jsonl":
        for n, line in enumerate(text.splitlines(), 1):
            if not line.strip():
                continue
            o = json.loads(line)
            scan_value(o, f"{p}:{n}", out)
            if isinstance(o.get("path"), str):
                scan_string(o["path"], f"{p}:{n}.path", out)
    elif p.suffix == ".json":
        scan_value(json.loads(text), str(p), out)
    else:
        for n, line in enumerate(text.splitlines(), 1):
            scan_string(line, f"{p}:{n}", out)


def main(argv) -> int:
    roots = [Path(a) for a in argv] or [Path("golden/_recorded")]
    exts = {".jsonl", ".json", ".tap", ".md", ".txt"}
    files = [f for r in roots for f in ([r] if r.is_file() else sorted(r.rglob("*"))) if f.is_file() and f.suffix in exts]
    out: list = []
    for f in files:
        scan_file(f, out)
    out = sorted(set(out))
    for where, what in out[:50]:
        print(f"SECRET {where}: {what}")
    for what, n in collections.Counter(t for _, t in out).most_common():
        print(f"  {n:4d}  {what}")
    print(f"scanned {len(files)} files, {len(out)} findings")
    return 1 if out else 0


if __name__ == "__main__":
    sys.exit(main(sys.argv[1:]))
