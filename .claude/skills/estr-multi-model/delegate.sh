#!/usr/bin/env bash
# delegate.sh <agent> <model> <effort> <task-id>
#   agent: codex | agy
# Creates an isolated worktree (a local clone outside the repo) on branch
# ext/<agent>-<model>/<task-id>, runs the tool on .work/<task-id>/SPEC.md inside
# it, and saves outputs to $REPO/.work/<task-id>/<agent>-<model>/.
# Exit: the tool's exit code; 75 when the provider quota is exhausted; 2 on setup errors.
source "$(dirname "$0")/lib.sh"

[ $# -eq 4 ] || die "usage: delegate.sh <codex|agy> <model> <effort> <task-id>"
AGENT=$1 MODEL=$2 EFFORT=$3 TASK=$4
case "$AGENT" in codex|agy) ;; *) die "agent must be codex or agy" ;; esac
case "$TASK" in *[!A-Za-z0-9._-]*|'') die "task-id: letters, digits, . _ - only" ;; esac
SLUG="$(model_slug "$AGENT" "$MODEL" "$EFFORT")"
SPEC="$REPO/.work/$TASK/SPEC.md"
[ -f "$SPEC" ] || die "missing $SPEC (Opus writes the spec first)"

BASE="${ESTR_BASE:-$(git -C "$REPO" symbolic-ref --short HEAD)}"
BRANCH="ext/$AGENT-$MODEL/$TASK"
WT="$WTROOT/$TASK--$AGENT-$MODEL"
OUT="$REPO/.work/$TASK/$AGENT-$MODEL"
[ -e "$WT" ] && die "worktree exists: $WT (inspect it, then remove it or pick a new task-id)"
mkdir -p "$WTROOT" "$OUT"

