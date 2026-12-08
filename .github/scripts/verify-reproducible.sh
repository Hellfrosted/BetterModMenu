#!/usr/bin/env bash
# Builds BetterModMenu twice in two different checkout paths and fails if the
# resulting DLL or release zip differ byte-for-byte.
#
# The first build runs in the current directory (so callers can reuse its
# packaged zip in artifacts/). The second build runs in a copy at a different
# path length, which catches absolute-path leakage into the assembly (the
# reason BetterModMenu.csproj sets PathMap for Release).
set -euo pipefail

# Release builds must use the NuGet reference assemblies, never a local game install.
unset STS2_DLL_PATH || true

build_and_hash() {
    local dir="$1"
    (
        cd "$dir"
        rm -rf .godot/mono/temp artifacts
        # Exact bracket-version pins in the csproj (plus the pinned SDK) make
        # this restore reproducible without a lockfile, whose graph would
        # flip between local real-sts2.dll builds and CI RefLib builds.
        # Build output goes to stderr so stdout carries only the hashes below.
        dotnet restore BetterModMenu.csproj 1>&2
        dotnet build BetterModMenu.csproj -c Release --no-restore -p:PackageModOnBuild=true 1>&2
        local dll_hash zip_path zip_hash
        dll_hash="$(sha256sum .godot/mono/temp/bin/Release/BetterModMenu.dll | cut -d' ' -f1)"
        zip_path="$(find artifacts -maxdepth 1 -name 'BetterModMenu_v*.zip' ! -name '*_cloud.zip' | head -n 1)"
        if [[ -z "$zip_path" ]]; then
            echo "No packaged zip found under artifacts/" >&2
            exit 1
        fi
        zip_hash="$(sha256sum "$zip_path" | cut -d' ' -f1)"
        echo "$dll_hash $zip_hash"
    )
}

echo "== First build (current directory) =="
HASHES_1="$(build_and_hash "$(pwd)")"
echo "DLL/ZIP SHA-256: $HASHES_1"

VERIFY_ROOT="$(mktemp -d)"
trap 'rm -rf "$VERIFY_ROOT" 2>/dev/null || true' EXIT
VERIFY_DIR="$VERIFY_ROOT/a-completely-different-checkout-path-for-verification"
mkdir -p "$VERIFY_DIR"
tar --exclude=.git --exclude=.godot --exclude=artifacts --exclude=mod-uploader.log -cf - . \
    | tar -xf - -C "$VERIFY_DIR"

echo "== Second build ($VERIFY_DIR) =="
HASHES_2="$(build_and_hash "$VERIFY_DIR")"
echo "DLL/ZIP SHA-256: $HASHES_2"

if [[ "$HASHES_1" != "$HASHES_2" ]]; then
    echo "Reproducibility check FAILED: builds differ." >&2
    echo "  first : $HASHES_1" >&2
    echo "  second: $HASHES_2" >&2
    exit 1
fi
echo "Reproducibility check passed: DLL and zip are bit-identical across checkout paths."
