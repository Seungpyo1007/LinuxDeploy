#!/usr/bin/env bash
# Writes src/LinuxDeploy.Engine/Hardware/known-ids.txt to standard output: the
# ids of the devices that the current Arch Linux packages support.
#
# Runs as root in Arch Linux, the live image included. Packages are only
# downloaded and read, never installed.
set -euo pipefail

work="$(mktemp -d)"
trap 'rm -rf "$work"' EXIT
# pacman downloads as a user of its own, who has to get in here.
chmod 755 "$work"
mkdir -p "$work/db" "$work/cache" "$work/root"
pacman -Syw --noconfirm --dbpath "$work/db" --cachedir "$work/cache" linux libfprint >&2
for package in "$work"/cache/*.pkg.tar.zst; do
    case "$(basename "$package")" in
        linux-[0-9]* | libfprint-*) tar -xf "$package" -C "$work/root" --warning=no-unknown-keyword ;;
    esac
done
kernel="$(ls "$work/root/usr/lib/modules")"
[ -e "$work/root/lib" ] || ln -s usr/lib "$work/root/lib"
depmod -b "$work/root" "$kernel"
modules="$work/root/usr/lib/modules/$kernel"
nvidia="$(pacman -Si --dbpath "$work/db" nvidia-utils | sed -n 's/^Version *: *\([0-9.]*\).*/\1/p')"
curl -fsSL "https://raw.githubusercontent.com/NVIDIA/open-gpu-kernel-modules/$nvidia/README.md" -o "$work/nvidia.md"

echo "# Ids of supported devices, written by tools/hardware/generate.sh. Do not edit."
echo "# Linux $kernel, $(basename "$(ls "$work"/cache/libfprint-*.zst)" -x86_64.pkg.tar.zst), NVIDIA $nvidia"
echo "# Sources: the kernel's module aliases, libfprint's udev list, and the table of"
echo "# supported cards in the README of NVIDIA/open-gpu-kernel-modules."
echo "# kind bus vendor device..."
{
    # Kernel: the folder of a module tells what kind of device it drives.
    while read -r kind pattern; do
        find "$modules/kernel/drivers" -path "*/drivers/$pattern/*" -name '*.ko*' -printf '%f\n' \
            | sed 's/\.ko.*//; s/-/_/g' | sed "s/\$/ $kind/"
    done <<'K' > "$work/kinds"
wifi net/wireless
ethernet net/ethernet
ethernet net/usb
intel gpu/drm/i915
intel gpu/drm/xe
K
    awk 'NR == FNR { kind[$1] = $2; next }
        $1 == "alias" { name = $3; gsub("-", "_", name) }
        !(name in kind) { next }
        match($2, /^pci:v0000[0-9A-F]{4}d0000[0-9A-F]{4}/) { print kind[name], "pci", substr($2, 10, 4), substr($2, 19, 4) }
        match($2, /^usb:v[0-9A-F]{4}p[0-9A-F]{4}/) { print kind[name], "usb", substr($2, 6, 4), substr($2, 11, 4) }
    ' "$work/kinds" "$modules/modules.alias"

    # libfprint lists the readers it knows, then the ones it does not support.
    awk '/^# .*unsupported/ { state = "-unsupported" } /^# Supported by/ { state = "" }
        match($0, /^usb:v[0-9A-F]{4}p[0-9A-F]{4}/) { print "fingerprint" state, "usb", substr($0, 6, 4), substr($0, 11, 4) }
    ' "$work"/root/usr/lib/udev/hwdb.d/60-autosuspend-libfprint-2.hwdb

    sed -nE 's/^\|[^|]*\| ([0-9A-F]{4})( [0-9A-F ]*)?\|$/nvidia pci 10DE \1/p' "$work/nvidia.md"
} | sort -u | awk '{ key = $1 " " $2 " " $3; if (key != last) { printf "%s%s", (NR > 1 ? "\n" : ""), key; last = key } printf " %s", $4 } END { print "" }'