# 1. Isolated worktree: a clone with its own .git, so every write stays inside it.
GITDIR="$WT.git"   # outside the worktree: Codex keeps any ".git" inside a writable root read-only
git clone --quiet --no-local --separate-git-dir="$(cygpath -m "$GITDIR")" --branch "$BASE" "$REPO" "$WT" || die "clone failed"
git -C "$WT" checkout --quiet -b "$BRANCH"
git -C "$WT" remote set-url --push origin "DISABLED-delegated-worktrees-never-push"
git -C "$WT" config user.name "ESTR ext $AGENT/$MODEL"
git -C "$WT" config user.email "ext-$AGENT@estr.invalid"
cp "$SKILL_DIR"/hooks/worktree/* "$GITDIR/hooks/"
echo ".work/" >> "$GITDIR/info/exclude"   # task files never get committed
# Protected files read-only inside the worktree (the hooks and the diff check back this up).
( cd "$WT" && chmod -R a-w .claude .github/workflows AGENTS.md CLAUDE.md docs/constitution.md 2>/dev/null; [ -f GEMINI.md ] && chmod a-w GEMINI.md ) || true
mkdir -p "$WT/.work/$TASK/run"; cp "$SPEC" "$WT/.work/$TASK/SPEC.md"; cp "$SKILL_DIR/request.ps1" "$WT/.work/$TASK/run/"
# Restore packages now, outside the sandbox (HTTPS does not work inside the Codex sandbox on this machine).
( cd "$WT" && harden_env && dotnet restore Estr.sln >"$OUT/restore.txt" 2>&1     && { [ ! -f dotnet-tools.json ] || dotnet tool restore >>"$OUT/restore.txt" 2>&1; }     && { [ ! -f web/package-lock.json ] || (cd web && npm ci --no-audit --no-fund >>"$OUT/restore.txt" 2>&1); }     && { [ ! -f tools/openapi-codegen/package-lock.json ] || npm ci --prefix tools/openapi-codegen --no-audit --no-fund >>"$OUT/restore.txt" 2>&1; } )   || echo "WARNING: pre-restore failed, see $OUT/restore.txt"

AGY_NOTE=""
[ "$AGENT" = agy ] && AGY_NOTE="
   In your terminal sandbox MSBuild may only use one node, and git hooks cannot run. So build with:
     dotnet build Estr.sln -warnaserror --no-restore -m:1 -nodeReuse:false -p:UseSharedCompilation=false
   (dotnet test --no-build works in the sandbox), and run every git add, git commit, git status and git log through the broker, e.g. request.ps1 \"git commit -m 'message'\"."
PROMPT="You are a delegated executor for the ESTR repository. Work only inside the current directory.
1. Read AGENTS.md, then docs/constitution.md, then .work/$TASK/SPEC.md. The spec is your whole task.
2. Do exactly what the spec says, only in the files it allows. Do not edit existing tests or expected values, add packages, run git push, or touch legacy/, .claude/, .github/workflows/, AGENTS.md, CLAUDE.md or the constitution.
3. Packages are already restored: build with --no-restore. Your sandbox has no HTTPS and no Docker. For package restores, npm, Docker, Testcontainers, integration tests or the deploy smoke, ask the broker (runs outside your sandbox, allowlisted commands only, no chaining):
   powershell -NoProfile -ExecutionPolicy Bypass -File .work/$TASK/run/request.ps1 \"<one command>\"
   It prints the output and returns the exit code. Heavy runs wait for the machine-wide lock; be patient.
4. If the task needs anything forbidden above, or touches money, ledger, tax, migrations, auth or concurrency beyond the spec, stop and explain why in the report.
5. Commit your work on the current branch ($BRANCH) with clear messages.
6. Write .work/$TASK/REPORT.md: what you did, every command you ran with its real output (last lines), and what is not finished. Never write 'passed' without the command and its output."

# 2. Run the tool with OS-level limits. Network is open; writes are limited to the worktree and build caches.
harden_env
cd "$WT"
start=$(date +%s)
if [ "$AGENT" = codex ]; then
  codex exec --ephemeral -C "$WT" -m "$SLUG" -c model_reasoning_effort="\"$EFFORT\"" \
    -s workspace-write -c sandbox_workspace_write.network_access=true \
    --add-dir "$(cygpath -w "$NUGET_CACHE")" --add-dir "$(cygpath -w "$NPM_CACHE")" \
    --add-dir "$(cygpath -w "$DOTNET_HOME_DIR")" --add-dir "$(cygpath -w "$TMP_DIR")" --add-dir "$(cygpath -w "$GITDIR")" \
    -o "$OUT/reply.md" "$PROMPT" </dev/null >"$OUT/log.txt" 2>&1 &
  TOOLPID=$!
else
  write_agy_settings "$OUT/agy-settings.json" "$WT" "$GITDIR"
  agy --model "$SLUG" --dangerously-skip-permissions --sandbox --settings "$(cygpath -w "$OUT/agy-settings.json")" \
    --print-timeout "${ESTR_AGY_TIMEOUT:-3h}" --output-format stream-json --print="$PROMPT" >"$OUT/log.txt" 2>&1 &
  TOOLPID=$!
fi
bash "$SKILL_DIR/broker.sh" "$WT" "$TASK" "$AGENT-$MODEL" "$BASE" "$TOOLPID" &
BROKERPID=$!
wait "$TOOLPID"; rc=$?
wait "$BROKERPID" 2>/dev/null
cp -f "$WT/.work/$TASK/run/broker.log" "$OUT/broker.log" 2>/dev/null
if [ "$AGENT" = agy ]; then  # pull the final answer out of the event stream
  python - "$(cygpath -w "$OUT/log.txt")" "$(cygpath -w "$OUT/reply.md")" <<'PY'
import json, sys
last = ''
for line in open(sys.argv[1], encoding='utf-8', errors='replace'):
    try: o = json.loads(line)
    except Exception: continue
    if isinstance(o, dict) and o.get('event') == 'result':
        r = o.get('result') or {}
        last = (r.get('response') if isinstance(r, dict) else str(r)) or last
open(sys.argv[2], 'w', encoding='utf-8').write(last or '(no result event; see log.txt)')
PY
fi
secs=$(( $(date +%s) - start ))

# 3. Evidence for Opus: changed files, protected-path violations, report.
cp -f "$WT/.work/$TASK/REPORT.md" "$OUT/REPORT.md" 2>/dev/null || echo "(no REPORT.md written)" > "$OUT/REPORT.md"
{ git -C "$WT" diff --name-only "origin/$BASE"...HEAD; git -C "$WT" status --porcelain | cut -c4-; } | sort -u | grep -v "^\.work/" > "$OUT/changed-files.txt"
grep -E "$PROTECTED_RE" "$OUT/changed-files.txt" > "$OUT/violations.txt" || true
git -C "$WT" log --oneline "origin/$BASE"..HEAD > "$OUT/commits.txt"
{
  echo "agent=$AGENT model=$SLUG effort=$EFFORT task=$TASK branch=$BRANCH"
  echo "worktree=$WT rc=$rc seconds=$secs"
  echo "commits=$(wc -l < "$OUT/commits.txt") changed=$(wc -l < "$OUT/changed-files.txt") violations=$(wc -l < "$OUT/violations.txt")"
} | tee "$OUT/summary.txt"

if is_quota_hit "$OUT/log.txt" "$OUT/reply.md" && [ "$rc" -ne 0 ]; then
  echo "quota exhausted for $AGENT" | tee -a "$OUT/summary.txt"; exit $EXIT_QUOTA
fi
[ -s "$OUT/violations.txt" ] && { echo "PROTECTED PATHS CHANGED:"; cat "$OUT/violations.txt"; }
exit $rc
