#!/bin/sh
set -eu

printf '%s %s\n' "${TERM:-unknown}" "$(tty || :)" >> /home/probe/shell.log
export PROMPT_COMMAND='tty >> /home/probe/terminal-ready.log'
exec /bin/bash --noprofile --norc -i
