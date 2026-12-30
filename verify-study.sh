#!/usr/bin/env bash
set -euo pipefail
cd "$(dirname "$0")"
dotnet run --project verify -c Release -- evidence/run1 evidence/run2
dotnet run --project Replay -c Release -- evidence
dotnet run --project batch -c Release -- verify evidence/batch.jsonl
dotnet run --project batch -c Release --no-build -- verify evidence/s-repaired.jsonl repaired
echo "All offline checks passed."
