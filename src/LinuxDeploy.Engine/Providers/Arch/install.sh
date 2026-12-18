#!/usr/bin/env bash
# LinuxDeploy unattended installer for Arch Linux.
#
# Runs inside the Arch live image, started by the "script=" boot parameter.
# It installs onto the two partitions LinuxDeploy created from Windows and
# touches nothing else: no other partition is formatted, and the partition
# table is not edited.
#
# Any failure writes a result file and restarts. The firmware boot order is
# changed only by the very last step, so a run that stops earlier starts
# Windows again.

set -uo pipefail

MEDIA=/run/archiso/bootmnt
STATE="$MEDIA/linuxdeploy"
LOG=/tmp/linuxdeploy.log
TARGET=/mnt
STEP=start

exec > >(tee -a "$LOG") 2>&1

say() { printf '\n==> %s\n' "$*"; }

# Saved at every step: when the computer is switched off halfway, Windows
# can still tell how far the installer came.
step() { STEP="$1"; say "$1"; save_result running; }

# Keeps the outcome where LinuxDeploy can read it from Windows. The live
# medium is mounted read-only, so it is opened for writing just for this.
save_result() {
    if ! mount -o remount,rw "$MEDIA"; then
        echo "Warning: the progress could not be saved for Windows."
        return 0
    fi
    printf 'status=%s\nstep=%s\ntime=%s\n' "$1" "$STEP" "$(date -u +%Y-%m-%dT%H:%M:%SZ)" > "$STATE/result.txt"
    cp "$LOG" "$STATE/install.log" 2>/dev/null
    if [ ! -e "$STATE/kernel.log" ]; then dmesg > "$STATE/kernel.log" 2>/dev/null; fi
    sync
    mount -o remount,ro "$MEDIA" 2>/dev/null
    return 0
}

# Windows keeps the hardware clock in local time, the live system takes it for
# UTC. As soon as the time is synchronised the kernel writes it to the clock,
# as UTC, and Windows would show the wrong time. This puts the local time back
# and, by telling the system so, ends that writing. Without synchronised time
# the clock was never touched and stays as it is.
keep_clock_local() {
    if [ -z "${LD_TIMEZONE:-}" ] || [ "$(timedatectl show -p NTPSynchronized --value 2>/dev/null)" != yes ]; then return 0; fi
    if ! timedatectl set-timezone "$LD_TIMEZONE" || ! timedatectl set-local-rtc 1; then
        echo "Warning: the hardware clock could not be set to local time."
        return 0
    fi
    systemctl restart systemd-timesyncd.service
}

