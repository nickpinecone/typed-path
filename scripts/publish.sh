#!/usr/bin/env bash
# Builds, tests, packs and publishes Pinecone.TypedPath to nuget.org.
#
# Usage:
#   NUGET_API_KEY=... ./scripts/publish.sh
#
# The version comes from <Version> in src/Directory.Build.props. The working tree must be clean.
set -euo pipefail

cd "$(dirname "${BASH_SOURCE[0]}")/.."

if [[ -z "${NUGET_API_KEY:-}" ]]; then
    echo "error: NUGET_API_KEY is not set" >&2
    exit 1
fi

if [[ -n "$(git status --porcelain)" ]]; then
    echo "error: the working tree is not clean; commit or stash your changes first" >&2
    exit 1
fi

version="$(sed -n 's:.*<Version>\(.*\)</Version>.*:\1:p' src/Directory.Build.props | head -n 1)"
if [[ -z "$version" ]]; then
    echo "error: could not read <Version> from src/Directory.Build.props" >&2
    exit 1
fi

package="artifacts/Pinecone.TypedPath.$version.nupkg"

echo "Building Pinecone.TypedPath $version"
./scripts/build.sh
./scripts/test.sh --no-build
./scripts/pack.sh --no-build

if [[ ! -f "$package" ]]; then
    echo "error: $package was not produced" >&2
    exit 1
fi

echo "Pushing $version to nuget.org"
dotnet nuget push "$package" \
    --api-key "$NUGET_API_KEY" \
    --source https://api.nuget.org/v3/index.json \
    --skip-duplicate

echo "Push completed for Pinecone.TypedPath $version"
