#!/usr/bin/env bash
# Builds the engine and the desktop game, then runs every check side by side. Takes about a minute on four cores.
# Needs tools/setup-linux.sh once. Prints one line per check, and the end of the log of any check that failed.
set -uo pipefail
cd "$(dirname "$0")/.."
export DOTNET_CLI_TELEMETRY_OPTOUT=1 DOTNET_NOLOGO=1

client=src/Transport.Client.Godot
logs=$(mktemp -d)
trap 'rm -rf "$logs"' EXIT

check() { # name, command...
    local name=$1 start=$SECONDS
    shift
    if "$@" >"$logs/$name" 2>&1; then
        echo "PASS $name ($((SECONDS - start)) s)"
    else
        touch "$logs/failed"
        printf 'FAIL %s\n%s\n' "$name" "$(tail -n 30 "$logs/$name")"
    fi
}
cli() { dotnet run -c Release --no-build --project src/Transport.CLI -- "$@"; }
examples() {
    cli 12345 || return 1
    for script in examples/*.rail; do cli --script "$script" || return 1; done
}
smoke() {
    local log
    log=$(godot --headless --path "$client" --quit-after 10 -- --smoke 2>&1)
    local code=$?
    echo "$log"
    [ $code -eq 0 ] && [[ $log == *"Smoke check passed"* ]]
}

# The builds share folders, so they run one after the other.
check build dotnet build -c Release
check build-client dotnet build "$client"
if [ ! -e "$logs/failed" ]; then
    check tests dotnet run -c Release --no-build --project tests/Transport.DeterminismTests &
    check cli-sessions python3 tests/cli_sessions.py &
    check examples examples &
    check smoke smoke &
    wait
fi
[ ! -e "$logs/failed" ]
