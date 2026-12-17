#!/usr/bin/env bash
# Regenerate the Kiota client from openapi.yaml. Download and prepare it first; see CONTRIBUTING.md.
set -euo pipefail

root="$(cd "$(dirname "$0")/.." && pwd)"
cd "$root"

kiota="${KIOTA:-kiota}"

"$kiota" generate \
  --openapi ./openapi.yaml \
  --output ./src/Salable.Sdk/Generated \
  --language CSharp \
  --class-name SalableClient \
  --namespace-name Salable.Client \
  --clean-output \
  --exclude-backward-compatible \
  --log-level error
