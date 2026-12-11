#!/bin/bash
# Runs inside the Linux container (see Dockerfile and run-in-docker.ps1), from the repository root:
#   1. the gate: dotnet format, build and test;
#   2. the Linux export and package (build-linux.ps1), with its headless smoke check, and a windowed one
#      under Xvfb with lavapipe that only warns on failure;
#   3. a non-blocking smoke run with Vulkan hidden, to see the Compatibility fallback work;
#   4. the keyring tests against a throwaway gnome-keyring (keyring-tests.sh).
# The archive, its .sha256 and the logs are copied to /out. Exits 1 if a blocking step failed.
# Usage: container-run.sh <version> [steps], where steps is a comma list of gate,package,fallback,keyring.
set -u

version="${1:?version}"
steps="${2:-gate,package,fallback,keyring}"
summary=()
failed=0

has() { [[ ",$steps," == *",$1,"* ]]; }

step() {
    # $1: name; $2: blocking or optional; the rest: the command. Its output goes to /out/<name>.log too.
    local name="$1" kind="$2"
    shift 2
    echo
    echo "==== $name ===="
    "$@" 2>&1 | tee "/out/$name.log"
    local code=${PIPESTATUS[0]}
    if [ "$code" -eq 0 ]; then
        summary+=("ok    $name")
    elif [ "$kind" = optional ]; then
        summary+=("warn  $name (exit $code, non-blocking)")
    else
        summary+=("FAIL  $name (exit $code)")
        failed=1
    fi
    return "$code"
}

gate() {
    dotnet format Concessionaire.sln --verify-no-changes &&
        dotnet build Concessionaire.sln --nologo -v q &&
        dotnet test Concessionaire.sln --no-build --nologo -v q
}

package() {
    # Xvfb gives the windowed smoke check a display; Mesa's lavapipe is the only Vulkan driver here.
    xvfb-run -a -s "-screen 0 1280x720x24" \
        pwsh -NoProfile -File tools/build/build-linux.ps1 -Version "$version" -SkipGate -WindowedSmoke Optional
}

fallback() {
    # No Vulkan driver at all: Godot must fall back to OpenGL (llvmpipe) and the smoke line must say so.
    local out=/tmp/smoke-fallback.txt
    VK_ICD_FILENAMES=/nonexistent.json VK_DRIVER_FILES=/nonexistent.json \
        xvfb-run -a -s "-screen 0 1280x720x24" \
        timeout 120 build/linux/ConcessionairesCrime.x86_64 -- --smoke --smoke-frames=60 >"$out" 2>&1
    local code=$?
    grep -E "SMOKE|renderer" "$out"
    [ "$code" -eq 0 ] && grep -q "fallback from forward_plus" "$out"
}

has gate && step gate blocking gate
if has package; then
    step package blocking package
    cp -f build/ConcessionairesCrime-*-linux-x86_64.tar.gz build/ConcessionairesCrime-*-linux-x86_64.tar.gz.sha256 /out/ 2>/dev/null
fi
if has fallback && [ -x build/linux/ConcessionairesCrime.x86_64 ]; then
    step fallback optional fallback
fi
if has keyring; then
    step keyring blocking bash tools/linux/keyring-tests.sh "$(pwd)/build/linux/ConcessionairesCrime.x86_64"
fi

echo
echo "==== summary ===="
printf '%s\n' "${summary[@]}" | tee /out/summary.txt
exit $failed
