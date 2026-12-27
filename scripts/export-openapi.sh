#!/usr/bin/env bash
# Build ART-ERP-BE and export merged internal + partner OpenAPI documents.
# Does not start the API and does not expose Swagger at runtime.
set -euo pipefail

SCRIPT_DIR="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"
BE_ROOT="$(cd "$SCRIPT_DIR/.." && pwd)"
OUT_DIR="$BE_ROOT/artifacts/openapi"
PARTNER="$OUT_DIR/openapi-partner.json"

ensure_appsettings() {
  local dir="$1"
  if [[ ! -f "$dir/appsettings.json" ]]; then
    cp "$dir/appsettings.Sample.json" "$dir/appsettings.json"
    echo ">> Created appsettings.json from sample for OpenAPI generation: $dir"
  fi
}

ensure_appsettings "$BE_ROOT/src/Services/CA.Identity"
ensure_appsettings "$BE_ROOT/src/Services/CA.PM"
ensure_appsettings "$BE_ROOT/src/Services/CA.CRM"
ensure_appsettings "$BE_ROOT/src/Services/CA.MasterData"

"$SCRIPT_DIR/build-be.sh" build

mkdir -p "$OUT_DIR"

python3 - "$OUT_DIR" "$PARTNER" <<'PY'
import json, sys
from copy import deepcopy
from pathlib import Path

out_dir = Path(sys.argv[1])
partner_path = Path(sys.argv[2])
services = [
    ("CA.Identity", out_dir / "CA.Identity.json"),
    ("CA.PM", out_dir / "CA.PM.json"),
    ("CA.MasterData", out_dir / "CA.MasterData.json"),
    ("CA.CRM", out_dir / "CA.CRM.json"),
]
http_methods = {"get", "post", "put", "patch", "delete", "head", "options"}

def load(path: Path):
    if not path.is_file():
        raise SystemExit(f"OpenAPI document was not generated: {path}")
    return json.loads(path.read_text(encoding="utf-8"))

def rewrite_refs(node, mapping):
    if isinstance(node, dict):
        ref = node.get("$ref")
        if isinstance(ref, str) and ref.startswith("#/components/schemas/"):
            name = ref.rsplit("/", 1)[-1]
            if name in mapping:
                node["$ref"] = "#/components/schemas/" + mapping[name]
        for value in node.values():
            rewrite_refs(value, mapping)
    elif isinstance(node, list):
        for item in node:
            rewrite_refs(item, mapping)

def is_health(path: str) -> bool:
    value = path.rstrip("/") or "/"
    return value == "/health" or value.startswith("/health/")

merged = {
    "openapi": "3.2.0",
    "info": {
        "title": "ART.ERP API",
        "description": "Unified internal & partner REST API for ART-ERP platform.",
        "version": "1.0.0"
    },
    "paths": {},
    "components": {"schemas": {}},
    "tags": [],
}
seen_tags = set()

for service, path in services:
    doc = load(path)
    merged["openapi"] = doc.get("openapi") or merged["openapi"]
    schemas = ((doc.get("components") or {}).get("schemas") or {})
    mapping = {}
    for name, schema in schemas.items():
        existing = merged["components"]["schemas"].get(name)
        if existing is None:
            merged["components"]["schemas"][name] = deepcopy(schema)
        elif existing != schema:
            mapping[name] = f"{service}_{name}"
            merged["components"]["schemas"][mapping[name]] = deepcopy(schema)
    service_doc = deepcopy(doc)
    if mapping:
        rewrite_refs(service_doc, mapping)
        for old, new in mapping.items():
            if old in (service_doc.get("components") or {}).get("schemas", {}):
                service_doc["components"]["schemas"][new] = service_doc["components"]["schemas"].pop(old)

    for tag in service_doc.get("tags") or []:
        name = tag.get("name") if isinstance(tag, dict) else None
        if name and name not in seen_tags:
            merged["tags"].append(tag)
            seen_tags.add(name)

    for api_path, item in (service_doc.get("paths") or {}).items():
        if is_health(api_path) and (service != "CA.Identity" or api_path.rstrip("/") != "/health"):
            continue
        if not isinstance(item, dict):
            continue
        dest = merged["paths"].setdefault(api_path, {})
        dest["x-art-service"] = dest.get("x-art-service") or service
        if dest["x-art-service"] != service and not is_health(api_path):
            raise SystemExit(f"OpenAPI path collision on {api_path}: {dest['x-art-service']} vs {service}")
        for key, value in item.items():
            if key in http_methods:
                if key in dest and dest.get("x-art-service") != service:
                    raise SystemExit(f"OpenAPI operation collision on {key.upper()} {api_path}")
                op = deepcopy(value) if isinstance(value, dict) else value
                if isinstance(op, dict):
                    op["x-art-service"] = service
                dest[key] = op
            elif key not in dest:
                dest[key] = deepcopy(value)

if not merged["components"]["schemas"]:
    merged.pop("components")
if not merged["tags"]:
    merged.pop("tags")

full_path = out_dir / "openapi.json"
full_path.write_text(json.dumps(merged, indent=2, ensure_ascii=False) + "\n", encoding="utf-8")

partner = deepcopy(merged)
kept = {}
for api_path, item in (partner.get("paths") or {}).items():
    if api_path.startswith("/api/v1/") and not api_path.startswith("/api/v1/auth"):
        kept[api_path] = item
partner["paths"] = kept
partner["info"] = dict(partner.get("info") or {})
partner["info"]["title"] = (partner["info"].get("title") or "ART.ERP.API") + " Partner"
partner_path.write_text(json.dumps(partner, indent=2, ensure_ascii=False) + "\n", encoding="utf-8")
print(f"full={full_path} paths={len(merged['paths'])}")
print(f"partner={partner_path} paths={len(kept)}")
PY
