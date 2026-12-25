#!/usr/bin/env bash
# Build ART-ERP-BE and export internal + partner OpenAPI documents.
# Does not start the API and does not expose Swagger at runtime.
set -euo pipefail

SCRIPT_DIR="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"
BE_ROOT="$(cd "$SCRIPT_DIR/.." && pwd)"
OUT_DIR="$BE_ROOT/artifacts/openapi"
PARTNER="$OUT_DIR/openapi-partner.json"

API_DIR="$BE_ROOT/src/Services/CA.Identity"
if [[ ! -f "$API_DIR/appsettings.json" ]]; then
  cp "$API_DIR/appsettings.Sample.json" "$API_DIR/appsettings.json"
  echo ">> Created appsettings.json from sample for OpenAPI generation"
fi

"$SCRIPT_DIR/build-be.sh" build

mkdir -p "$OUT_DIR"

FULL=""
for candidate in "$OUT_DIR/CA.Identity.json" "$OUT_DIR/openapi.json" "$BE_ROOT/src/Services/CA.Identity/CA.Identity.json"; do
  if [[ -f "$candidate" ]]; then
    FULL="$candidate"
    break
  fi
done

if [[ -z "$FULL" ]]; then
  echo "OpenAPI document was not generated under $OUT_DIR" >&2
  ls -la "$OUT_DIR" >&2 || true
  exit 1
fi

cp "$FULL" "$OUT_DIR/openapi.json"

python3 - "$OUT_DIR/openapi.json" "$PARTNER" <<'PY'
import json, sys
src, dest = sys.argv[1], sys.argv[2]
doc = json.loads(open(src, encoding="utf-8").read())
paths = doc.get("paths") or {}
kept = {}
for path, item in paths.items():
    if path.startswith("/api/v1/") and not path.startswith("/api/v1/auth"):
        kept[path] = item
doc["paths"] = kept
doc["info"] = dict(doc.get("info") or {})
doc["info"]["title"] = (doc["info"].get("title") or "CA.Identity") + " Partner"
open(dest, "w", encoding="utf-8").write(json.dumps(doc, indent=2, ensure_ascii=False) + "\n")
print(f"full={src}")
print(f"partner={dest} paths={len(kept)}")
PY
