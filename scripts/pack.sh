#!/usr/bin/env bash
# Packs the NuGet package into ./artifacts and checks its contents.
set -euo pipefail

cd "$(dirname "${BASH_SOURCE[0]}")/.."

if ! command -v unzip >/dev/null 2>&1; then
    echo "error: unzip is required to verify the package" >&2
    exit 1
fi

rm -rf artifacts
dotnet pack src/TypedPath.SourceGen -c Release -o artifacts "$@"

package="$(find artifacts -maxdepth 1 -name '*.nupkg' -print -quit)"
if [[ -z "$package" ]]; then
    echo "error: no package was produced" >&2
    exit 1
fi

# Capture the listing instead of piping into grep -q: pipefail turns the SIGPIPE from an
# early-exiting grep into a failure.
listing="$(unzip -l "$package")"

if [[ "$listing" != *"analyzers/dotnet/cs/"*".dll"* ]]; then
    echo "error: the analyzer assembly is missing from $package" >&2
    exit 1
fi

if [[ "$listing" != *"buildTransitive/Pinecone.TypedPath.props"* ]]; then
    echo "error: the buildTransitive props file is missing from $package" >&2
    exit 1
fi

echo "Package written to $(pwd)/$package"
