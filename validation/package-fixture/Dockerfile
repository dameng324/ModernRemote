FROM debian:bookworm-slim

RUN apt-get update \
    && DEBIAN_FRONTEND=noninteractive apt-get install -y --no-install-recommends xrdp xorgxrdp xterm xauth xinput openssh-server \
    && rm -rf /var/lib/apt/lists/* /etc/ssh/ssh_host_*

RUN apt-get update \
    && DEBIAN_FRONTEND=noninteractive apt-get install -y --no-install-recommends fuse x11-xserver-utils \
    && rm -rf /var/lib/apt/lists/*

RUN useradd -m -s /bin/bash probe \
    && printf '%s\n' 'exec xterm' > /home/probe/.xsession \
    && chown probe:probe /home/probe/.xsession \
    && adduser xrdp ssl-cert \
    && printf '%s\n' 'Match User probe' '    ForceCommand /usr/local/bin/record-ssh.sh' >> /etc/ssh/sshd_config

COPY launch.sh record-rdp.sh record-ssh.sh /usr/local/bin/
RUN sed -i 's/\r$//' /usr/local/bin/launch.sh /usr/local/bin/record-rdp.sh /usr/local/bin/record-ssh.sh \
    && chmod 755 /usr/local/bin/launch.sh /usr/local/bin/record-rdp.sh /usr/local/bin/record-ssh.sh

CMD ["/usr/local/bin/launch.sh"]
