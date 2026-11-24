#!/usr/bin/env bash
# Write-skew spike on a real PostgreSQL. Uses the standard PG* environment variables (PGHOST, PGUSER, PGPASSWORD, PGDATABASE).
# Scenario: budget 100000.0000; two users commit 60000.0000 each at the same moment. Correct outcome: exactly one succeeds.
# Exit code 0 when the observed behaviour matches the expectation for every mode.
set -uo pipefail
HERE="$(cd "$(dirname "$0")" && pwd)"
TMP="$(mktemp -d)"; trap 'rm -rf "$TMP"' EXIT
export PGOPTIONS="${PGOPTIONS:-} -c client_min_messages=warning"
PSQL=(psql -X -q -v ON_ERROR_STOP=1 -tA)

run_mode() {
  local mode="$1" iso="$2" lock="$3"
  "${PSQL[@]}" -f "$HERE/schema.sql" >/dev/null
  "${PSQL[@]}" -c "INSERT INTO spike_isolation.budget_line VALUES ('P-101.03.CONC', 100000.0000);" >/dev/null
  local sql="SET search_path = spike_isolation; BEGIN ISOLATION LEVEL $iso; SELECT commit_budget('P-101.03.CONC', 60000.0000, '%s', $lock); COMMIT;"
  ("${PSQL[@]}" -c "$(printf "$sql" userA)" >$TMP/spike_a.out 2>&1; echo $? >$TMP/spike_a.rc) &
  sleep 0.2
  ("${PSQL[@]}" -c "$(printf "$sql" userB)" >$TMP/spike_b.out 2>&1; echo $? >$TMP/spike_b.rc) &
  wait
  local a b total n
  a=$(cat $TMP/spike_a.rc); b=$(cat $TMP/spike_b.rc)
  total=$("${PSQL[@]}" -c "SELECT coalesce(sum(amount),0) FROM spike_isolation.commitment;")
  n=$("${PSQL[@]}" -c "SELECT count(*) FROM spike_isolation.commitment;")
  local why_a why_b
  why_a=$(grep -oE "budget exceeded[^\"]*|could not serialize access[^\"]*" $TMP/spike_a.out | head -1)
  why_b=$(grep -oE "budget exceeded[^\"]*|could not serialize access[^\"]*" $TMP/spike_b.out | head -1)
  echo "$mode | isolation=$iso lock_row=$lock | userA rc=$a ${why_a:-ok} | userB rc=$b ${why_b:-ok} | commitments=$n total=$total"
  RESULT_N="$n"; RESULT_TOTAL="$total"
}

fail=0
run_mode "M1 check-then-insert" "READ COMMITTED" false
if [ "$RESULT_N" = "2" ]; then echo "   observed: WRITE SKEW (both committed, total $RESULT_TOTAL > 100000.0000) — expected for this unsafe mode"; else echo "   observed: no skew (unexpected for this mode; race window too small?)"; fail=1; fi

run_mode "M2 serializable" "SERIALIZABLE" false
if [ "$RESULT_N" = "1" ]; then echo "   observed: one committed, the other got a serialization failure (retry then sees the limit)"; else echo "   observed: $RESULT_N committed — UNSAFE"; fail=1; fi

run_mode "M3 locked budget row" "READ COMMITTED" true
if [ "$RESULT_N" = "1" ]; then echo "   observed: second waits on the row lock, then sees the first commitment and is refused"; else echo "   observed: $RESULT_N committed — UNSAFE"; fail=1; fi

run_mode "M4 locked row under REPEATABLE READ" "REPEATABLE READ" true
if [ "$RESULT_N" = "2" ]; then echo "   observed: WRITE SKEW despite the lock — the snapshot predates the lock wait, so the second never sees the first (trap: M3 needs READ COMMITTED)"; else echo "   observed: $RESULT_N committed (expected 2 for this trap)"; fail=1; fi

"${PSQL[@]}" -c "DROP SCHEMA spike_isolation CASCADE;" >/dev/null
exit $fail
