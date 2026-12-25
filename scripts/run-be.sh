#!/usr/bin/env bash
# Run ART-ERP-BE microservices on macOS.
# Usage:
#   ./scripts/run-be.sh           # start all services if /health is down
#   ./scripts/run-be.sh --health  # probe only
set -euo pipefail

SCRIPT_DIR="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"
BE_ROOT="$(cd "$SCRIPT_DIR/.." && pwd)"

# Microservice projects and ports
IDENTITY_CSPROJ="$BE_ROOT/src/Services/CA.Identity/CA.Identity.csproj"
GATEWAY_CSPROJ="$BE_ROOT/src/Services/CA.Gateway/CA.Gateway.csproj"
TENANT_MGMT_CSPROJ="$BE_ROOT/src/Services/CA.TenantManagement/CA.TenantManagement.csproj"

BE_URL="${ART_ERP_BE_URL:-http://127.0.0.1:5080}"
HEALTH_URL="${BE_URL%/}/health"
GATEWAY_URL="${ART_ERP_GATEWAY_URL:-http://127.0.0.1:5100}/health"
TENANT_URL="${ART_ERP_TENANT_URL:-http://127.0.0.1:5081}/health"

health_code() {
  curl -s -o /dev/null -w '%{http_code}' --max-time 3 "$HEALTH_URL" || true
}

gateway_code() {
  curl -s -o /dev/null -w '%{http_code}' --max-time 3 "$GATEWAY_URL" || true
}

tenant_code() {
  curl -s -o /dev/null -w '%{http_code}' --max-time 3 "$TENANT_URL" || true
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

probe_gateway() {
  local code
  code="$(gateway_code)"
  if [[ "$code" == "200" ]]; then
    echo "CA.Gateway up  $GATEWAY_URL"
    return 0
  fi
  echo "CA.Gateway down  $GATEWAY_URL  http=${code:-none}"
  return 1
}

probe_tenant() {
  local code
  code="$(tenant_code)"
  if [[ "$code" == "200" ]]; then
    echo "CA.TenantManagement up  $TENANT_URL"
    return 0
  fi
  echo "CA.TenantManagement down  $TENANT_URL  http=${code:-none}"
  return 1
}

if [[ "${1:-}" == "--health" || "${1:-}" == "health" ]]; then
  probe
  exit_code=$?
  probe_gateway
  gw_exit=$?
  probe_tenant
  tm_exit=$?
  exit $(( exit_code | gw_exit | tm_exit ))
fi

if [[ "${1:-}" == "-h" || "${1:-}" == "--help" || "${1:-}" == "help" ]]; then
  echo "Usage: $0 [--health]"
  echo "  (default)  start all services if health is not 200"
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

if [[ ! -f "$IDENTITY_CSPROJ" ]]; then
  echo "CA.Identity project not found: $IDENTITY_CSPROJ" >&2
  exit 1
fi
if [[ ! -f "$GATEWAY_CSPROJ" ]]; then
  echo "CA.Gateway project not found: $GATEWAY_CSPROJ" >&2
  exit 1
fi
if [[ ! -f "$TENANT_MGMT_CSPROJ" ]]; then
  echo "CA.TenantManagement project not found: $TENANT_MGMT_CSPROJ" >&2
  exit 1
fi

# Kill any existing processes on our ports
for PORT in 5080 5100 5081; do
  PID_ON_PORT=$(lsof -ti :$PORT 2>/dev/null || true)
  if [[ -n "$PID_ON_PORT" ]]; then
    echo ">> Killing existing process on port $PORT (PIDs: $PID_ON_PORT)"
    kill $PID_ON_PORT 2>/dev/null || true
    sleep 1
  fi
done

# Check if all services are already running
if probe && probe_gateway && probe_tenant; then
  echo "All services already running — do not start a second instance."
  exit 0
fi

# Ensure appsettings.json exists for each service
for SVC_DIR in "CA.Identity" "CA.Gateway" "CA.TenantManagement"; do
  SVC_PATH="$BE_ROOT/src/Services/$SVC_DIR"
  if [[ ! -f "$SVC_PATH/appsettings.json" ]]; then
    if [[ -f "$SVC_PATH/appsettings.Sample.json" ]]; then
      cp "$SVC_PATH/appsettings.Sample.json" "$SVC_PATH/appsettings.json"
      echo ">> Created appsettings.json for $SVC_DIR from Sample"
    else
      echo "Missing appsettings.json and appsettings.Sample.json for $SVC_DIR" >&2
      exit 1
    fi
  fi
done

echo ">> Starting ART-ERP-BE microservices"
echo ">> SDK=$(dotnet --version)"

# Start CA.Identity (port 5080) in background
echo ">> Starting CA.Identity on port 5080..."
cd "$BE_ROOT/src/Services/CA.Identity"
dotnet run --project "$IDENTITY_CSPROJ" --launch-profile http &
PID_IDENTITY=$!

# Start CA.Gateway (port 5081) in background
echo ">> Starting CA.Gateway on port 5081..."
cd "$BE_ROOT/src/Services/CA.Gateway"
dotnet run --project "$GATEWAY_CSPROJ" --launch-profile http &
PID_GATEWAY=$!

# Start CA.TenantManagement (port 5083) in background
echo ">> Starting CA.TenantManagement on port 5083..."
cd "$BE_ROOT/src/Services/CA.TenantManagement"
dotnet run --project "$TENANT_MGMT_CSPROJ" --launch-profile http &
PID_TENANT=$!

echo ">> PIDs: Identity=$PID_IDENTITY Gateway=$PID_GATEWAY Tenant=$PID_TENANT"
echo ">> Waiting for services to be ready..."

# Wait for all services to be healthy
MAX_WAIT=60
ELAPSED=0
while [[ $ELAPSED -lt $MAX_WAIT ]]; do
  sleep 2
  ELAPSED=$((ELAPSED + 2))

  healthy=0
  health_code >/dev/null 2>&1 && healthy=$((healthy + 1))
  gateway_code >/dev/null 2>&1 && healthy=$((healthy + 1))
  tenant_code >/dev/null 2>&1 && healthy=$((healthy + 1))

  if [[ $healthy -eq 3 ]]; then
    echo ">> All services ready after ${ELAPSED}s"
    echo ">> CA.Identity    : $BE_URL"
    echo ">> CA.Gateway     : $GATEWAY_URL"
    echo ">> CA.TenantMgmt  : $TENANT_URL"
    echo ">> Press Ctrl+C to stop all services"

    # Wait for any process to exit
    wait
    exit $?
  fi
done

echo ">> Timeout waiting for services to start"
kill $PID_IDENTITY $PID_GATEWAY $PID_TENANT 2>/dev/null || true
exit 1
