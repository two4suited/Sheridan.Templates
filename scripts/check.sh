#!/usr/bin/env bash
# The checks to run before merging: the template tests and the docs site. Needs the .NET 11 SDK, the Aspire CLI,
# Node.js 22.12 or later, a trusted development certificate and Docker.
set -euo pipefail
cd "$(dirname "$0")/.."

command -v aspire >/dev/null || [ -n "${ASPIRE_CLI_PATH:-}" ] || { echo "Install the Aspire CLI first: https://aspire.dev/get-started/install-cli/" >&2; exit 1; }
node -e 'const [major, minor] = process.versions.node.split(".").map(Number); process.exit(major > 22 || (major === 22 && minor >= 12) ? 0 : 1)' 2>/dev/null || { echo "Install Node.js 22.12 or later first." >&2; exit 1; }
# Without Docker the tests of the apps that need containers are skipped, which must not look like a pass.
docker info >/dev/null 2>&1 || { echo "Start Docker first." >&2; exit 1; }

# On Linux the apps only trust each other's certificate when its folder is in SSL_CERT_DIR.
if [ "$(uname)" = "Linux" ]; then
  dotnet dev-certs https --trust || true
  export SSL_CERT_DIR="$HOME/.aspnet/dev-certs/trust:/usr/lib/ssl/certs"
elif ! dotnet dev-certs https --check --trust >/dev/null 2>&1; then
  echo "Trust the development certificate first: dotnet dev-certs https --trust" >&2
  exit 1
fi

export DOTNET_NOLOGO=true
# The docs site goes first: it is quick, and fails for a template that it doesn't list.
(cd docs && npm ci --no-audit --no-fund && npm run build)
dotnet test --project tests/Aspire.Templates.Tests

echo "All checks passed."