fail() {
    say "FAILED during: $STEP"
    if [ $# -gt 0 ]; then printf '%s\n' "$*"; fi
    keep_clock_local
    umount -R "$TARGET" 2>/dev/null
    save_result failed
    echo "This computer restarts into Windows in 15 seconds."
    sleep 15
    systemctl reboot
    exit 1
}

run() { "$@" || fail "Command failed: $*"; }

in_target() { arch-chroot "$TARGET" "$@" || fail "Command failed in the new system: $*"; }

device_of() { readlink -f "/dev/disk/by-partuuid/$1"; }

sys_value() { cat "/sys/class/block/$(basename "$1")/$2"; }

trap 'fail "Interrupted."' INT TERM

[ -r "$STATE/config.env" ] || fail "The installer settings are missing."
# shellcheck disable=SC1091
. "$STATE/config.env"

# --------------------------------------------------------------------------
step "Connect to the network"

if [ -n "${LD_WIFI_SSID:-}" ]; then
    # iwd names the file after the network, or after its bytes in
    # hexadecimal when the name has characters outside a small safe set.
    if [[ "$LD_WIFI_SSID" =~ ^[A-Za-z0-9_-]+$ ]]; then
        wifi_file="$LD_WIFI_SSID"
    else
        wifi_file="=$(printf '%s' "$LD_WIFI_SSID" | od -An -tx1 | tr -d ' \n')"
    fi

    mkdir -p /var/lib/iwd
    if [ -z "${LD_WIFI_KEY:-}" ]; then
        : > "/var/lib/iwd/$wifi_file.open"
    elif [[ "$LD_WIFI_KEY" =~ ^[0-9A-Fa-f]{64}$ ]]; then
        printf '[Security]\nPreSharedKey=%s\n' "$LD_WIFI_KEY" > "/var/lib/iwd/$wifi_file.psk"
    else
        printf '[Security]\nPassphrase=%s\n' "$LD_WIFI_KEY" > "/var/lib/iwd/$wifi_file.psk"
    fi
    chmod 600 /var/lib/iwd/* 2>/dev/null
    systemctl restart iwd.service
fi

online() { curl -fs --max-time 10 -o /dev/null https://archlinux.org/ 2>/dev/null; }

echo "Waiting for an internet connection, for three minutes at most."
# The clock ends the wait as well as the count: on a network that leads
# nowhere each attempt takes ten seconds by itself.
give_up=$((SECONDS + 180))
next_note=$SECONDS
for _ in $(seq 1 60); do
    if online || [ "$SECONDS" -ge "$give_up" ]; then break; fi
    # Without a sign of life the screen looks frozen.
    if [ "$SECONDS" -ge "$next_note" ]; then
        echo "No connection yet. Trying for $((give_up - SECONDS)) more seconds, then Windows starts again."
        next_note=$((SECONDS + 10))
    fi
    sleep 3
done
online || fail "There is no internet connection."

# Windows keeps the hardware clock in local time and the live system reads
# it as UTC, so its clock is off by the time zone until the network time
# arrives. Package signatures are checked against that clock.
timedatectl set-ntp true
for _ in $(seq 1 30); do
    if [ "$(timedatectl show -p NTPSynchronized --value 2>/dev/null)" = yes ]; then break; fi
    sleep 2
done
keep_clock_local

# The live image prepares the package keyring in the background.
for _ in $(seq 1 180); do
    if systemctl --quiet is-active pacman-init.service; then break; fi
    sleep 1
done

# --------------------------------------------------------------------------
step "Check the target partitions"

udevadm settle
BOOT_DEV="$(device_of "$LD_BOOT_PARTUUID")"
ROOT_DEV="$(device_of "$LD_ROOT_PARTUUID")"

# A partition is only used when it is exactly the one LinuxDeploy created:
# same identifier, same size, same type.
check_partition() {
    local device="$1" bytes="$2" type="$3" actual
    [ -b "$device" ] || fail "Partition $device was not found."
    actual="$(blockdev --getsize64 "$device")"
    [ "$actual" = "$bytes" ] || fail "Partition $device has $actual bytes, expected $bytes."
    actual="$(lsblk -dno PARTTYPE "$device")"
    [ "${actual,,}" = "$type" ] || fail "Partition $device has type $actual, expected $type."
    if findmnt --source "$device" >/dev/null 2>&1; then fail "Partition $device is in use."; fi
}

check_partition "$BOOT_DEV" "$LD_BOOT_BYTES" c12a7328-f81f-11d2-ba4b-00a0c93ec93b
check_partition "$ROOT_DEV" "$LD_ROOT_BYTES" 0fc63daf-8483-4772-8e79-3d69d8477de4

DISK="/dev/$(lsblk -dno PKNAME "$ROOT_DEV")"
[ "$DISK" = "/dev/$(lsblk -dno PKNAME "$BOOT_DEV")" ] || fail "The Linux partitions are on different disks."
BOOT_NUMBER="$(sys_value "$BOOT_DEV" partition)"

# --------------------------------------------------------------------------
step "Format the Linux partitions"

run mkfs.fat -F 32 -n LINUXBOOT "$BOOT_DEV"
case "$LD_FS" in
    btrfs) run mkfs.btrfs -f -L linux "$ROOT_DEV" ;;
    ext4) run mkfs.ext4 -F -q -L linux "$ROOT_DEV" ;;
    *) fail "Unknown file system: $LD_FS" ;;
esac

run mount "$ROOT_DEV" "$TARGET"
run mount --mkdir -o umask=0077 "$BOOT_DEV" "$TARGET/boot"

# --------------------------------------------------------------------------
step "Install the system"

INPUT_METHOD=
packages=(base linux linux-firmware sudo networkmanager grub efibootmgr parted cloud-guest-utils nano)
if grep -q AuthenticAMD /proc/cpuinfo; then packages+=(amd-ucode); fi
if grep -q GenuineIntel /proc/cpuinfo; then packages+=(intel-ucode); fi
if [ "$LD_FS" = btrfs ]; then packages+=(btrfs-progs); fi

case "$LD_DESKTOP" in
    plasma) packages+=(plasma-meta sddm konsole dolphin noto-fonts noto-fonts-cjk) ;;
    gnome) packages+=(gnome gdm noto-fonts noto-fonts-cjk) ;;
    hyprland)
        # Hyprland is only a window manager; everything a desktop needs
        # around it is chosen here and set up by the files in $STATE/home.
        packages+=(hyprland sddm xdg-desktop-portal-hyprland xdg-desktop-portal-gtk hyprpolkitagent
            hyprlock hypridle waybar fuzzel mako kitty thunar gvfs
            pipewire pipewire-pulse pipewire-jack wireplumber pavucontrol network-manager-applet blueman
            brightnessctl playerctl grim slurp wl-clipboard hyprpaper archlinux-wallpaper qt6-virtualkeyboard rtkit
            qt5-wayland qt6-wayland
            noto-fonts noto-fonts-cjk noto-fonts-emoji ttf-jetbrains-mono)
        case "$LD_LOCALE" in
            ko_KR) INPUT_METHOD=hangul; packages+=(fcitx5 fcitx5-gtk fcitx5-qt fcitx5-configtool fcitx5-hangul) ;;
            ja_JP) INPUT_METHOD=mozc; packages+=(fcitx5 fcitx5-gtk fcitx5-qt fcitx5-configtool fcitx5-mozc) ;;
        esac
        ;;
    none) ;;
    *) fail "Unknown desktop: $LD_DESKTOP" ;;
esac
if [ "$LD_DESKTOP" != none ]; then packages+=(bluez bluez-utils gtk4 python-gobject); fi

# LinuxDeploy looked at the hardware in Windows and showed there what it
# chose. A package that has left the repositories is named in the log and
# does not end the installation.
drivers=()
if [ -n "${LD_HARDWARE_PACKAGES:-}" ]; then
    run pacman -Sy
    for package in $LD_HARDWARE_PACKAGES; do
        if pacman -Si "$package" > /dev/null 2>&1; then
            drivers+=("$package")
        else
            echo "Warning: the driver package $package does not exist any more."
        fi
    done
    packages+=("${drivers[@]}")
fi

# Present before the first initramfs is built, which reads it.
run mkdir -p "$TARGET/etc"
printf 'KEYMAP=%s\n' "$LD_KEYMAP" > "$TARGET/etc/vconsole.conf"
NVIDIA=no
if [[ " ${drivers[*]} " == *" nvidia-open "* ]]; then
    NVIDIA=yes
    # Without this the initramfs brings the open source driver, which takes
    # the card before the one from NVIDIA can.
    run mkdir -p "$TARGET/etc/mkinitcpio.conf.d"
    printf '# Written by LinuxDeploy: leaves the graphics card to the NVIDIA driver.\nHOOKS=(${HOOKS[@]/kms/})\n' \
        > "$TARGET/etc/mkinitcpio.conf.d/linuxdeploy-nvidia.conf"
fi

run pacstrap -K "$TARGET" "${packages[@]}"
genfstab -U "$TARGET" >> "$TARGET/etc/fstab" || fail "Could not write the file system table."

# --------------------------------------------------------------------------
step "Configure the system"

run ln -sf "/usr/share/zoneinfo/$LD_TIMEZONE" "$TARGET/etc/localtime"
# Windows keeps the hardware clock in local time. Linux is told to read it
# the same way, so the clock is right in both. The clock itself is not
# written: it already holds what Windows put there.
printf '0.0 0 0.0\n0\nLOCAL\n' > "$TARGET/etc/adjtime"
in_target systemctl enable systemd-timesyncd.service

run sed -i "s/^#\(en_US\.UTF-8 UTF-8\)/\1/; s/^#\(${LD_LOCALE}\.UTF-8 UTF-8\)/\1/" "$TARGET/etc/locale.gen"
in_target locale-gen
printf 'LANG=%s.UTF-8\n' "$LD_LOCALE" > "$TARGET/etc/locale.conf"
printf '%s\n' "$LD_HOST" > "$TARGET/etc/hostname"

if [ "$LD_DESKTOP" != none ]; then
    run mkdir -p "$TARGET/etc/X11/xorg.conf.d"
    cat > "$TARGET/etc/X11/xorg.conf.d/00-keyboard.conf" <<EOF
Section "InputClass"
        Identifier "system-keyboard"
        MatchIsKeyboard "on"
        Option "XkbLayout" "$LD_XKB"
EndSection
EOF
fi

# Settings a desktop is installed with go where every new user's home
# folder is copied from, so the account made below gets them as its own.
if [ -d "$STATE/home" ]; then
    skel="$TARGET/etc/skel/.config"
    run mkdir -p "$skel"
    run cp -r "$STATE/home/." "$skel/"
fi

if [ "$LD_DESKTOP" = hyprland ]; then
    run mkdir -p "$skel/hypr"
    {
        printf -- '-- Written during installation from the choices made in LinuxDeploy.\n'
        printf 'hl.config({ input = { kb_layout = "%s" } })\n' "$LD_XKB"
        if [ -n "$INPUT_METHOD" ]; then
            printf '\nhl.env("XMODIFIERS", "@im=fcitx")\nhl.env("QT_IM_MODULE", "fcitx")\n'
            printf 'hl.on("hyprland.start", function()\n    hl.exec_cmd("fcitx5 -d")\nend)\n'
        fi
    } > "$skel/hypr/linuxdeploy.lua"

    if [ -n "$INPUT_METHOD" ]; then
        # Ctrl+Space switches between the keyboard and the input method.
        run mkdir -p "$skel/fcitx5"
        cat > "$skel/fcitx5/profile" <<EOF
[Groups/0]
Name=Default
Default Layout=$LD_XKB
DefaultIM=$INPUT_METHOD

[Groups/0/Items/0]
Name=keyboard-$LD_XKB
Layout=

[Groups/0/Items/1]
Name=$INPUT_METHOD
Layout=

[GroupOrder]
0=Default
EOF
    fi
fi

# Tells which parts of the computer have a driver.
if [ -r "$STATE/linuxdeploy-hardware" ]; then
    run mkdir -p "$TARGET/usr/local/bin"
    run cp "$STATE/linuxdeploy-hardware" "$TARGET/usr/local/bin/linuxdeploy-hardware"
    run chmod 755 "$TARGET/usr/local/bin/linuxdeploy-hardware"
fi

# A guide to the first steps, which opens by itself at the first login.
# Hyprland starts it from its own settings.
if [ -d "$STATE/guide" ]; then
    guide="$TARGET/usr/share/linuxdeploy/guide"
    entry=io.github.seungpyo1007.linuxdeploy.guide.desktop
    run mkdir -p "$guide" "$TARGET/usr/local/bin" "$TARGET/usr/share/applications" "$TARGET/etc/xdg/autostart"
    run cp -r "$STATE/guide/." "$guide/"
    # The installer's partition has no file permissions to copy.
    run chmod 644 "$guide"/*
    run chmod 755 "$guide" "$guide/linuxdeploy-guide"
    run ln -sf /usr/share/linuxdeploy/guide/linuxdeploy-guide "$TARGET/usr/local/bin/linuxdeploy-guide"
    run chmod 755 "$guide/linuxdeploy-language"
    run ln -sf /usr/share/linuxdeploy/guide/linuxdeploy-language "$TARGET/usr/local/bin/linuxdeploy-language"
    if [ "$LD_DESKTOP" = hyprland ]; then
        run chmod 755 "$guide/linuxdeploy-look"
        run ln -sf /usr/share/linuxdeploy/guide/linuxdeploy-look "$TARGET/usr/local/bin/linuxdeploy-look"
        run chmod 755 "$guide/linuxdeploy-login"
        run ln -sf /usr/share/linuxdeploy/guide/linuxdeploy-login "$TARGET/usr/local/bin/linuxdeploy-login"
    fi
    run mv "$guide/guide.desktop" "$TARGET/usr/share/applications/$entry"
    if [ "$LD_DESKTOP" != hyprland ]; then
        sed 's/^Exec=.*/& --first/' "$TARGET/usr/share/applications/$entry" > "$TARGET/etc/xdg/autostart/linuxdeploy-guide.desktop" \
            || fail "Could not set up the guide."
    fi
    if [ "$LD_DESKTOP" = gnome ]; then
        # GNOME has a welcome of its own, which would lie over the guide.
        run mkdir -p "$TARGET/usr/share/glib-2.0/schemas"
        printf "[org.gnome.shell]\nwelcome-dialog-last-shown-version='999'\n" \
            > "$TARGET/usr/share/glib-2.0/schemas/90_linuxdeploy.gschema.override"
        in_target glib-compile-schemas /usr/share/glib-2.0/schemas
    fi
fi

# The login screen. Plasma and GNOME have their own.
if [ "$LD_DESKTOP" = hyprland ] && [ -d "$STATE/login" ]; then
    run mkdir -p "$TARGET/usr/share/sddm/themes/linuxdeploy" "$TARGET/etc/sddm.conf.d"
    run cp -r "$STATE/login/." "$TARGET/usr/share/sddm/themes/linuxdeploy/"
    run chmod 755 "$TARGET/usr/share/sddm/themes/linuxdeploy"
    run chmod 644 "$TARGET/usr/share/sddm/themes/linuxdeploy"/*
    printf '[General]\nInputMethod=qtvirtualkeyboard\n\n[Theme]\nCurrent=linuxdeploy\n' > "$TARGET/etc/sddm.conf.d/linuxdeploy.conf"
    # The login screen begins with the last messages of the start.
    run mkdir -p "$TARGET/etc/systemd/system/sddm.service.d"
    printf '[Service]\nExecStartPre=-/usr/bin/python3 /usr/share/sddm/themes/linuxdeploy/boot-lines\n' > "$TARGET/etc/systemd/system/sddm.service.d/linuxdeploy.conf"
fi

# The chosen browser is the one links and the shortcut open.
if [ -n "${LD_BROWSER:-}" ] && [ -f "$TARGET/etc/skel/.config/hypr/hyprland.lua" ]; then
    run sed -i "s/^\(local browser *= \).*/\1\"$LD_BROWSER\"/" "$TARGET/etc/skel/.config/hypr/hyprland.lua"
fi
if [ -n "${LD_BROWSER_FILE:-}" ]; then
    run mkdir -p "$TARGET/etc/skel/.config"
    {
        printf '[Default Applications]\n'
        for kind in text/html x-scheme-handler/http x-scheme-handler/https; do printf '%s=%s\n' "$kind" "$LD_BROWSER_FILE"; done
    } > "$TARGET/etc/skel/.config/mimeapps.list"
fi

if [ -d "$TARGET/etc/skel/.config" ]; then
    # The installer's partition has no file permissions to copy.
    find "$TARGET/etc/skel/.config" -type d -exec chmod 755 {} +
    find "$TARGET/etc/skel/.config" -type f -exec chmod 644 {} +
fi

in_target useradd -m -G wheel -s /bin/bash "$LD_USER"
printf '%s:%s\n' "$LD_USER" "$LD_HASH" | arch-chroot "$TARGET" chpasswd -e || fail "Could not set the password."
in_target passwd -l root
printf '%%wheel ALL=(ALL:ALL) ALL\n' > "$TARGET/etc/sudoers.d/10-wheel"
run chmod 440 "$TARGET/etc/sudoers.d/10-wheel"

in_target systemctl enable NetworkManager.service
case "$LD_DESKTOP" in
    plasma | hyprland) in_target systemctl enable sddm.service ;;
    gnome) in_target systemctl enable gdm.service ;;
