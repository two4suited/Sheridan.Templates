#!/usr/bin/env bash
# The checks to run before merging: the template tests. Needs the .NET 11 SDK, the Aspire CLI,
# Node.js 22 or later, a trusted development certificate and Docker.
set -euo pipefail
cd "$(dirname "$0")/.."

command -v aspire >/dev/null || [ -n "${ASPIRE_CLI_PATH:-}" ] || { echo "Install the Aspire CLI first: https://aspire.dev/get-started/install-cli/" >&2; exit 1; }
docker info >/dev/null 2>&1 || echo "Warning: Docker isn't running, so the tests of the apps with a Redis cache are skipped." >&2

# On Linux the apps only trust each other's certificate when its folder is in SSL_CERT_DIR.
if [ "$(uname)" = "Linux" ]; then
  dotnet dev-certs https --trust || true
  export SSL_CERT_DIR="$HOME/.aspnet/dev-certs/trust:/usr/lib/ssl/certs"
elif ! dotnet dev-certs https --check --trust >/dev/null 2>&1; then
  echo "Trust the development certificate first: dotnet dev-certs https --trust" >&2
  exit 1
fi

export DOTNET_NOLOGO=true
dotnet test --project tests/Aspire.Templates.Tests

echo "All checks passed."
