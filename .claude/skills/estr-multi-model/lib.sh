#!/usr/bin/env bash
# Shared settings for delegate.sh and ask.sh. Sourced, never run directly.
# The guards here are enforced by the OS sandbox, git hooks and file ACLs,
# not by instructions alone. See docs/engineering/model-routing.md.
set -uo pipefail

SKILL_DIR="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"
WS="${ESTR_WS:-/c/Users/bdalm/estr-workspace}"
REPO="${ESTR_REPO:-$WS/estr}"
WTROOT="${ESTR_WTROOT:-$WS/wt}"
HEAVY_LOCK_WIN="$(cygpath -w "$SKILL_DIR/heavy-lock.ps1")"
EXIT_QUOTA=75

# Paths outside the worktree that build tools must write to (caches only).
NUGET_CACHE="$(cygpath -u "${NUGET_PACKAGES:-$USERPROFILE/.nuget/packages}")"
NPM_CACHE="$(cygpath -u "$LOCALAPPDATA/npm-cache")"
DOTNET_HOME_DIR="$(cygpath -u "$USERPROFILE/.dotnet")"
TMP_DIR="$(cygpath -u "$TEMP")"

# Paths no delegated tool may touch: committed in the hooks and settings too.
PROTECTED_RE='^(\.claude/|AGENTS\.md$|CLAUDE\.md$|GEMINI\.md$|docs/constitution\.md$|\.github/workflows/|legacy/|deploy/compose/secrets/|(.*/)?\.env(\..*)?$)'

die() { echo "estr-multi-model: $*" >&2; exit 2; }

# The tool slug for a model and effort. agy encodes effort in the model id.
model_slug() { # agent model effort
  local agent=$1 model=$2 effort=$3
  if [ "$agent" = agy ]; then
    case "$model" in *-low|*-medium|*-high|*-xhigh|gemini-pro-orchestrator*) echo "$model" ;; *) echo "$model-$effort" ;; esac
  else
    echo "$model"
  fi
}

# Strip credentials and secrets from the environment of a delegated tool.
harden_env() {
  local v
  for v in $(env | sed -n 's/^\([A-Za-z_][A-Za-z0-9_]*\)=.*/\1/p'); do
    case "$v" in
      *PASSWORD*|*SECRET*|*TOKEN*|*_KEY|*APIKEY*|AWS_*|Estr__Audit__*) unset "$v" ;;
    esac
  done
  export ESTR_EXT_AGENT=1 GIT_TERMINAL_PROMPT=0 GCM_INTERACTIVE=never PSExecutionPolicyPreference=Bypass
  # Empty credential.helper resets the helper list: git cannot authenticate to push.
  export GIT_CONFIG_COUNT=2 GIT_CONFIG_KEY_0=credential.helper GIT_CONFIG_VALUE_0= \
         GIT_CONFIG_KEY_1=push.default GIT_CONFIG_VALUE_1=nothing
  # gh reads its token from GH_CONFIG_DIR; point it at an empty folder.
  export GH_CONFIG_DIR="$TMP_DIR/estr-ext-gh-empty"; mkdir -p "$GH_CONFIG_DIR"
}

is_quota_hit() { grep -qiE 'rate[ _-]?limit|usage limit|quota|(^|[^0-9])429([^0-9]|$)|too many requests' "$@" 2>/dev/null; }

# Write an agy settings file for one run. $1 = file, $2 = worktree (or "" for read-only),
# $3 = the worktree's git dir. agy's sandbox needs drive-letter paths (C:/...).
write_agy_settings() {
  python - "$(cygpath -w "$1")" "$(cygpath -m "$WS")" "${2:+$(cygpath -m "$2")}" "${3:+$(cygpath -m "$3")}" \
    "$(cygpath -m "$NUGET_CACHE")" "$(cygpath -m "$NPM_CACHE")" "$(cygpath -m "$DOTNET_HOME_DIR")" "$(cygpath -m "$TMP_DIR")" <<'PY'
import json, sys
out, ws, root, gitdir, *caches = sys.argv[1:]
push = r"command(regex:.*git(\.exe)?( .*)? push( .*)?)"
if root:
    allow = [f"read_file({ws})", f"write_file({root})", f"write_file({gitdir})"] + [f"write_file({c})" for c in caches] + ["read_url(*)"]
    deny = [push, r"command(regex:.*gh(\.exe)? .*)"] + [f"write_file({ws}/{d})" for d in ("estr", "legacy", "estr-rebuild-kit", "estr-codex", "estr-antigravity")] \
         + [f"write_file({root}/{p})" for p in (".claude", "AGENTS.md", "CLAUDE.md", "GEMINI.md", "docs/constitution.md", ".github/workflows", ".env")]
else:
    allow, deny = [f"read_file({ws})"], [f"write_file({ws})", push]
json.dump({"enableTerminalSandbox": True, "permissions": {"allow": allow, "deny": deny}}, open(out, "w"), indent=2)
PY
}