esac
if [ "$LD_DESKTOP" != none ]; then in_target systemctl enable bluetooth.service; fi

if [ -n "${LD_WIFI_SSID:-}" ]; then
    wifi_connection="$TARGET/etc/NetworkManager/system-connections/linuxdeploy-wifi.nmconnection"
    {
        printf '[connection]\nid=%s\ntype=wifi\n\n' "$LD_WIFI_SSID"
        printf '[wifi]\nmode=infrastructure\nssid=%s\n\n' "$LD_WIFI_SSID"
        if [ -n "${LD_WIFI_KEY:-}" ]; then
            printf '[wifi-security]\nkey-mgmt=%s\npsk=%s\n\n' "${LD_WIFI_KEY_MGMT:-wpa-psk}" "$LD_WIFI_KEY"
        fi
        printf '[ipv4]\nmethod=auto\n\n[ipv6]\nmethod=auto\n'
    } > "$wifi_connection"
    run chmod 600 "$wifi_connection"
fi

# --------------------------------------------------------------------------
# Extras, like a device profile: Linux works without them, so one that
# cannot be installed is left out and named in the log.
if [ -n "${LD_PROGRAMS:-}${LD_INSTALLERS:-}" ]; then
    step "Install the chosen programs"

    # shellcheck disable=SC2086
    if [ -n "${LD_PROGRAMS:-}" ] && ! arch-chroot "$TARGET" pacman -S --noconfirm --needed $LD_PROGRAMS; then
        echo "Trying the programs one by one."
        for program in $LD_PROGRAMS; do
            arch-chroot "$TARGET" pacman -S --noconfirm --needed "$program" || echo "Warning: $program was not installed."
        done
    fi

    if [ -n "${LD_INSTALLERS:-}" ]; then
        # These install into the user's own folder, as the user. The path
        # comes first, so that they find it set up.
        # shellcheck disable=SC2016
        printf '\nexport PATH="$HOME/.local/bin:$PATH"\n' >> "$TARGET/home/$LD_USER/.bashrc"
        for address in $LD_INSTALLERS; do
            arch-chroot "$TARGET" su -l "$LD_USER" -c \
                "export PATH=\"\$HOME/.local/bin:\$PATH\"; f=\"\$(mktemp)\" && curl -fsSL --retry 3 '$address' -o \"\$f\" && bash \"\$f\"" \
                || echo "Warning: the program from $address was not installed."
        done
    fi
