#!/bin/sh
set -eu

stdbuf -oL xinput test-xi2 --root >> "$HOME/rdp-key-events.log" 2>&1 &
recorder=$!
trap 'kill "$recorder" 2>/dev/null || :' EXIT
xterm
