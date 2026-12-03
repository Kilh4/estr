#!/usr/bin/env bash
# broker.sh <worktree> <task-id> <name> <base-branch> <tool-pid>
# Runs outside the tool's sandbox, as the user, for the few things a sandbox
# cannot do on this machine: HTTPS package restores, Docker, Testcontainers and
# integration runs. The tool asks by writing .work/<task>/run/<n>.cmd (use
# run/request.ps1). Only allowlisted commands run, never with shell chaining,
# and never while the worktree touches a protected path. Heavy commands go
# through heavy-lock.ps1. Every request and verdict is logged to run/broker.log.
source "$(dirname "$0")/lib.sh"
WT=$1 TASK=$2 NAME=$3 BASE=$4 TOOLPID=$5
RUN="$WT/.work/$TASK/run"; mkdir -p "$RUN"
LOG="$RUN/broker.log"
log() { echo "$(date -Iseconds) $*" >> "$LOG"; }

allowed() { # command -> 0 if allowlisted
  local c=$1
  case "$c" in *';'*|*'&'*|*'|'*|*'`'*|*'$('*|*'>'*|*'<'*|*$'\n'*) return 1 ;; esac
  case "$c" in
    "dotnet restore"*|"dotnet build"*|"dotnet test"*|"dotnet run --project tools/"*|"dotnet run --project src/Tools/Estr.Migrator"*) return 0 ;;
    "npm ci"*|"npm test"*|"npm run "*|"npx playwright "*) return 0 ;;
    "docker run --rm hello-world"|"docker ps"*|"docker version"*|"docker images"*|"docker compose -f deploy/compose/compose.yaml "*) return 0 ;;
    "git add "*|"git commit "*|"git status"*|"git diff"*|"git log"*|"git show"*|"git stash"*|"git restore "*|"git switch -c ext/"*|"git branch ext/"*) return 0 ;;
    "bash deploy/smoke.sh"*|"powershell -File deploy/smoke.ps1"*|"node tools/"*|"python tools/"*) return 0 ;;
  esac
  return 1
}
is_heavy() { case "$1" in *docker*|*IntegrationTests*|*smoke*|*Testcontainers*|*test:browser*|*playwright*|"dotnet build"*|"dotnet test"*) return 0 ;; esac; return 1; }
protected_touched() {
  { git -C "$WT" diff --name-only "origin/$BASE"...HEAD; git -C "$WT" status --porcelain | cut -c4-; } | grep -E "$PROTECTED_RE"
}

log "broker start for $NAME (tool pid $TOOLPID)"
while kill -0 "$TOOLPID" 2>/dev/null; do
  for req in "$RUN"/*.cmd; do
    [ -e "$req" ] || continue
    id="$(basename "$req" .cmd)"
    cmd="$(tr -d '\r' < "$req" | head -1 | sed 's/^\xEF\xBB\xBF//')"   # drop a UTF-8 BOM
    mv "$req" "$RUN/$id.taken"
    if ! allowed "$cmd"; then
      log "REFUSED $id: $cmd"
      echo "estr broker: refused (not on the allowlist or uses shell chaining): $cmd" > "$RUN/$id.out"; echo 126 > "$RUN/$id.rc"; continue
    fi
    if bad="$(protected_touched)" && [ -n "$bad" ]; then
      log "REFUSED $id (protected paths changed: $(echo $bad)): $cmd"
      { echo "estr broker: refused, protected paths are changed in this worktree:"; echo "$bad"; } > "$RUN/$id.out"; echo 126 > "$RUN/$id.rc"; continue
    fi
    log "RUN $id: $cmd"
    wcmd="Set-Location -LiteralPath '$(cygpath -w "$WT")'; $cmd"
    ( harden_env
      if is_heavy "$cmd"; then
        powershell -NoProfile -ExecutionPolicy Bypass -File "$HEAVY_LOCK_WIN" -Name "$NAME" -Command "$wcmd"
      else
        powershell -NoProfile -ExecutionPolicy Bypass -Command "$wcmd; exit \$LASTEXITCODE"
      fi ) > "$RUN/$id.out" 2>&1
    rc=$?; echo "$rc" > "$RUN/$id.rc"; log "DONE $id rc=$rc"
  done
  sleep 2
done
log "broker stop"
