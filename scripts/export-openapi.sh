#!/usr/bin/env bash
# Build ART-ERP-BE and generate one OpenAPI document per service in artifacts/openapi/.
# Does not start the API and does not expose Swagger at runtime.
set -euo pipefail

SCRIPT_DIR="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"
BE_ROOT="$(cd "$SCRIPT_DIR/.." && pwd)"
OUT_DIR="$BE_ROOT/artifacts/openapi"
SERVICES=(CA.Identity CA.TenantManagement CA.PM CA.CRM CA.MasterData CA.OSM CA.OSM.Execution)

ensure_appsettings() {
  local dir="$1"
  if [[ ! -f "$dir/appsettings.json" ]]; then
    cp "$dir/appsettings.Sample.json" "$dir/appsettings.json"
    echo ">> Created appsettings.json from sample for OpenAPI generation: $dir"
  fi
}

for service in "${SERVICES[@]}"; do
  ensure_appsettings "$BE_ROOT/src/Services/$service"
done

"$SCRIPT_DIR/build-be.sh" build

for service in "${SERVICES[@]}"; do
  file="$OUT_DIR/$service.json"
  if [[ ! -f "$file" ]]; then
    echo "OpenAPI document was not generated: $file" >&2
    exit 1
  fi
  echo "$file"
done
