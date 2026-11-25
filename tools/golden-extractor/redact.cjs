'use strict';
// One redaction rule for everything the golden extractor writes (AGENTS.md: no secret in a file, a log or a commit).
// Used by record.cjs while recording and by scrub.cjs on files already on disk, so both always agree.
// tools/secrets/scan_recorded.py checks the result with its own, independent detectors.
//
// KEYS. secretLevel(key) classifies a key by its words (camelCase / snake_case / kebab-case split):
//   2 = the key IS a secret value: last word is password, passwd, pwd, passphrase, pin, otp, totp, secret, token, cookie, jwt, sid, salt,
//       csrf, xsrf, credential(s), apikey, bearer, dsn, authorization, connectionString; or key/code qualified as accessKey, signingKey,
//       secretKey, privateKey, apiKey, ... / mfaCode, otpCode, verificationCode, recoveryCode, ...; or sessionId.
//       Everything below it (strings and numbers) becomes "<redacted>".
//   1 = the key merely mentions a secret word (passwordPolicy, tokenExpiry, sessionCount, mfa, auth, the archive regex, ...).
//       Strings below it become "<redacted>" except plain numbers written as text; JSON numbers stay (they are business values).
//   0 = anything else. A bare "code" or "key" is level 0 (accounting codes, lookup keys).
//   Booleans, null and "" are never changed.
// TEXT. In any string: Authorization header values to end of line, JWTs, Bearer tokens, Basic credentials that decode to user:password,
//   scheme://user:password@ userinfo, key=value / "key":"value" pairs (also escaped \"key\":\"value\" and URL-encoded key%3Dvalue),
//   base64 that decodes to such a pair, and 32+ character high-entropy non-hex tokens (UUIDs, hex ids and hashes under hash / pih /
//   reference / number / id / code keys or labels are exempt).
// Amounts, ids, names, dates and statuses are never keys of level 1 or 2, so nothing a golden case reads is touched.
// KNOWN LIMIT: a secret split across fields or lines (a JWT cut into two strings, a password spread over two keys) cannot be recognised
//   by any local rule. Neither this redactor nor tools/secrets/scan_recorded.py detects it; do not log such values at all.

const REDACTED = '<redacted>';
const ARCHIVE = /pass(word)?|token|secret|csrf|cookie|authorization|api[_-]?key|otp/i;
const BROAD = new Set(['pass', 'password', 'passwd', 'pwd', 'passphrase', 'token', 'tokens', 'secret', 'secrets', 'csrf', 'xsrf', 'cookie',
  'cookies', 'authorization', 'bearer', 'otp', 'totp', 'refresh', 'private', 'pin', 'session', 'credential', 'credentials', 'apikey', 'jwt',
  'sid', 'mfa', 'salt', 'auth', 'dsn', 'connectionstring']);
const LAST = new Set(['password', 'passwd', 'pwd', 'passphrase', 'pin', 'otp', 'totp', 'secret', 'secrets', 'token', 'tokens', 'cookie',
  'cookies', 'jwt', 'sid', 'salt', 'csrf', 'xsrf', 'credential', 'credentials', 'apikey', 'bearer', 'dsn', 'connectionstring', 'authorization']);
const KEY_PRIOR = new Set(['access', 'signing', 'secret', 'private', 'api', 'encryption', 'master']);
const CODE_PRIOR = new Set(['mfa', 'otp', 'totp', 'verification', 'auth', 'recovery', 'sms', 'backup']);
const SAFE_WORDS = new Set(['hash', 'pih', 'invoicehash', 'reference', 'ref', 'number', 'no', 'id', 'uuid', 'digest', 'checksum', 'code']);

const words = key => String(key).replace(/([a-z0-9])([A-Z])/g, '$1 $2').toLowerCase().split(/[^a-z0-9]+/).filter(Boolean);