fi

# --------------------------------------------------------------------------
step "Install the boot loader"

run sed -i 's/^GRUB_TIMEOUT=.*/GRUB_TIMEOUT=5/' "$TARGET/etc/default/grub"
# The messages that scroll by while Linux starts belong to it, and they show
# where a start hangs. Without "quiet" they are shown; the log level stays, so
# that harmless remarks of the kernel do not mix with them.
run sed -i '/^GRUB_CMDLINE_LINUX_DEFAULT=/s/ *\bquiet\b//' "$TARGET/etc/default/grub"
if [ -n "${LD_PROFILE_KERNEL_PARAMS:-}" ]; then
    run sed -i "s|^GRUB_CMDLINE_LINUX_DEFAULT=\"\(.*\)\"|GRUB_CMDLINE_LINUX_DEFAULT=\"\1 ${LD_PROFILE_KERNEL_PARAMS}\"|" \
        "$TARGET/etc/default/grub"
fi

# Windows is started by handing over to its own boot manager, found by the
# file system identifier of the partition it lives on. That partition is
# only read.
WINDOWS_UUID="$(blkid -s UUID -o value "$(device_of "$LD_WINDOWS_ESP_PARTUUID")" 2>/dev/null)"
if [ -n "$WINDOWS_UUID" ]; then
    cat >> "$TARGET/etc/grub.d/40_custom" <<EOF
