#!/usr/bin/env bash
# Run in the helper VM after an installation and a first start:
#   run.ps1 -Mode helper -Script inspect.sh -Log inspect.log
# Prints what is on the disk to the serial log. Changes nothing.
exec > /dev/ttyS0 2>&1
D=/dev/nvme0n1
echo "=== PARTITIONS"; lsblk -o NAME,SIZE,FSTYPE,LABEL,PARTTYPENAME $D
echo "=== FIRMWARE"; efibootmgr | cut -c1-110
mkdir -p /r /s
if mount -t vfat ${D}p6 /s 2>/dev/null; then
    echo "=== INSTALLER PARTITION (still there)"; cat /s/linuxdeploy/result.txt; tail -n 15 /s/linuxdeploy/install.log
fi
if mount ${D}p5 /r 2>/dev/null; then
    echo "=== PASSWORD"
    entry="$(grep '^hsp:' /r/etc/shadow | cut -d: -f2)"; salt="$(printf '%s' "$entry" | cut -d'$' -f3)"
    [ "$entry" = "$(openssl passwd -6 -salt "$salt" 'vm-test-only')" ] && echo HASH-MATCHES || echo HASH-DIFFERS
    echo "=== INSTALL LOG"; ls -la /r/var/log/linuxdeploy-install.log; grep "^==> [A-Z]" /r/var/log/linuxdeploy-install.log
    echo "=== CLOCK"; cat /r/etc/adjtime
    echo "=== FIRST START"; ls /r/etc/linuxdeploy /r/usr/local/lib/linuxdeploy 2>&1
    journalctl -D /r/var/log/journal -u linuxdeploy-finish.service --no-pager 2>&1 | cut -c1-150 | tail -n 8
    echo "=== ERRORS IN THE LAST START"; journalctl -D /r/var/log/journal -b -0 -p 3 --no-pager 2>&1 | cut -c1-170 | tail -n 30
fi
echo INSPECT-DONE
systemctl poweroff