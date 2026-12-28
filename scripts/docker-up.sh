#!/usr/bin/env bash
# Local Docker run for ART-ERP-BE + SQL Server. Replaces IIS Express for the new backend.
set -euo pipefail

SCRIPT_DIR="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"
BE_ROOT="$(cd "$SCRIPT_DIR/.." && pwd)"

if ! command -v docker >/dev/null 2>&1; then
  echo "docker not found on PATH" >&2
  exit 1
fi

if [[ -z "${MSSQL_SA_PASSWORD:-}" ]]; then
  echo "Set MSSQL_SA_PASSWORD before running docker-up.sh" >&2
  exit 1
fi

if [[ -z "${JWT_SECRET_KEY:-}" ]]; then
  echo "Set JWT_SECRET_KEY before running docker-up.sh" >&2
  exit 1
fi

cd "$BE_ROOT"
docker compose up --build -d
echo "API     http://127.0.0.1:5080/health"
echo "Gateway http://127.0.0.1:5100/health"
echo "Tempo   http://127.0.0.1:3200"
echo "Loki    http://127.0.0.1:3100"
echo "Grafana http://127.0.0.1:3000"
