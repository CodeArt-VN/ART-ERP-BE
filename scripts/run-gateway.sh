#!/usr/bin/env bash
# Run ART-ERP Gateway on macOS.
# Usage:
#   ./scripts/run-gateway.sh           # start if /health is down
#   ./scripts/run-gateway.sh --health  # probe only
set -euo pipefail

SCRIPT_DIR="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"
BE_ROOT="$(cd "$SCRIPT_DIR/.." && pwd)"
GW_CSPROJ="$BE_ROOT/src/Services/ART.ERP.Gateway/ART.ERP.Gateway.csproj"
GW_URL="${ART_ERP_GW_URL:-http://127.0.0.1:5100}"
HEALTH_URL="${GW_URL%/}/health"

health_code() {
  curl -s -o /dev/null -w '%{http_code}' --max-time 3 "$HEALTH_URL" || true
}

probe() {
  local code
  code="$(health_code)"
  if [[ "$code" == "200" ]]; then
    echo "ART-ERP-Gateway up  $HEALTH_URL"
    return 0
  fi
  echo "ART-ERP-Gateway down  $HEALTH_URL  http=${code:-none}"
  return 1
}

if [[ "${1:-}" == "--health" || "${1:-}" == "health" ]]; then
  probe
  exit $?
fi

if [[ "${1:-}" == "-h" || "${1:-}" == "--help" || "${1:-}" == "help" ]]; then
  echo "Usage: $0 [--health]"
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

GW_DIR="$BE_ROOT/src/Services/ART.ERP.Gateway"
if [[ ! -f "$GW_DIR/appsettings.json" ]]; then
  if [[ ! -f "$GW_DIR/appsettings.Sample.json" ]]; then
    echo "Missing appsettings.json and appsettings.Sample.json" >&2
    exit 1
  fi
  cp "$GW_DIR/appsettings.Sample.json" "$GW_DIR/appsettings.json"
  echo ">> Created gateway appsettings.json from sample"
fi

if probe; then
  echo "Leave it alone — do not start a second instance."
  exit 0
fi

echo ">> Starting ART-ERP-Gateway  $GW_URL"
cd "$GW_DIR"
exec dotnet run --project "$GW_CSPROJ" --launch-profile http
