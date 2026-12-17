#!/usr/bin/env bash
# Tells which parts of this computer have a driver. Changes nothing and
# sends nothing.
#
#   linuxdeploy-hardware            what works, in your language
#   linuxdeploy-hardware --report   a text to paste into a report on GitHub
#
# The report holds the model, the ids of the parts, their drivers and the
# kernel version. It holds no names, serial numbers or network addresses.

set -u

case "${1:-}" in
    '') report=no ;;
    --report) report=yes ;;
    *) sed -n '2,9s/^# \{0,1\}//p' "$0"; exit 1 ;;
esac

value() { cat "$1" 2>/dev/null; }
upper() { tr '[:lower:]' '[:upper:]'; }
driver_of() { sed -n 's/^DRIVER=//p' "$1/uevent" 2>/dev/null; }

# Prints "kind id driver" for each part; "-" stands for no driver.
parts() {
    local device kind class vendor product readers=/usr/lib/udev/hwdb.d/60-autosuspend-libfprint-2.hwdb

    for device in /sys/bus/pci/devices/*; do
        class="$(value "$device/class")"
        vendor="$(value "$device/vendor")"
        case "$class" in
            0x03*) kind=graphics ;;
            0x0280*) kind=wifi ;;
            0x0200*) kind=ethernet ;;
            0x0401* | 0x0403*) kind=sound ;;
            0x0480*) [ "$vendor" = 0x1022 ] || continue; kind=microphone ;;
            *) continue ;;
        esac
        product="$(value "$device/device")"
        printf '%s pci:%s:%s %s\n' "$kind" "${vendor#0x}" "${product#0x}" "$(driver_of "$device")"
    done

    for device in /sys/bus/usb/devices/*; do
        [ -e "$device/bInterfaceClass" ] || continue
        # An interface lies in the folder of its device.
        vendor="$(value "$(readlink -f "$device")/../idVendor")"
        product="$(value "$(readlink -f "$device")/../idProduct")"
        class="$(value "$device/bInterfaceClass")$(value "$device/bInterfaceSubClass")$(value "$device/bInterfaceProtocol")"
        case "$class" in
            e00101) kind=bluetooth ;;
            0e01*) kind=camera ;;
            *)
                if compgen -G "$device/net/*/phy80211" > /dev/null; then kind=wifi
                elif [ -d "$device/net" ]; then kind=ethernet
                elif sed '/^# .*unsupported/,$d' "$readers" 2>/dev/null \
                    | grep -qi "^usb:v${vendor}p${product}"; then
                    # These are driven by a program, not by the kernel.
                    printf 'fingerprint usb:%s:%s libfprint\n' "$vendor" "$product"
                    continue
                else continue; fi ;;
        esac
        printf '%s usb:%s:%s %s\n' "$kind" "$vendor" "$product" "$(driver_of "$device")"
    done

    for device in /sys/bus/iio/devices/iio:device*; do
        case "$(value "$device/name")" in accel*) printf 'rotation sensor %s\n' "$(value "$device/name")" ;; esac
    done
}

found="$(parts | while read -r kind id driver; do
    printf '%s %s %s\n' "$kind" "${id%%:*}$(printf '%s' "${id#"${id%%:*}"}" | upper)" "${driver:--}"
done | sort -u)"

model="$(value /sys/class/dmi/id/sys_vendor) $(value /sys/class/dmi/id/product_name)"

if [ "$report" = yes ]; then
    printf 'model: %s\nkernel: %s\n%s\n' "$model" "$(uname -r)" "$found"
    exit 0
fi

case "${LINUXDEPLOY_LANGUAGE:-${LANG:-}}" in
    ko*)
        works='드라이버 있음'; missing='드라이버 없음'
        more='잘 되는지 알려 주려면: linuxdeploy-hardware --report'
        names='graphics=그래픽 wifi=Wi-Fi ethernet=유선_인터넷 bluetooth=블루투스 sound=소리 microphone=내장_마이크 camera=카메라 fingerprint=지문_인식 rotation=화면_자동_회전' ;;
    ja*)
        works='ドライバーあり'; missing='ドライバーなし'
        more='動作を報告するには: linuxdeploy-hardware --report'
        names='graphics=グラフィックス wifi=Wi-Fi ethernet=有線ネットワーク bluetooth=Bluetooth sound=サウンド microphone=内蔵マイク camera=カメラ fingerprint=指紋認証 rotation=画面の自動回転' ;;
    *)
        works='has a driver'; missing='no driver'
        more='To tell others what works: linuxdeploy-hardware --report'
        names='graphics=Graphics wifi=Wi-Fi ethernet=Wired_network bluetooth=Bluetooth sound=Sound microphone=Built-in_microphone camera=Camera fingerprint=Fingerprint_reader rotation=Screen_rotation' ;;
esac

printf '%s\n\n' "$model"
while read -r kind id driver; do
    [ -n "$kind" ] || continue
    name="$(tr ' ' '\n' <<< "$names" | sed -n "s/^$kind=//p" | tr '_' ' ')"
    if [ "$driver" = - ]; then printf '  [--] %s: %s (%s)\n' "$name" "$missing" "$id"
    else printf '  [OK] %s: %s (%s)\n' "$name" "$works" "$driver"; fi
done <<< "$found"
printf '\n%s\n' "$more"
