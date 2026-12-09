#!/usr/bin/env bash
# check-apk.sh <apk> <release|debug>
# Reads the BUILT manifest and network-security config of an APK (aapt2) and fails if the P0-5 hardening is not there.
# release: not debuggable, no backup, no cleartext anywhere, only the launcher activity exported, package com.estr.erp, targetSdk 36.
# debug:   the same, except debuggable and cleartext allowed only to 10.0.2.2 (the emulator's alias of the development machine).
set -euo pipefail
apk=$1 kind=$2
aapt2="$(ls -d "${ANDROID_HOME:?ANDROID_HOME not set}"/build-tools/36.1.0/aapt2* | head -1)"
fail() { echo "check-apk ($kind): $*" >&2; exit 1; }

badging="$("$aapt2" dump badging "$apk")"
manifest="$("$aapt2" dump xmltree --file AndroidManifest.xml "$apk")"
grep -q "^package: name='com.estr.erp'" <<<"$badging" || fail "package is not com.estr.erp"
grep -q "^targetSdkVersion:'36'" <<<"$badging" || fail "targetSdk is not 36"
grep -q "allowBackup(0x01010280)=false" <<<"$manifest" || fail "allowBackup is not false"
grep -q "usesCleartextTraffic(0x010104ec)=false" <<<"$manifest" || fail "usesCleartextTraffic is not false"
exported=$(grep -c "exported(0x01010010)=true" <<<"$manifest" || true)
[ "$exported" = 1 ] || fail "$exported exported components (only the launcher activity may be exported)"
grep -B2 "exported(0x01010010)=true" <<<"$manifest" | grep -q '"com.estr.erp.MainActivity"' || fail "the exported component is not MainActivity"

# The network-security config is the resource named by android:networkSecurityConfig (its file name is shortened in release builds).
nsc_path="$("$aapt2" dump resources "$apk" | grep -A2 "xml/network_security_config" | grep -oE "res/[^ )]+\.xml" | head -1)"
[ -n "$nsc_path" ] || fail "no network_security_config resource"
nsc="$("$aapt2" dump xmltree --file "$nsc_path" "$apk")"
if [ "$kind" = release ]; then
  grep -q "debuggable(0x0101000f)=true" <<<"$manifest" && fail "release is debuggable"
  grep -q "cleartextTrafficPermitted=true" <<<"$nsc" && fail "release allows cleartext"
else
  domains=$(grep -oE "T: '[^']+'" <<<"$nsc" | sort -u | tr '\n' ' ')
  [ "$domains" = "T: '10.0.2.2' " ] || fail "debug cleartext domains are '$domains', expected only 10.0.2.2"
fi
echo "check-apk ($kind): ok: com.estr.erp, targetSdk 36, no backup, cleartext $([ "$kind" = release ] && echo none || echo 'only 10.0.2.2'), only MainActivity exported$([ "$kind" = release ] && echo ', not debuggable')"
