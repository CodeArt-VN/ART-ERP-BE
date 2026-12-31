#!/usr/bin/env bash
# Run ART-ERP-BE microservices on macOS.
# Usage:
#   ./scripts/run-be.sh           # start all services if /health is down
#   ./scripts/run-be.sh --health  # probe only
set -euo pipefail

SCRIPT_DIR="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"
BE_ROOT="$(cd "$SCRIPT_DIR/.." && pwd)"
ENV_FILE="$BE_ROOT/.env"

# Load KEY=VALUE from ART-ERP-BE/.env into the process environment.
# Do not `source` the file: connection strings contain `;` and spaces.
# ASP.NET Core reads env vars after appsettings.json, so these values override.
load_env_file() {
  local file="$1"
  local line key value loaded=0

  if [[ ! -f "$file" ]]; then
    echo "Missing env file: $file (copy from .env.example)" >&2
    return 1
  fi

  while IFS= read -r line || [[ -n "$line" ]]; do
    line="${line%$'\r'}"
    [[ -z "${line//[[:space:]]/}" ]] && continue
    [[ "$line" =~ ^[[:space:]]*# ]] && continue
    if [[ "$line" =~ ^[[:space:]]*export[[:space:]]+ ]]; then
      line="${line#*export}"
      line="${line#"${line%%[![:space:]]*}"}"
    fi
    if [[ "$line" != *=* ]]; then
      echo "Invalid env line in $file (expected KEY=VALUE)" >&2
      return 1
    fi
    key="${line%%=*}"
    value="${line#*=}"
    key="${key#"${key%%[![:space:]]*}"}"
    key="${key%"${key##*[![:space:]]}"}"
    if [[ ! "$key" =~ ^[A-Za-z_][A-Za-z0-9_]*$ ]]; then
      echo "Invalid env key in $file: $key" >&2
      return 1
    fi
    if [[ "$value" =~ ^\".*\"$ ]]; then
      value="${value:1:${#value}-2}"
    elif [[ "$value" =~ ^\'.*\'$ ]]; then
      value="${value:1:${#value}-2}"
    fi
    export "$key=$value"
    loaded=$((loaded + 1))
  done < "$file"

  echo ">> Loaded $loaded vars from $file (override appsettings)"
}

# Microservice projects and ports
IDENTITY_CSPROJ="$BE_ROOT/src/Services/CA.Identity/CA.Identity.csproj"
GATEWAY_CSPROJ="$BE_ROOT/src/Services/CA.Gateway/CA.Gateway.csproj"
TENANT_MGMT_CSPROJ="$BE_ROOT/src/Services/CA.TenantManagement/CA.TenantManagement.csproj"
PM_CSPROJ="$BE_ROOT/src/Services/CA.PM/CA.PM.csproj"
MASTERDATA_CSPROJ="$BE_ROOT/src/Services/CA.MasterData/CA.MasterData.csproj"
CRM_CSPROJ="$BE_ROOT/src/Services/CA.CRM/CA.CRM.csproj"
OSM_CSPROJ="$BE_ROOT/src/Services/CA.OSM/CA.OSM.csproj"
OSM_EXEC_CSPROJ="$BE_ROOT/src/Services/CA.OSM.Execution/CA.OSM.Execution.csproj"

# Health probe does not need secrets. Start path loads .env later.
BE_URL="${ART_ERP_BE_URL:-http://127.0.0.1:5080}"
HEALTH_URL="${BE_URL%/}/health"
GATEWAY_URL="${ART_ERP_GATEWAY_URL:-http://127.0.0.1:5100}/health"
TENANT_URL="${ART_ERP_TENANT_URL:-http://127.0.0.1:5081}/health"
PM_URL="${ART_ERP_PM_URL:-http://127.0.0.1:5082}/health"
MASTERDATA_URL="${ART_ERP_MASTERDATA_URL:-http://127.0.0.1:5084}/health"
CRM_URL="${ART_ERP_CRM_URL:-http://127.0.0.1:5085}/health"
OSM_URL="${ART_ERP_OSM_URL:-http://127.0.0.1:5086}/health"
OSM_EXEC_URL="${ART_ERP_OSM_EXEC_URL:-http://127.0.0.1:5087}/health"

health_code() {
  curl -s -o /dev/null -w '%{http_code}' --max-time 3 "$HEALTH_URL" || true
}

gateway_code() {
  curl -s -o /dev/null -w '%{http_code}' --max-time 3 "$GATEWAY_URL" || true
}

tenant_code() {
  curl -s -o /dev/null -w '%{http_code}' --max-time 3 "$TENANT_URL" || true
}

pm_code() {
  curl -s -o /dev/null -w '%{http_code}' --max-time 3 "$PM_URL" || true
}

masterdata_code() {
  curl -s -o /dev/null -w '%{http_code}' --max-time 3 "$MASTERDATA_URL" || true
}

crm_code() {
  curl -s -o /dev/null -w '%{http_code}' --max-time 3 "$CRM_URL" || true
}

osm_code() {
  curl -s -o /dev/null -w '%{http_code}' --max-time 3 "$OSM_URL" || true
}

osm_exec_code() {
  curl -s -o /dev/null -w '%{http_code}' --max-time 3 "$OSM_EXEC_URL" || true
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

probe_pm() {
  local code
  code="$(pm_code)"
  if [[ "$code" == "200" ]]; then
    echo "CA.PM up  $PM_URL"
    return 0
  fi
  echo "CA.PM down  $PM_URL  http=${code:-none}"
  return 1
}

probe_masterdata() {
  local code
  code="$(masterdata_code)"
  if [[ "$code" == "200" ]]; then
    echo "CA.MasterData up  $MASTERDATA_URL"
    return 0
  fi
  echo "CA.MasterData down  $MASTERDATA_URL  http=${code:-none}"
  return 1
}

probe_crm() {
  local code
  code="$(crm_code)"
  if [[ "$code" == "200" ]]; then
    echo "CA.CRM up  $CRM_URL"
    return 0
  fi
  echo "CA.CRM down  $CRM_URL  http=${code:-none}"
  return 1
}

probe_osm() {
  local code
  code="$(osm_code)"
  if [[ "$code" == "200" ]]; then
    echo "CA.OSM up  $OSM_URL"
    return 0
  fi
  echo "CA.OSM down  $OSM_URL  http=${code:-none}"
  return 1
}

probe_osm_exec() {
  local code
  code="$(osm_exec_code)"
  if [[ "$code" == "200" ]]; then
    echo "CA.OSM.Execution up  $OSM_EXEC_URL"
    return 0
  fi
  echo "CA.OSM.Execution down  $OSM_EXEC_URL  http=${code:-none}"
  return 1
}

if [[ "${1:-}" == "--health" || "${1:-}" == "health" ]]; then
  set +e
  probe
  exit_code=$?
  probe_gateway
  gw_exit=$?
  probe_tenant
  tm_exit=$?
  probe_pm
  pm_exit=$?
  probe_masterdata
  md_exit=$?
  probe_crm
  crm_exit=$?
  probe_osm
  osm_exit=$?
  probe_osm_exec
  osm_exec_exit=$?
  exit $(( exit_code | gw_exit | tm_exit | pm_exit | md_exit | crm_exit | osm_exit | osm_exec_exit ))
fi

if [[ "${1:-}" == "-h" || "${1:-}" == "--help" || "${1:-}" == "help" ]]; then
  echo "Usage: $0 [--health]"
  echo "  (default)  load .env, then start all services if health is not 200"
  echo "  --health   probe only"
  exit 0
fi

if [[ -n "${1:-}" ]]; then
  echo "Unknown arg: $1 (use --health)" >&2
  exit 1
fi

load_env_file "$ENV_FILE"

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
for PORT in 5080 5100 5081 5082 5084 5085 5086 5087; do
  PID_ON_PORT=$(lsof -ti :$PORT 2>/dev/null || true)
  if [[ -n "$PID_ON_PORT" ]]; then
    echo ">> Killing existing process on port $PORT (PIDs: $PID_ON_PORT)"
    kill $PID_ON_PORT 2>/dev/null || true
    sleep 1
  fi
done

# Check if all services are already running
if probe && probe_gateway && probe_tenant && probe_pm && probe_masterdata && probe_crm && probe_osm && probe_osm_exec; then
  echo "All services already running — do not start a second instance."
  exit 0
fi

# Ensure appsettings.json exists for each service
for SVC_DIR in "CA.Identity" "CA.Gateway" "CA.TenantManagement" "CA.PM" "CA.MasterData" "CA.CRM" "CA.OSM" "CA.OSM.Execution"; do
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

# Build once so services do not race on shared projects and OpenAPI files exist before Gateway starts.
"$SCRIPT_DIR/build-be.sh" build

# Start CA.Identity (port 5080) in background
echo ">> Starting CA.Identity on port 5080..."
cd "$BE_ROOT/src/Services/CA.Identity"
dotnet run --project "$IDENTITY_CSPROJ" --no-build --launch-profile http &
PID_IDENTITY=$!

# Start CA.Gateway (port 5100) in background
echo ">> Starting CA.Gateway on port 5100..."
cd "$BE_ROOT/src/Services/CA.Gateway"
dotnet run --project "$GATEWAY_CSPROJ" --no-build --launch-profile http &
PID_GATEWAY=$!

# Start CA.TenantManagement (port 5081) in background
echo ">> Starting CA.TenantManagement on port 5081..."
cd "$BE_ROOT/src/Services/CA.TenantManagement"
dotnet run --project "$TENANT_MGMT_CSPROJ" --no-build --launch-profile http &
PID_TENANT=$!

# Start CA.PM (port 5082) in background
echo ">> Starting CA.PM on port 5082..."
cd "$BE_ROOT/src/Services/CA.PM"
dotnet run --project "$PM_CSPROJ" --no-build --launch-profile http &
PID_PM=$!

echo ">> Starting CA.MasterData on port 5084..."
cd "$BE_ROOT/src/Services/CA.MasterData"
dotnet run --project "$MASTERDATA_CSPROJ" --no-build --launch-profile http &
PID_MASTERDATA=$!

echo ">> Starting CA.CRM on port 5085..."
cd "$BE_ROOT/src/Services/CA.CRM"
dotnet run --project "$CRM_CSPROJ" --no-build --launch-profile http &
PID_CRM=$!

echo ">> Starting CA.OSM on port 5086..."
cd "$BE_ROOT/src/Services/CA.OSM"
dotnet run --project "$OSM_CSPROJ" --no-build --launch-profile http &
PID_OSM=$!

echo ">> Starting CA.OSM.Execution on port 5087..."
cd "$BE_ROOT/src/Services/CA.OSM.Execution"
dotnet run --project "$OSM_EXEC_CSPROJ" --no-build --launch-profile http &
PID_OSM_EXEC=$!

echo ">> PIDs: Identity=$PID_IDENTITY Gateway=$PID_GATEWAY Tenant=$PID_TENANT PM=$PID_PM MasterData=$PID_MASTERDATA CRM=$PID_CRM OSM=$PID_OSM OSM.Execution=$PID_OSM_EXEC"
echo ">> Waiting for services to be ready..."

# Wait for all services to be healthy
MAX_WAIT=60
ELAPSED=0
while [[ $ELAPSED -lt $MAX_WAIT ]]; do
  sleep 2
  ELAPSED=$((ELAPSED + 2))

  for pid in $PID_IDENTITY $PID_GATEWAY $PID_TENANT $PID_PM $PID_MASTERDATA $PID_CRM $PID_OSM $PID_OSM_EXEC; do
    if ! kill -0 "$pid" 2>/dev/null; then
      echo ">> Service process $pid exited during startup" >&2
      kill $PID_IDENTITY $PID_GATEWAY $PID_TENANT $PID_PM $PID_MASTERDATA $PID_CRM $PID_OSM $PID_OSM_EXEC 2>/dev/null || true
      exit 1
    fi
  done

  healthy=0
  failed=""
  for check in probe probe_gateway probe_tenant probe_pm probe_masterdata probe_crm probe_osm probe_osm_exec; do
    if "$check" >/dev/null 2>&1; then
      healthy=$((healthy + 1))
    else
      failed="$failed $check"
    fi
  done

  if [[ $healthy -eq 8 ]]; then
    echo ">> All services ready after ${ELAPSED}s"
    echo ">> CA.Identity         : $BE_URL"
    echo ">> CA.Gateway          : $GATEWAY_URL"
    echo ">> CA.TenantMgmt       : $TENANT_URL"
    echo ">> CA.PM               : $PM_URL"
    echo ">> CA.MasterData       : $MASTERDATA_URL"
    echo ">> CA.CRM              : $CRM_URL"
    echo ">> CA.OSM              : $OSM_URL"
    echo ">> CA.OSM.Execution    : $OSM_EXEC_URL"
    echo ">> Press Ctrl+C to stop all services (terminal close will also kill them)"

    stop_children() {
      kill $PID_IDENTITY $PID_GATEWAY $PID_TENANT $PID_PM $PID_MASTERDATA $PID_CRM $PID_OSM $PID_OSM_EXEC 2>/dev/null || true
    }
    trap 'stop_children; exit 0' INT TERM

    # Keep the script alive while children run. `wait` with set -e can exit early.
    while true; do
      for pid in $PID_IDENTITY $PID_GATEWAY $PID_TENANT $PID_PM $PID_MASTERDATA $PID_CRM $PID_OSM $PID_OSM_EXEC; do
        if ! kill -0 "$pid" 2>/dev/null; then
          echo ">> Service process $pid exited" >&2
          stop_children
          exit 1
        fi
      done
      sleep 2
    done
  fi
done

echo ">> Timeout waiting for services to start"
for check in probe probe_gateway probe_tenant probe_pm probe_masterdata probe_crm probe_osm probe_osm_exec; do
  "$check" || true
done
kill $PID_IDENTITY $PID_GATEWAY $PID_TENANT $PID_PM $PID_MASTERDATA $PID_CRM $PID_OSM $PID_OSM_EXEC 2>/dev/null || true
exit 1
