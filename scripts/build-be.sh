#!/usr/bin/env bash
# Build ART-ERP-BE on macOS with the local .NET SDK.
# Usage:
#   ./scripts/build-be.sh              # Debug incremental build
#   ./scripts/build-be.sh build        # same as default
#   ./scripts/build-be.sh rebuild      # force rebuild (clean + --no-incremental)
#   ./scripts/build-be.sh prod         # Release publish
set -euo pipefail

SCRIPT_DIR="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"
BE_ROOT="$(cd "$SCRIPT_DIR/.." && pwd)"
SLN="$BE_ROOT/ART.ERP.sln"
API_CSPROJ="$BE_ROOT/src/Services/CA.Identity/CA.Identity.csproj"
PUBLISH_DIR="$BE_ROOT/publish"

MODE="${1:-build}"
case "$MODE" in
  build|debug|Debug) MODE="build" ;;
  rebuild|force|Rebuild) MODE="rebuild" ;;
  prod|release|Release|production) MODE="prod" ;;
  -h|--help|help)
    echo "Usage: $0 [build|rebuild|prod]"
    echo "  build    Debug incremental build (default)"
    echo "  rebuild  Force rebuild: clean + build --no-incremental"
    echo "  prod     Release publish -> $PUBLISH_DIR"
    exit 0
    ;;
  *)
    echo "Unknown mode: $MODE (use build|rebuild|prod)" >&2
    exit 1
    ;;
esac

if ! command -v dotnet >/dev/null 2>&1; then
  echo "dotnet SDK not found on PATH" >&2
  exit 1
fi

if [[ ! -f "$SLN" ]]; then
  echo "Solution not found: $SLN" >&2
  exit 1
fi

echo ">> ART-ERP-BE  mode=$MODE"
echo ">> SDK=$(dotnet --version)"
echo ">> SLN=$SLN"

case "$MODE" in
  build)
    dotnet build "$SLN" -c Debug --nologo
    echo ">> Build OK"
    echo "   DAL: $BE_ROOT/src/Shared/ART.ERP.DAL/bin/Debug/net11.0/ART.ERP.DAL.dll"
    echo "   Monitor: $BE_ROOT/src/Shared/CA.Monitor/bin/Debug/net11.0/CA.Monitor.dll"
    echo "   Identity: $BE_ROOT/src/Services/CA.Identity/bin/Debug/net11.0/CA.Identity.dll"
    echo "   Gateway: $BE_ROOT/src/Services/CA.Gateway/bin/Debug/net11.0/CA.Gateway.dll"
    ;;
  rebuild)
    dotnet clean "$SLN" -c Debug --nologo
    dotnet build "$SLN" -c Debug --no-incremental --nologo
    echo ">> Rebuild OK"
    echo "   DAL: $BE_ROOT/src/Shared/ART.ERP.DAL/bin/Debug/net11.0/ART.ERP.DAL.dll"
    echo "   Monitor: $BE_ROOT/src/Shared/CA.Monitor/bin/Debug/net11.0/CA.Monitor.dll"
    echo "   Identity: $BE_ROOT/src/Services/CA.Identity/bin/Debug/net11.0/CA.Identity.dll"
    echo "   Gateway: $BE_ROOT/src/Services/CA.Gateway/bin/Debug/net11.0/CA.Gateway.dll"
    ;;
  prod)
    rm -rf "$PUBLISH_DIR"
    mkdir -p "$PUBLISH_DIR"
    dotnet publish "$API_CSPROJ" -c Release -o "$PUBLISH_DIR" --nologo
    echo ">> Prod publish OK"
    echo "   Output: $PUBLISH_DIR"
    ;;
esac