menuentry "Windows" {
    insmod part_gpt
    insmod fat
    insmod chain
    search --no-floppy --fs-uuid --set=root $WINDOWS_UUID
    chainloader /EFI/Microsoft/Boot/bootmgfw.efi
}
EOF
else
    echo "Warning: the Windows boot partition was not found; no Windows menu entry was added."
fi

# GRUB would otherwise add a menu line for every entry the firmware knows,
# among them the one that started this installer and, once more, Windows.
if [ -e "$TARGET/etc/grub.d/31_efi_bootnext" ]; then
    run chmod -x "$TARGET/etc/grub.d/31_efi_bootnext"
fi

# The files are installed now; the firmware learns about them in the last step.
in_target grub-install --target=x86_64-efi --efi-directory=/boot --bootloader-id=Arch --no-nvram --recheck
in_target grub-mkconfig -o /boot/grub/grub.cfg

# The menu the computer starts with. It starts the kernel itself, with the
# parameters GRUB would use; GRUB stays behind it for when anything fails.
MENU_READY=no
if [ -r "$STATE/boot/menu.efi" ] && [ -r "$STATE/boot/menu.bin" ]; then
    linux_line="$(grep -m 1 -E '^[[:space:]]*linux[[:space:]]+/vmlinuz-linux[[:space:]]' "$TARGET/boot/grub/grub.cfg")"
    linux_options="$(printf '%s\n' "$linux_line" | sed -E 's/^[[:space:]]*linux[[:space:]]+[^[:space:]]+[[:space:]]+//; s/[[:space:]]+$//')"
    if [[ "$linux_options" == *root=* ]]; then
        initrds=
        for image in amd-ucode.img intel-ucode.img initramfs-linux.img; do
            if [ -e "$TARGET/boot/$image" ]; then initrds+=" initrd=\\$image"; fi
        done
        run mkdir -p "$TARGET/boot/EFI/LinuxDeploy"
        run cp "$STATE/boot/menu.efi" "$STATE/boot/menu.bin" "$TARGET/boot/EFI/LinuxDeploy/"
        {
            printf 'timeout=5\n'
            if [ -n "$WINDOWS_UUID" ]; then printf 'windows=%s\n' "$LD_WINDOWS_ESP_PARTUUID"; fi
            printf 'linux=\\vmlinuz-linux\n'
            printf 'options=%s%s\n' "$linux_options" "$initrds"
            printf 'fallback=\\EFI\\Arch\\grubx64.efi\n'
        } > "$TARGET/boot/EFI/LinuxDeploy/menu.conf" || fail "Could not write the boot menu's settings."
        MENU_READY=yes
    else
        echo "Warning: the kernel parameters were not found; the computer starts with GRUB."
    fi
