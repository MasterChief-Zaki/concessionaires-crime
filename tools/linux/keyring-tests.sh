#!/bin/bash
# Keyring tests in the Linux container, against a throwaway gnome-keyring in a throwaway home:
#   unlocked  save, read, replace and forget a key (LibSecretServiceTests), and the game logs
#             that keys can be remembered;
#   locked    the same keyring, locked: nothing is used and the game falls back to session-only;
#   absent    no session bus at all: session-only, and the game still starts.
# Run from the repository root after a build. With a game binary as $1, each state also runs the
# headless smoke check and looks for the game's keyring line in its log.
# Never touches a real keyring: each run has its own HOME and D-Bus session, and the tests their own account.
set -u

bin="${1:-}"
results=()
failed=0

record() {
    results+=("$1")
    case "$1" in FAIL*) failed=1 ;; esac
}

run_tests() {
    # $1: the state the tests expect.
    CONCESSIONAIRE_KEYRING_TEST="$1" dotnet test tests/Concessionaire.Llm.Tests --no-build --nologo -v q \
        --filter "FullyQualifiedName~LibSecretServiceTests" --logger "console;verbosity=normal" 2>&1 | tee "/tmp/keyring-$1.txt"
    local code=${PIPESTATUS[0]}
    # Exactly one test must have run (the other two skip): a run that skipped everything proves nothing.
    if [ "$code" -eq 0 ] && grep -qE "^\s*Passed:\s*1\s*$" "/tmp/keyring-$1.txt"; then
        record "ok   keyring $1: tests passed"
    else
        record "FAIL keyring $1: tests failed (exit $code)"
    fi
}

smoke() {
    # $1: the state; $2: the log line the game must print.
    [ -n "$bin" ] && [ -x "$bin" ] || return 0
    local out="/tmp/smoke-keyring-$1.txt"
    timeout 120 "$bin" --headless -- --smoke >"$out" 2>&1
    local code=$?
    if [ "$code" -eq 0 ] && grep -q "SMOKE OK" "$out" && grep -qF "$2" "$out"; then
        record "ok   keyring $1: the game started and said \"$2\""
    else
        record "FAIL keyring $1: smoke exit $code; expected \"$2\" (see below)"
        grep -E "openrouter|SMOKE" "$out" | head -20
    fi
}

dotnet build tests/Concessionaire.Llm.Tests --nologo -v q || exit 1

home=$(mktemp -d)
trap 'rm -rf "$home"' EXIT

# Absent: no session bus, no display, so libsecret cannot reach any Secret Service.
(
    export HOME="$home/absent"
    mkdir -p "$HOME"
    unset DBUS_SESSION_BUS_ADDRESS DISPLAY WAYLAND_DISPLAY
    run_tests absent
    smoke absent "no keyring is available; keys are kept for this session only"
    printf '%s\n' "${results[@]}" >"$home/absent.results"
)

# Unlocked, then locked: one D-Bus session with a gnome-keyring unlocked by a throwaway password.
cat >"$home/session.sh" <<'EOF'
set -u
. "$1"
export HOME="$2/session"
mkdir -p "$HOME"
unset DISPLAY WAYLAND_DISPLAY
# Starts the daemon with a fresh "login" collection, unlocked.
eval "$(printf 'throwaway-test-password' | gnome-keyring-daemon --unlock --components=secrets)"
export GNOME_KEYRING_CONTROL
secrets=org.freedesktop.secrets
# The daemon forks before it owns its bus name. Wait for it: a call any sooner would D-Bus-activate a
# second daemon, whose login collection is locked.
for _ in $(seq 1 50); do
    dbus-send --session --print-reply --dest=org.freedesktop.DBus /org/freedesktop/DBus \
        org.freedesktop.DBus.NameHasOwner string:$secrets 2>/dev/null | grep -q "boolean true" && break
    sleep 0.2
done
service=/org/freedesktop/secrets
login=$service/collection/login
# Make "login" the default collection, as a desktop session does.
dbus-send --session --print-reply --dest=$secrets $service org.freedesktop.Secret.Service.SetAlias \
    string:default objpath:$login >/dev/null || echo "warning: could not set the default alias"

run_tests unlocked
smoke unlocked "keys can be remembered in the desktop keyring"

dbus-send --session --print-reply --dest=$secrets $service org.freedesktop.Secret.Service.Lock \
    array:objpath:$login >/dev/null || echo "warning: could not lock the collection"
run_tests locked
smoke locked "the keyring is locked; keys are kept for this session only"
printf '%s\n' "${results[@]}" >"$2/session.results"
EOF

# The helpers travel to the session shell as a sourced file.
{
    declare -f record run_tests smoke
    printf 'bin=%q\nresults=()\nfailed=0\n' "$bin"
} >"$home/helpers.sh"
dbus-run-session -- bash "$home/session.sh" "$home/helpers.sh" "$home"

echo
echo "Keyring results:"
for file in "$home/absent.results" "$home/session.results"; do
    if [ -f "$file" ]; then
        cat "$file"
        grep -q '^FAIL' "$file" && failed=1
    else
        echo "FAIL $(basename "$file" .results): no results"
        failed=1
    fi
done
exit $failed
