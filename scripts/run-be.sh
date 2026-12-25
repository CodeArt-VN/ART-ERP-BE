#!/usr/bin/env bash
# Run ART-ERP-BE API on macOS.
# Usage:
#   ./scripts/run-be.sh           # start if /health is down
#   ./scripts/run-be.sh --health  # probe only
set -euo pipefail

SCRIPT_DIR="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"
BE_ROOT="$(cd "$SCRIPT_DIR/.." && pwd)"
API_CSPROJ="$BE_ROOT/src/Services/CA.Identity/CA.Identity.csproj"
BE_URL="${ART_ERP_BE_URL:-http://127.0.0.1:5080}"
HEALTH_URL="${BE_URL%/}/health"

health_code() {
  curl -s -o /dev/null -w '%{http_code}' --max-time 3 "$HEALTH_URL" || true
}

probe() {
  local code
  code="$(health_code)"
  if [[ "$code" == "200" ]]; then
    echo "ART-ERP-BE up  $HEALTH_URL"
    return 0
  fi
  echo "ART-ERP-BE down  $HEALTH_URL  http=${code:-none}"
  return 1
}

if [[ "${1:-}" == "--health" || "${1:-}" == "health" ]]; then
  probe
  exit $?
fi

if [[ "${1:-}" == "-h" || "${1:-}" == "--help" || "${1:-}" == "help" ]]; then
  echo "Usage: $0 [--health]"
  echo "  (default)  start API if $HEALTH_URL is not 200"
  echo "  --health   probe only"
  exit 0
fi

if [[ -n "${1:-}" ]]; then
  echo "Unknown arg: $1 (use --health)" >&2
  exit 1
fi

if ! command -v dotnet >/dev/null 2>&1; then
  echo "dotnet SDK not found on PATH" >&2
  exit 1
fi

if [[ ! -f "$API_CSPROJ" ]]; then
  echo "API project not found: $API_CSPROJ" >&2
  exit 1
fi

if probe; then
  echo "Leave it alone — do not start a second instance."
  exit 0
fi

API_DIR="$BE_ROOT/src/Services/CA.Identity"
if [[ ! -f "$API_DIR/appsettings.json" ]]; then
  if [[ ! -f "$API_DIR/appsettings.Sample.json" ]]; then
    echo "Missing appsettings.json and appsettings.Sample.json" >&2
    exit 1
  fi
  cp "$API_DIR/appsettings.Sample.json" "$API_DIR/appsettings.json"
  echo ">> Created appsettings.json from appsettings.Sample.json"
fi

echo ">> Starting ART-ERP-BE  $BE_URL"
echo ">> SDK=$(dotnet --version)"
cd "$BE_ROOT/src/Services/CA.Identity"
exec dotnet run --project "$API_CSPROJ" --launch-profile http