fi

# --------------------------------------------------------------------------
# A device profile is an extra: when it cannot be applied the installation
# still succeeds, and the log says what was left out.
if [ -n "${LD_PROFILE_ID:-}" ]; then
    step "Apply the device profile $LD_PROFILE_ID"
    profile_ok=yes

    for repository in ${LD_PROFILE_REPOS:-}; do
        IFS='|' read -r repo_name repo_server repo_key <<< "$repository"
        if arch-chroot "$TARGET" pacman-key --recv-keys "$repo_key" \
            && arch-chroot "$TARGET" pacman-key --lsign-key "$repo_key"; then
            printf '\n[%s]\nServer = %s\n' "$repo_name" "$repo_server" >> "$TARGET/etc/pacman.conf"
        else
            profile_ok=no
        fi
    done

    if [ "$profile_ok" = yes ] && [ -n "${LD_PROFILE_PACKAGES:-}" ]; then
        # shellcheck disable=SC2086
        arch-chroot "$TARGET" pacman -Sy --noconfirm --needed $LD_PROFILE_PACKAGES || profile_ok=no
    fi

    if [ "$profile_ok" = yes ]; then
        for service in ${LD_PROFILE_SERVICES:-}; do
            arch-chroot "$TARGET" systemctl enable "$service" || profile_ok=no
        done
    fi

    if [ "$profile_ok" != yes ]; then
        echo "Warning: the device profile was not applied completely."
    fi