function secretLevel(key) {
  const w = words(key), last = w[w.length - 1] || '', prev = w[w.length - 2] || '';
  if (LAST.has(last) || (last === 'key' && KEY_PRIOR.has(prev)) || (last === 'code' && CODE_PRIOR.has(prev))
    || (last === 'id' && prev === 'session') || (last === 'string' && prev === 'connection')) return 2;
  if (ARCHIVE.test(key) || w.some(x => BROAD.has(x)) || w.join('').includes('connectionstring') || (w.includes('api') && w.includes('key'))) return 1;
  return 0;
}
const isSensitiveKey = key => secretLevel(key) > 0;
function isSafeContext(key) {
  const w = words(key), j = w.join('');
  return w.some(x => SAFE_WORDS.has(x)) || j.endsWith('hash') || j.endsWith('pih');
}

const KEYWORDS = 'pass(?:word)?|passwd|pwd|token|secret|csrf|xsrf|cookie|api[_-]?key|otp|totp|refresh|private|pin|session|jwt|sid|mfa|salt|auth'
  + '|dsn|connection[_-]?string|(?:access|signing|secret|private|encryption|master)[_-]?key|(?:recovery|mfa|otp|verification|auth|totp|sms|backup)[_-]?code';
const JWT = /\beyJ[A-Za-z0-9_-]{5,}\.[A-Za-z0-9_-]{5,}\.[A-Za-z0-9_-]*/g;
const AUTH_HEADER = /\b((?:proxy-)?authorization)(\\*["']?\s*[:=]\s*\\*["']?)[^\r\n"'\\]*/gi;
const BEARER_BASIC = /\b(Bearer|Basic)\s+(?!<redacted>)([A-Za-z0-9._~+/=-]{8,})/gi;
const USERINFO = /\b([a-z][a-z0-9+.-]*:\/\/)[^/\s:@"']+:(?!<redacted>@)[^@\s"'/]+@/gi;
// key, optional (escaped) quote and closing bracket, ":" or "=" or URL-encoded %3D / %3A, optional (escaped) quote, value
const SEP = String.raw`((?:\\+["']|["']|[)\]])*\s*(?::|=|%(?:25)*3[AaDd])\s*)`;
const TAIL = String.raw`((?:\\+["']|["']|%(?:25)*22)?)(?!<redacted>)((?:(?!%26)[^\s"'&,;}\\])+)`;
const pairRegex = key => new RegExp(String.raw`(^|[\s?&;,{(\["'\\%=])(${key})` + SEP + TAIL, 'gi');
const PAIR = pairRegex(`[A-Za-z0-9_.-]*(?:${KEYWORDS})[A-Za-z0-9_.-]*`);
// keys with percent-encoded letters (pass%77ord=...): judged after decoding, written back with their original encoding
const PCT_KEY = '(?:[A-Za-z0-9_.-]|%[0-9A-Fa-f]{2})';
const PAIR_PCT = pairRegex(`${PCT_KEY}*%[0-9A-Fa-f]{2}${PCT_KEY}*`);
// Arabic labels: كلمة المرور / كلمة السر / الرمز السري / رمز التحقق followed by : or = and a value (any value, digits included)
const ARABIC = /((?:كلمة\s+(?:المرور|السر|السّر)|الرمز\s+(?:السري|السرّي)|رمز\s+(?:التحقق|الدخول|التفعيل))[)\]"']*\s*[:=：]\s*)(["']?)(?!<redacted>)([^\s"'&,;}،]+)/g;
const B64 = /(?<![A-Za-z0-9+/=_-])[A-Za-z0-9+/_-]{16,}={0,2}(?![A-Za-z0-9+/=_-])/g;
const LONG_TOKEN = /(?<![A-Za-z0-9_+=-])[A-Za-z0-9_+-]{32,}={0,2}(?![A-Za-z0-9_+=-])/g;
const SAFE_LABEL = /(?:hash|pih|digest|checksum|uuid|reference|number|(?<![A-Za-z])(?:id|ref|code|no))\W{0,4}$/i;
const NUMERIC = /^\d+(\.\d+)?$/;

function entropy(s) {
  const n = {}; for (const c of s) n[c] = (n[c] || 0) + 1;
  return -Object.values(n).reduce((a, k) => a + (k / s.length) * Math.log2(k / s.length), 0);
}
const looksLikeToken = s => !/^[0-9a-fA-F-]+$/.test(s) && /[A-Za-z]/.test(s) && /[0-9]/.test(s) && entropy(s) >= 4.0;

