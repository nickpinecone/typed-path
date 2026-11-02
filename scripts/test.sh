#!/usr/bin/env bash
# Runs the test suite.
set -euo pipefail

cd "$(dirname "${BASH_SOURCE[0]}")/.."

dotnet test src/TypedPath.slnx -c Release "$@"