fi

# --------------------------------------------------------------------------
step "Prepare the first start"

# The partition this installer runs from cannot be removed while it is in
# use. A service does that on the first start of the new system and gives
# the space to the root partition.
run mkdir -p "$TARGET/etc/linuxdeploy" "$TARGET/usr/local/lib/linuxdeploy"
printf 'STAGING_PARTUUID=%s\nROOT_PARTUUID=%s\nROOT_FS=%s\n' \
    "$LD_STAGING_PARTUUID" "$LD_ROOT_PARTUUID" "$LD_FS" > "$TARGET/etc/linuxdeploy/finish.conf"

cat > "$TARGET/usr/local/lib/linuxdeploy/finish.sh" <<'EOF'
#!/usr/bin/env bash
# Runs once, on the first start after LinuxDeploy installed this system:
# removes the temporary installer partition and grows the root partition
# into the space. Only acts when that partition directly follows root.
set -u
. /etc/linuxdeploy/finish.conf

staging="$(readlink -f "/dev/disk/by-partuuid/$STAGING_PARTUUID")"
root="$(readlink -f "/dev/disk/by-partuuid/$ROOT_PARTUUID")"
value() { cat "/sys/class/block/$(basename "$1")/$2"; }

if [ -b "$staging" ] && [ -b "$root" ]; then
    disk="/dev/$(lsblk -dno PKNAME "$root")"
    gap=$(( $(value "$staging" start) - $(value "$root" start) - $(value "$root" size) ))
    if [ "$disk" = "/dev/$(lsblk -dno PKNAME "$staging")" ] && [ "$gap" -ge 0 ] && [ "$gap" -le 8192 ]; then
        parted -s "$disk" rm "$(value "$staging" partition)" || exit 1
        growpart "$disk" "$(value "$root" partition)"
        case "$ROOT_FS" in
            btrfs) btrfs filesystem resize max / ;;
            *) resize2fs "$root" ;;
        esac
    fi
fi

