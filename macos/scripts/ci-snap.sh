# Sourced by CI (BASH_ENV). `snap <name>` takes a desktop screenshot into $RUNNER_TEMP/<name>.png and
# prints a small JPEG of it as base64 between markers, so it can be looked at from the job log alone.
snap() {
    [ -n "${RUNNER_TEMP:-}" ] || return 0
    screencapture -x "$RUNNER_TEMP/$1.png" 2>/dev/null || { echo "screencapture failed"; return 0; }
    sips -Z 1100 -s format jpeg -s formatOptions 55 "$RUNNER_TEMP/$1.png" --out "$RUNNER_TEMP/$1-small.jpg" >/dev/null 2>&1 || return 0
    echo "SNAP-BEGIN $1"
    base64 -i "$RUNNER_TEMP/$1-small.jpg" | tr -d '\n'
    echo
    echo "SNAP-END $1"
}
