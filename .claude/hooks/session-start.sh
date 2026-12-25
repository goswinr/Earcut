#!/bin/bash
# SessionStart hook for Claude Code on the web.
#
# The remote container ships with Node but no .NET SDK, so without this every
# session starts unable to build the library or regenerate Test/test.js's
# dependency (Earcut.fs.js, the Fable output). This installs the SDK, the
# pinned local tools (Fable, fsdocs) and transpiles Earcut.fs to JS.
#
# Runs asynchronously: the session starts immediately while this works in the
# background. See .claude/settings.json for registration.
set -euo pipefail

echo '{"async": true, "asyncTimeout": 900000}'

# Local machines are expected to have their own .NET setup.
if [ "${CLAUDE_CODE_REMOTE:-}" != "true" ]; then
  exit 0
fi

PROJECT_DIR="${CLAUDE_PROJECT_DIR:-$(cd "$(dirname "${BASH_SOURCE[0]}")/../.." && pwd)}"
cd "$PROJECT_DIR"

DOTNET_ROOT="${DOTNET_ROOT:-$HOME/.dotnet}"
export DOTNET_ROOT
export PATH="$DOTNET_ROOT:$DOTNET_ROOT/tools:$PATH"
export DOTNET_CLI_TELEMETRY_OPTOUT=1
export DOTNET_NOLOGO=1
export DOTNET_SKIP_FIRST_TIME_EXPERIENCE=1

# Persist for the session's own shells, so `dotnet` is on PATH for the agent too.
if [ -n "${CLAUDE_ENV_FILE:-}" ]; then
  {
    echo "export DOTNET_ROOT=\"$DOTNET_ROOT\""
    echo "export PATH=\"$DOTNET_ROOT:$DOTNET_ROOT/tools:\$PATH\""
    echo 'export DOTNET_CLI_TELEMETRY_OPTOUT=1'
    echo 'export DOTNET_NOLOGO=1'
    echo 'export DOTNET_SKIP_FIRST_TIME_EXPERIENCE=1'
  } >> "$CLAUDE_ENV_FILE"
fi

# .NET SDK 10, matching .github/workflows/test.yml. Idempotent: dotnet-install.sh
# skips the download when the requested SDK band is already present, but checking
# first keeps warm-container startups from touching the network at all.
# `dotnet` on PATH is either the one in DOTNET_ROOT or the Ubuntu package from an earlier fallback.
if ! dotnet --list-sdks 2>/dev/null | grep -q '^10\.'; then
  echo "Installing .NET SDK 10 into $DOTNET_ROOT ..."
  if curl -fsSL --retry 3 --retry-delay 2 https://dot.net/v1/dotnet-install.sh -o /tmp/dotnet-install.sh &&
     bash /tmp/dotnet-install.sh --channel 10.0 --install-dir "$DOTNET_ROOT" --no-path; then
    rm -f /tmp/dotnet-install.sh
  else
    # The environment's network policy may block Microsoft's download host. Ubuntu's own archive
    # has the SDK too; it installs /usr/bin/dotnet, which is on PATH already.
    echo "Microsoft's installer failed, installing Ubuntu's dotnet-sdk-10.0 package instead ..."
    rm -f /tmp/dotnet-install.sh
    apt-get update -q || true # an unreachable third-party source must not stop the install
    DEBIAN_FRONTEND=noninteractive apt-get install -y -q dotnet-sdk-10.0
  fi
fi

# The Ubuntu package keeps the runtime elsewhere, so correct the DOTNET_ROOT persisted above.
if [ ! -x "$DOTNET_ROOT/dotnet" ]; then
  DOTNET_ROOT="$(dirname "$(readlink -f "$(command -v dotnet)")")"
  export DOTNET_ROOT
  if [ -n "${CLAUDE_ENV_FILE:-}" ]; then
    echo "export DOTNET_ROOT=\"$DOTNET_ROOT\"" >> "$CLAUDE_ENV_FILE"
  fi
fi

# Pinned Fable + fsdocs from .config/dotnet-tools.json.
dotnet tool restore

# NuGet restore up front so the first `dotnet build` of the session is offline-fast.
dotnet restore

# Test/test.js imports ../Earcut.fs.js, which only exists once Fable has run.
dotnet fable

echo "Session setup complete: $(dotnet --version), $(node --version)"
