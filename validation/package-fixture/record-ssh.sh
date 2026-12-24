#!/bin/sh
set -eu

printf '%s %s\n' "${TERM:-unknown}" "$(tty || :)" >> /home/probe/shell.log
exec /bin/bash -i
