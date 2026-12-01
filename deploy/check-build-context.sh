#!/usr/bin/env bash
# Proves that no secret file can enter an ESTR image (W3).
#   bash deploy/check-build-context.sh context   plants decoy secrets INSIDE folders the .dockerignore allows (src/, database/), sends the
#                                                real build context to a throwaway build that lists every file, and fails if one decoy
#                                                (or any *.pem, *.key, *.pfx, *.p12, .env, secrets/, *.password, *.scram, appsettings.*.local.json) arrived.
#   bash deploy/check-build-context.sh images    lists the same patterns inside the built estr/{api,worker,migrator} images (whole filesystem
#                                                except the base image's CA bundle) and fails on any hit.
# The decoys are removed on exit. Runs from any folder; uses only the pinned base image already used by the Dockerfiles.
set -euo pipefail
export MSYS_NO_PATHCONV=1
root="$(cd "$(dirname "$0")/.." && pwd)"
cd "$root"
mode="${1:-context}"
runtime="mcr.microsoft.com/dotnet/aspnet:10.0@sha256:aac50ceef10391e78a899e3d2ccd00bbafa2dcb56ccf4586cbccf00edb84fc21"
patterns="-name *.pem -o -name *.key -o -name *.pfx -o -name *.p12 -o -name .env -o -name .env.* -o -name *.password -o -name *.scram -o -name appsettings.*.local.json -o -type d -name secrets"

if [ "$mode" = "context" ]; then
  probe="src/.ctx-probe-$$"
  cleanup() { rm -rf "$probe" "database/.ctx-probe-$$.pem"; }
  trap cleanup EXIT
  mkdir -p "$probe/secrets" "$probe/nested"
  for f in appsettings.Production.local.json x.pem x.pfx x.key x.p12 .env .env.production db.password migrator.scram secrets/inside.txt nested/y.pem; do
    printf 'decoy' > "$probe/$f"
  done
  printf 'decoy' > "database/.ctx-probe-$$.pem"
  printf 'decoy' > "$probe/allowed.txt"   # control: a plain file in the same folder MUST arrive, or the probe proves nothing
  listing="$(printf 'FROM %s\nCOPY . /ctx\nRUN cd /ctx && find . -type f | sort > /tmp/all && cat /tmp/all | grep -c . && (find . %s | sed "s/^/HIT /"; true) && grep -q "ctx-probe-.*/allowed.txt" /tmp/all && echo CONTROL-ARRIVED\n' \
      "$runtime" "$(echo "$patterns" | sed 's/\*/\\*/g')" \
    | docker build --no-cache --progress=plain -f - . 2>&1)"
  hits="$(printf '%s\n' "$listing" | grep -E '#[0-9]+ [0-9.]+ HIT ' || true)"
  files="$(printf '%s\n' "$listing" | grep -E '#[0-9]+ [0-9.]+ [0-9]+$' | tail -n1 | awk '{print $3}')"
  printf '%s\n' "$listing" | grep -q 'CONTROL-ARRIVED' || { printf '%s\n' "$listing" | tail -n 30; echo "build context probe: the control file did not arrive; the check is not valid" >&2; exit 1; }
  if [ -n "$hits" ]; then echo "$hits"; echo "build context: SECRET FILES ARRIVED" >&2; exit 1; fi
  echo "build context: $files files sent; 0 of 12 planted decoy secrets arrived (control file arrived)"
elif [ "$mode" = "images" ]; then
  for image in estr/api:local estr/worker:local estr/migrator:local; do
    found="$(docker run --rm --network none --user 0:0 --entrypoint sh "$image" -c "find / -xdev \\( -path /proc -o -path /sys -o -path /etc/ssl -o -path /usr/share/ca-certificates -o -path /usr/lib/ssl \\) -prune -o \\( $(echo "$patterns" | sed 's/\*/\\*/g') \\) -print" || true)"
    if [ -n "$found" ]; then echo "$found"; echo "$image: SECRET-LIKE FILES IN THE IMAGE" >&2; exit 1; fi
    echo "$image: no *.pem/*.key/*.pfx/*.p12/.env/*.password/*.scram/appsettings.*.local.json/secrets/ outside the CA bundle"
  done
else
  echo "usage: $0 context|images" >&2; exit 2
fi
