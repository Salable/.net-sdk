#!/usr/bin/env bash
# Regenerate the Kiota client from the pinned OpenAPI document.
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

ruby scripts/patch-invoices-query-key.rb