# Nothing of this is needed a second time.
rm -f /etc/linuxdeploy/finish.conf
systemctl disable linuxdeploy-finish.service
rm -f /etc/systemd/system/linuxdeploy-finish.service
rmdir /etc/linuxdeploy 2>/dev/null
rm -rf /usr/local/lib/linuxdeploy
EOF
run chmod 755 "$TARGET/usr/local/lib/linuxdeploy/finish.sh"

cat > "$TARGET/etc/systemd/system/linuxdeploy-finish.service" <<'EOF'
[Unit]
Description=LinuxDeploy: give the installer partition to Linux
ConditionPathExists=/etc/linuxdeploy/finish.conf
After=local-fs.target

[Service]
Type=oneshot
ExecStart=/usr/local/lib/linuxdeploy/finish.sh

[Install]
WantedBy=multi-user.target
EOF
in_target systemctl enable linuxdeploy-finish.service

if [ "$NVIDIA" = yes ]; then
    cat > "$TARGET/usr/local/lib/linuxdeploy-nvidia.sh" <<'EOF'
#!/usr/bin/env bash
# Runs once, on the first start after LinuxDeploy installed this system and
# before the login screen. When the NVIDIA driver does not take a graphics
# card, it is removed and the open source driver takes over. Everything that
# needs is already here, so it works without a network.
set -u
drives_a_card() { compgen -G '/sys/bus/pci/drivers/nvidia/*:*' > /dev/null; }

modprobe nvidia-drm
if drives_a_card; then
    echo "The NVIDIA driver works."
else
    echo "The NVIDIA driver does not work with this computer. Changing to the open source driver."
    modprobe -r nvidia-drm nvidia-modeset nvidia-uvm nvidia
    # First, because removing the packages builds the initramfs again.
    rm -f /etc/mkinitcpio.conf.d/linuxdeploy-nvidia.conf
    pacman -Rdd --noconfirm nvidia-open nvidia-utils
    modprobe nouveau
fi

systemctl disable linuxdeploy-nvidia.service
rm -f /etc/systemd/system/linuxdeploy-nvidia.service /usr/local/lib/linuxdeploy-nvidia.sh
EOF
    run chmod 755 "$TARGET/usr/local/lib/linuxdeploy-nvidia.sh"
    cat > "$TARGET/etc/systemd/system/linuxdeploy-nvidia.service" <<'EOF'
[Unit]
Description=LinuxDeploy: check the NVIDIA driver
After=local-fs.target systemd-udev-settle.service
Wants=systemd-udev-settle.service
Before=display-manager.service

[Service]
Type=oneshot
ExecStart=/usr/local/lib/linuxdeploy-nvidia.sh

[Install]
WantedBy=multi-user.target graphical.target
EOF
    in_target systemctl enable linuxdeploy-nvidia.service
fi

# --------------------------------------------------------------------------
step "Register Linux with the firmware"

# From here on the computer starts Linux first. Everything before this
# line leaves Windows as what starts.
# GRUB is registered first: the last entry made is the one that starts, and
# the firmware goes on with GRUB when it cannot start the menu.
run efibootmgr --create --disk "$DISK" --part "$BOOT_NUMBER" --label "Arch Linux" --loader '\EFI\Arch\grubx64.efi'
if [ "$MENU_READY" = yes ]; then
    run efibootmgr --create --disk "$DISK" --part "$BOOT_NUMBER" --label "LinuxDeploy boot menu" \
        --loader '\EFI\LinuxDeploy\menu.efi'
fi

# The entry that started this installer points at a partition that goes away
# on the first start. Removing it is tidying up; a failure changes nothing.
for number in $(efibootmgr | sed -n 's/^Boot\([0-9A-Fa-f]\{4\}\)\*\{0,1\} LinuxDeploy installer.*/\1/p'); do
    efibootmgr --bootnum "$number" --delete-bootnum > /dev/null || true
done

STEP=finished
save_result ok

# The partition the result was just written to is removed on the first
# start, so the log also stays with the system it describes.
mkdir -p "$TARGET/var/log"
cp "$LOG" "$TARGET/var/log/linuxdeploy-install.log" 2>/dev/null && chmod 600 "$TARGET/var/log/linuxdeploy-install.log"
sync
umount -R "$TARGET" 2>/dev/null

# Once more, for a time that arrived after the wait above was over.
keep_clock_local

say "Installation finished. Restarting."
sleep 5
systemctl reboot
