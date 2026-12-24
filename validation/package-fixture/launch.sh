#!/bin/sh
set -eu

printf 'probe:%s\n' "${MODERNREMOTE_FIXTURE_PASSWORD:?}" | chpasswd
unset MODERNREMOTE_FIXTURE_PASSWORD
mkdir -p /run/sshd
touch /home/probe/shell.log
chown probe:probe /home/probe/shell.log
ssh-keygen -A
/usr/sbin/sshd -D -e &
/usr/sbin/xrdp-sesman
exec /usr/sbin/xrdp --nodaemon
