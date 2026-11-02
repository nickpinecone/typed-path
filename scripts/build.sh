#!/usr/bin/env bash
# Builds the generator, the sample and the tests.
set -euo pipefail

cd "$(dirname "${BASH_SOURCE[0]}")/.."

dotnet build src/TypedPath.slnx -c Release "$@"
