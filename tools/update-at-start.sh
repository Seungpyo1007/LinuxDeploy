#!/bin/bash
# Runs once while Linux starts, prepared in Windows by update-at-start.ps1:
# brings the system up to date with update-linux.sh, and restarts. It stands
# next to the boot menu and is started with systemd.run= from menu.conf.
#
# The first thing it does is to put menu.conf back. Whatever happens later,
# the next start is an ordinary one.

here=/boot/EFI/LinuxDeploy
log=/var/log/linuxdeploy-update.log
exec > >(tee -a "$log" > /dev/console) 2>&1

finish() {
    printf '\n==> %s\n' "$1"
    sleep "$2"
    sync
    systemctl reboot
    exit 0
}

mv -f "$here/menu.conf.before" "$here/menu.conf" || finish 'The boot menu could not be put back. Nothing was changed.' 15
script="$(mktemp)"
mv "$here/update-linux.sh" "$script"
rm -f "$here/update-at-start.sh"
sync

# Both are read from the system, so that nothing has to be known in Windows.
LD_FOR="$(awk -F: '$3 >= 1000 && $3 < 60000 { print $1; exit }' /etc/passwd)"
if [ -e /usr/share/wayland-sessions/hyprland.desktop ]; then XDG_CURRENT_DESKTOP=Hyprland
elif command -v plasmashell > /dev/null; then XDG_CURRENT_DESKTOP=KDE
else XDG_CURRENT_DESKTOP=GNOME; fi
# The text console has no Korean or Japanese letters.
export LD_FOR XDG_CURRENT_DESKTOP LANG=C.UTF-8 TERM=linux

printf '\n==> LinuxDeploy updates this Linux. It restarts by itself. Please wait.\n'
systemctl start NetworkManager.service systemd-timesyncd.service 2>/dev/null
for _ in $(seq 1 60); do
    if curl -fs --max-time 5 -o /dev/null https://archlinux.org/; then online=yes; break; fi
    sleep 2
done
if [ "${online:-}" != yes ]; then finish 'There is no internet connection. Nothing was changed.' 15; fi

if bash "$script" "$(cat "$here/update-version" 2>/dev/null || echo develop)"; then result='The update is finished.'; else result="The update stopped. See $log."; fi
rm -f "$script" "$here/update-version"
finish "$result" 8
