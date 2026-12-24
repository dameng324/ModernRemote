#!/bin/sh
set -eu

printf 'probe:%s\n' "${MODERNREMOTE_FIXTURE_PASSWORD:?}" | chpasswd
unset MODERNREMOTE_FIXTURE_PASSWORD
if [ "${MODERNREMOTE_FIXTURE_RECORD_RDP:-0}" = '1' ]; then
    printf '%s\n' 'exec /usr/local/bin/record-rdp.sh' > /home/probe/.xsession
fi
mkdir -p /run/sshd
touch /home/probe/shell.log
chown probe:probe /home/probe/shell.log
ssh-keygen -A
if [ "${MODERNREMOTE_FIXTURE_SSH_SINGLE_ATTEMPT:-0}" = '1' ]; then
    /usr/sbin/sshd -D -e -o MaxAuthTries=1 &
else
    /usr/sbin/sshd -D -e &
fi
openssl req -x509 -newkey rsa:2048 -nodes -days 1 -subj '/CN=127.0.0.1' \
    -addext 'subjectAltName=IP:127.0.0.1' -addext 'extendedKeyUsage=serverAuth' \
    -addext 'basicConstraints=critical,CA:FALSE' \
    -keyout /etc/xrdp/fixture-key.pem -out /etc/xrdp/fixture-cert.pem 2>/dev/null
chgrp ssl-cert /etc/xrdp/fixture-key.pem
chmod 640 /etc/xrdp/fixture-key.pem
sed -i 's|^certificate=.*|certificate=/etc/xrdp/fixture-cert.pem|;
        s|^key_file=.*|key_file=/etc/xrdp/fixture-key.pem|; s|^security_layer=.*|security_layer=tls|' /etc/xrdp/xrdp.ini
/usr/sbin/xrdp-sesman
exec /usr/sbin/xrdp --nodaemon