const decodeB64 = t => { try { return Buffer.from(t.replace(/-/g, '+').replace(/_/g, '/'), 'base64').toString('utf8'); } catch { return ''; } };
const printable = t => t.length > 0 && !/[\x00-\x08\x0e-\x1f\ufffd]/.test(t);

function redactPairs(s) {
  const judge = (m, pre, key, sep, quote, value) => {
    const level = secretLevel(safeDecode(key));
    if (level === 0 || (level < 2 && NUMERIC.test(value))) return m;
    return `${pre}${key}${sep}${quote}${REDACTED}`;
  };
  return s.replace(PAIR, judge).replace(PAIR_PCT, judge).replace(ARABIC, (m, label, quote) => `${label}${quote}${REDACTED}`);
}

function redactString(s, opts = {}) {
  let out = s.replace(AUTH_HEADER, `$1$2${REDACTED}`).replace(JWT, REDACTED);
  out = out.replace(BEARER_BASIC, (m, kind, tok) => (kind.toLowerCase() === 'bearer' || (printable(decodeB64(tok)) && decodeB64(tok).includes(':')) ? `${kind} ${REDACTED}` : m));
  out = redactPairs(out.replace(USERINFO, `$1${REDACTED}@`));
  out = out.replace(B64, m => { const t = decodeB64(m); return printable(t) && redactPairs(t) !== t ? REDACTED : m; });
  return out.replace(LONG_TOKEN, (m, off, str) => {
    if (!looksLikeToken(m) || opts.safe || SAFE_LABEL.test(str.slice(Math.max(0, off - 24), off))) return m;
    return REDACTED;
  });
}

// level: highest secretLevel of the keys above this value. key: nearest key (context for the hash / id exemption).
function redactValue(v, level = 0, key = '') {
  if (Array.isArray(v)) return v.map(x => redactValue(x, level, key));
  if (v && typeof v === 'object') return Object.fromEntries(Object.entries(v).map(([k, x]) => [k, redactValue(x, Math.max(level, secretLevel(k)), k)]));
  if (typeof v === 'string') {
    if (v === '') return v;
    if (level === 2 || (level === 1 && !NUMERIC.test(v))) return REDACTED;
    return redactString(v, { safe: isSafeContext(key) });
  }
  if (typeof v === 'number') return level === 2 ? REDACTED : v;
  return v;
}

function safeDecode(t) {
  try { return decodeURIComponent(t); } catch { return t; }
}

// "/api/x?token=abc&month=2026-01" -> "/api/x?token=<redacted>&month=2026-01"; encoded keys and values are judged decoded.
function redactPath(p) {
  const i = p.indexOf('?');
  if (i < 0) return redactString(p);
  const pairs = p.slice(i + 1).split('&').map(kv => {
    const j = kv.indexOf('=');
    if (j < 0) return redactString(kv);
    const raw = kv.slice(j + 1), level = secretLevel(safeDecode(kv.slice(0, j)));
    if (level === 2 || (level === 1 && !NUMERIC.test(safeDecode(raw)))) return `${kv.slice(0, j)}=${REDACTED}`;
    const dec = safeDecode(raw);
    return `${kv.slice(0, j)}=${dec !== raw && redactString(dec) !== dec ? REDACTED : redactString(raw)}`;
  });
  return `${redactString(p.slice(0, i))}?${pairs.join('&')}`;
}

// Headers / Map / [[k, v]] / plain object -> plain object with lower-case names.
function redactHeaders(h) {
  const entries = h == null ? [] : Array.isArray(h) ? h : typeof h.entries === 'function' ? [...h.entries()] : Object.entries(h);
  return Object.fromEntries(entries.map(([k, v]) => [String(k).toLowerCase(), secretLevel(k) > 0 ? REDACTED : redactString(String(v))]));
}

const LOOPBACK = new Set(['127.0.0.1', 'localhost', '[::1]', '::1']);
const isLoopbackHost = hostname => LOOPBACK.has(String(hostname).toLowerCase());

module.exports = { REDACTED, secretLevel, isSensitiveKey, redactString, redactValue, redactPath, redactHeaders, isLoopbackHost, looksLikeToken };
