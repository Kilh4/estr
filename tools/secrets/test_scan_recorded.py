#!/usr/bin/env python3
"""Self-test of scan_recorded.py: every leak shape the reviews found is seeded and must be reported; clean business data must not be.
Run: python tools/secrets/test_scan_recorded.py   (stdlib only)
"""
import base64, json, sys, tempfile, unittest
from pathlib import Path

sys.path.insert(0, str(Path(__file__).resolve().parent))
import scan_recorded as scan  # noqa: E402

JWT = "eyJhbGciOiJIUzI1NiJ9.eyJzdWIiOiIxMjMifQ.SflKxwRJSMeKKF2QT4fwpMeJf36"
B64_JSON = base64.b64encode(b'{"password":"hunter2"}').decode()
ZATCA_HASH = "jmFWKdK9aACrTApXm5Jc2pR6yQZ1T6HCAVBXuOTAi/M="

LEAKS = {
    "basic header": {"note": "Authorization: Basic YWRtaW46aHVudGVyMg=="},
    "basic lowercase in text (C1)": {"note": "sent basic YWRtaW46aHVudGVyMg== ok"},
    "bearer lowercase": {"note": "sent bearer abcdefgh12345 ok"},
    "JSON text in a string": {"body": '{"password":"hunter2","name":"Ali"}'},
    "escaped JSON text": {"body": '{\\"password\\":\\"hunter2\\"}'},
    "url-encoded body": {"body": "user=ali&password%3Dhunter2"},
    "bracketed key (C2)": {"note": "(Password): hunter2"},
    "bracketed token (C2)": {"note": "[token] = abc123"},
    "arabic password label": {"note": "كلمة المرور: hunter2"},
    "arabic secret label": {"note": "كلمة السر=hunter2"},
    "arabic secret code label": {"note": "الرمز السري : 998877"},
    "arabic verification code label": {"note": "رمز التحقق: 123456"},
    "percent-encoded key (C3)": {"note": "pass%77ord=hunter2"},
    "percent-encoded key and separator (C3)": {"note": "pass%77ord%3Dhunter2"},
    "userinfo": {"url": "postgres://app:s3cretPw@db.local:5432/estr"},
    "jwt": {"x": JWT},
    "base64 JSON": {"blob": B64_JSON},
    "random token": {"x": "qT7xZp3LmV9aRk2WcN8yHb5J"},
    "secret key holds a value": {"password": "p"},
    "new secret keys": {"accessKey": "AKIA1234567890ZZ"},
    "number under a secret key": {"pin": 1234},
    "broad key detector: unknown key with auth in it": {"authScheme": "digest"},
    "broad key detector: session word": {"sessionLabel": "abc"},
    "broad key detector: key with a long value": {"key": "this-value-is-much-longer-than-sixteen"},
    "broad key detector: unlisted 13-char value under key": {"key": "abcdefghijklm"},
    "broad key detector: unlisted 16-char value under key": {"key": "Abcdefghijklmn12"},
    "broad key detector: short unlisted value under key": {"key": "hunter2"},
    "R1: brackets inside the quotes around a key": {"note": '"(Password)": "hunter2"'},
    "R2: double-encoded = after an = in free text": {"note": "x=password%253Dhunter2"},
}
CLEAN = {
    "amounts and ids": {"amount": "1500.0000", "id": 17, "code": "03-CONC", "name": "مدير الاختبار", "createdAt": "2026-11-17T06:18:51.652Z"},
    "flags and counters": {"mustChangePassword": False, "pass": 4, "fail": 0, "passwordMinLength": 12, "tokenExpiry": 3600, "sessionCount": 3},
    "redacted values": {"password": "<redacted>", "csrfToken": "<redacted>", "note": "Authorization: <redacted>"},
    "allow-listed business key": {"key": "retention", "other": {"key": "CEM"}},
    "hashes under hash keys": {"invoiceHash": ZATCA_HASH, "pih": ZATCA_HASH, "reference": "qT7xZp3LmV9aRk2WcN8yHb5J"},
    "uuid and hex": {"note": "3f2b8c1e-9d4a-4e6b-8a1c-5d7e9f0a2b3c", "other": "9f86d081884c7d659a2feaa0c55ad015"},
    "plain words": {"note": "Basic information about the project", "arabic": "كلمة المرور يجب أن تكون طويلة"},
    "paths": {"path": "/api/screens/s5868202/records/12/fulfillment", "side": "credit"},
}


def findings(request: dict, path: str = "/api/x") -> list:
    line = json.dumps({"seq": 1, "test": "t", "method": "POST", "path": path, "request": request, "status": 200, "response": {}})
    with tempfile.TemporaryDirectory() as d:
        f = Path(d) / "t.jsonl"
        f.write_text(line + "\n", encoding="utf-8")
        out: list = []
        scan.scan_file(f, out)
        return out


class ScannerSelfTest(unittest.TestCase):
    def test_every_seeded_leak_is_found(self):
        for name, body in LEAKS.items():
            with self.subTest(name):
                self.assertTrue(findings(body), f"not detected: {name}")

    def test_seeded_leaks_in_a_path_are_found(self):
        for path in ("/api/x?q=password%3Dhunter2", "/api/x?pass%77ord=hunter2", "/api/x?token=abc123", "/api/x?note=(Password):%20hunter2"):
            with self.subTest(path):
                self.assertTrue(findings({}, path), f"not detected: {path}")

    def test_clean_business_data_is_not_flagged(self):
        for name, body in CLEAN.items():
            with self.subTest(name):
                self.assertEqual(findings(body, "/api/x?month=2026-01"), [], f"false positive: {name}")

    def test_allow_list_is_exactly_what_the_real_traces_hold(self):
        held = set()

        def walk(v):
            if isinstance(v, dict):
                for k, x in v.items():
                    if k == "key" and isinstance(x, str) and x not in ("", scan.RED):
                        held.add(x)
                    walk(x)
            elif isinstance(v, list):
                for x in v:
                    walk(x)

        root = Path(__file__).resolve().parents[2] / "golden" / "_recorded"
        for f in sorted(root.rglob("*.jsonl")):
            for line in f.read_text(encoding="utf-8").splitlines():
                if line.strip():
                    walk(json.loads(line))
        walk(json.loads((root / "index.json").read_text(encoding="utf-8")))
        self.assertEqual(held, set(scan.ALLOWED_BUSINESS["key"]))

    def test_exit_code_is_nonzero_on_a_bad_tree_and_zero_on_a_clean_one(self):
        with tempfile.TemporaryDirectory() as d:
            (Path(d) / "a.jsonl").write_text(json.dumps({"seq": 1, "request": {"password": "x"}}) + "\n", encoding="utf-8")
            self.assertEqual(scan.main([d]), 1)
            (Path(d) / "a.jsonl").write_text(json.dumps({"seq": 1, "request": {"password": "<redacted>"}}) + "\n", encoding="utf-8")
            self.assertEqual(scan.main([d]), 0)


if __name__ == "__main__":
    unittest.main(verbosity=2)
