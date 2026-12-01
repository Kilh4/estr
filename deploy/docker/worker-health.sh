#!/bin/sh
# Health check of the Worker container. Every loop named in ESTR_WORKER_LOOPS must have a pulse file whose healthy_until (Unix seconds:
# last successful cycle + the loop's period + grace, written by Estr.Worker's FileWorkerPulse) is not in the past. Prints one line per
# loop, with the tenants that failed, so `docker inspect --format '{{json .State.Health}}'` shows why. Exit 1 = unhealthy.
dir="${Estr__Worker__PulseDirectory:-/tmp/estr-worker}"
now="$(date +%s)"
code=0
for loop in ${ESTR_WORKER_LOOPS:-outbox audit-integrity}; do
  file="$dir/$loop.pulse"
  if [ ! -f "$file" ]; then echo "$loop: no pulse yet"; code=1; continue; fi
  until="$(sed -n 's/^healthy_until=//p' "$file")"
  status="$(sed -n 's/^status=//p' "$file")"
  last="$(sed -n 's/^last_success=//p' "$file")"
  failed="$(sed -n 's/^failed=//p' "$file")"
  notes="$(sed -n 's/^notes=//p' "$file")"
  case "$until" in ''|*[!0-9]*) echo "$loop: unreadable pulse"; code=1; continue ;; esac
  if [ "$until" -lt "$now" ]; then state="STALE by $((now - until))s"; code=1; else state="alive"; fi
  echo "$loop: $state, status $status, last success $last${failed:+, failed tenants: $failed}${notes:+, alarms: $notes}"
done
exit "$code"
