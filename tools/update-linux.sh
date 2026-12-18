#!/usr/bin/env bash
# Brings a Linux that an earlier LinuxDeploy installed up to date with what
# the installer sets up today. Safe to run again. In Linux, as the user:
#
#   bash <(curl -fsSL https://raw.githubusercontent.com/Seungpyo1007/LinuxDeploy/develop/tools/update-linux.sh)

set -uo pipefail

version="${1:-develop}"

# Started by tools/update-at-start.sh, before anybody has logged in: root does
# the work for the user named in LD_FOR, and no password is needed.
if [ "$(id -u)" = 0 ] && [ -n "${LD_FOR:-}" ]; then
    HOME="$(getent passwd "$LD_FOR" | cut -d: -f6)"
    export HOME
    unset XDG_CONFIG_HOME XDG_DATA_HOME
    sudo() { if [ "${1:-}" != -v ]; then "$@"; fi; }
fi

config="${XDG_CONFIG_HOME:-$HOME/.config}"
look="${XDG_DATA_HOME:-$HOME/.local/share}/linuxdeploy/look"

case "${LINUXDEPLOY_LANGUAGE:-${LANG:-}}" in
    ko*) t_start='LinuxDeploy가 깐 Linux를 최신 상태로 만들어요. 로그인 비밀번호를 물어봐요. 칠 때 화면에는 아무것도 안 나와요.'
        t_get='새 파일을 받고 있어요.' t_packages='시스템을 업데이트하고 필요한 프로그램을 깔아요.' t_files='새 기능을 넣어요.'
        t_settings='Hyprland 설정에 새 기능을 연결해요. 원래 파일은 hyprland.lua.before-update로 남겨요.'
        t_menu='켜질 때 시작 메시지가 보이게 해요.' t_done='끝났어요. 컴퓨터를 다시 시작하세요.' t_failed='여기서 멈췄어요. 위의 내용을 그대로 알려 주세요:' ;;
    ja*) t_start='LinuxDeploy が入れた Linux を最新の状態にします。ログインのパスワードを尋ねます。入力中は何も表示されません。'
        t_get='新しいファイルを取得しています。' t_packages='システムを更新し、必要なアプリを入れます。' t_files='新しい機能を入れます。'
        t_settings='Hyprland の設定に新しい機能をつなぎます。元のファイルは hyprland.lua.before-update として残します。'
        t_menu='起動時のメッセージを表示するようにします。' t_done='終わりました。コンピューターを再起動してください。' t_failed='ここで止まりました。上の内容をそのまま知らせてください:' ;;
    *) t_start='This brings the Linux that LinuxDeploy installed up to date. It asks for your login password. Nothing appears while you type it.'
        t_get='Getting the new files.' t_packages='Updating the system and installing what is needed.' t_files='Adding the new features.'
        t_settings='Connecting the new features to the Hyprland settings. The file as it was stays as hyprland.lua.before-update.'
        t_menu='Showing the messages while Linux starts.' t_done='Done. Restart the computer.' t_failed='It stopped here. Please report what is written above:' ;;
esac

step=start
say() { printf '\n\033[1m==> %s\033[0m\n' "$*"; }
stop() { say "$t_failed $step"; exit 1; }
run() { "$@" || stop; }

{ [ "$(id -u)" != 0 ] || [ -n "${LD_FOR:-}" ]; } && command -v pacman > /dev/null || { echo 'Run this as the user, in the Linux that LinuxDeploy installed.'; exit 1; }

case "${XDG_CURRENT_DESKTOP:-}" in
    *[Hh]yprland*) desktop=hyprland ;;
    *KDE*) desktop=plasma ;;
    *GNOME*) desktop=gnome ;;
    *) echo 'Run this in a terminal on the desktop (Hyprland, Plasma or GNOME).'; exit 1 ;;
esac

say "$t_start"
run sudo -v

step=files
say "$t_get"
work="$(mktemp -d)"
trap 'rm -rf "$work"' EXIT
run curl -fsSL --retry 3 "https://github.com/Seungpyo1007/LinuxDeploy/archive/$version.tar.gz" -o "$work/source.tar.gz"
run tar -xzf "$work/source.tar.gz" -C "$work" --strip-components 1
source="$work/src/LinuxDeploy.Engine/Providers/Arch"
for file in linuxdeploy-hardware.sh guide/linuxdeploy-guide guide/guide.desktop guide/ko.txt hyprland/hypr/rotate.sh; do
    [ -s "$source/$file" ] || { echo "$file is missing."; stop; }
done

step=packages
say "$t_packages"
packages=(bluez bluez-utils gtk4 python-gobject)
if [ "$desktop" = hyprland ]; then packages+=(blueman hyprpaper archlinux-wallpaper pipewire-jack qt6-virtualkeyboard rtkit); fi
for device in /sys/bus/pci/devices/*; do
    case "$(cat "$device/class" 2>/dev/null)" in 0x03*) ;; *) continue ;; esac
    case "$(cat "$device/vendor" 2>/dev/null)" in
        0x1002) packages+=(vulkan-radeon) ;;
        0x8086) packages+=(vulkan-intel) ;;
    esac
done
for device in /sys/bus/iio/devices/*/name; do
    case "$(cat "$device" 2>/dev/null)" in accel*) packages+=(iio-sensor-proxy); break ;; esac
done
# PipeWire brings its own JACK; the other one would be in its way.
if [ "$desktop" = hyprland ] && pacman -Qq jack2 > /dev/null 2>&1; then run sudo pacman -Rdd --noconfirm jack2; fi
run sudo pacman -Syu --needed --noconfirm "${packages[@]}"
run sudo systemctl enable --now bluetooth.service

step=features
say "$t_files"
guide=/usr/share/linuxdeploy/guide
entry=io.github.seungpyo1007.linuxdeploy.guide.desktop
run sudo install -Dm755 "$source/linuxdeploy-hardware.sh" /usr/local/bin/linuxdeploy-hardware
run sudo install -d "$guide" /etc/xdg/autostart
for file in "$source"/guide/*; do
    case "$(basename "$file")" in
        guide.desktop) run sudo install -Dm644 "$file" "/usr/share/applications/$entry" ;;
        linuxdeploy-guide | linuxdeploy-language) run sudo install -m755 "$file" "$guide/" && run sudo ln -sf "$guide/$(basename "$file")" /usr/local/bin/ ;;
        linuxdeploy-look | linuxdeploy-login)
            if [ "$desktop" = hyprland ]; then
                run sudo install -m755 "$file" "$guide/" && run sudo ln -sf "$guide/$(basename "$file")" /usr/local/bin/
            fi ;;
        *) run sudo install -m644 "$file" "$guide/" ;;
    esac
done

if [ "$desktop" = hyprland ]; then
    run sudo install -d /usr/share/sddm/themes/linuxdeploy /etc/sddm.conf.d
    run sudo install -m644 "$source"/login/* /usr/share/sddm/themes/linuxdeploy/
    # The login screen begins with the last messages of the start.
    run sudo install -d /etc/systemd/system/sddm.service.d
    printf '[Service]\nExecStartPre=-/usr/bin/python3 /usr/share/sddm/themes/linuxdeploy/boot-lines\n' | sudo tee /etc/systemd/system/sddm.service.d/linuxdeploy.conf > /dev/null || stop
    for name in material material-dark; do
        if [ -d "/usr/share/sddm/themes/$name" ]; then run sudo ln -sf ../linuxdeploy/Boot.qml "/usr/share/sddm/themes/$name/"; fi
    done
    # A login screen somebody chose stays.
    if [ ! -e /etc/sddm.conf.d/linuxdeploy.conf ]; then
        printf '[General]\nInputMethod=qtvirtualkeyboard\n\n[Theme]\nCurrent=linuxdeploy\n' \
            | sudo tee /etc/sddm.conf.d/linuxdeploy.conf > /dev/null || stop
        if [ -s "$look/current" ]; then linuxdeploy-look login; fi
    fi
fi

if [ "$desktop" = hyprland ]; then
    step=settings
    say "$t_settings"
    hypr="$config/hypr"
    # With another setup in use, the settings meant here are the ones kept.
    if [ -s "$look/current" ] && [ -d "$look/before/config/hypr" ]; then hypr="$look/before/config/hypr"; fi
    settings="$hypr/hyprland.lua"
    [ -f "$settings" ] || { echo "$settings is missing."; stop; }
    [ -e "$settings.before-update" ] || run cp "$settings" "$settings.before-update"
    owner="$(stat -c %u:%g "$settings")"
    run cp "$source/hyprland/hypr/rotate.sh" "$hypr/rotate.sh"

    # Puts a line into the list of what Hyprland starts, once.
    starts() {
        grep -qF "$1" "$settings" || START="    hl.exec_cmd(\"$2\")" run awk -i inplace \
            '{ print } !done && /^hl\.on\("hyprland\.start"/ { print ENVIRON["START"]; done = 1 }' "$settings"
        grep -qF "$1" "$settings" || { echo "The list of what Hyprland starts was not found."; stop; }
    }
    starts blueman-applet blueman-applet
    starts hypr/rotate.sh 'bash ~/.config/hypr/rotate.sh'
    starts hyprpaper.conf 'test -e ~/.config/hypr/hyprpaper.conf && hyprpaper'
    starts 'linuxdeploy-guide --first' 'linuxdeploy-guide --first'
    # shellcheck disable=SC2016
    grep -qF '"linuxdeploy-guide")' "$settings" \
        || printf '\nhl.bind("SUPER + F1", hl.dsp.exec_cmd("linuxdeploy-guide"))\n' >> "$settings"
    if [ "$(id -u)" = 0 ]; then run chown "$owner" "$settings" "$settings.before-update" "$hypr/rotate.sh"; fi
else
    sed 's/^Exec=.*/& --first/' "$source/guide/guide.desktop" | sudo tee /etc/xdg/autostart/linuxdeploy-guide.desktop > /dev/null || stop
fi

step=menu
say "$t_menu"
for file in /boot/EFI/LinuxDeploy/menu.conf /etc/default/grub; do
    if sudo test -f "$file"; then run sudo sed -i 's/ \{0,1\}\bquiet\b//' "$file"; fi
done
if sudo test -f /boot/grub/grub.cfg; then run sudo grub-mkconfig -o /boot/grub/grub.cfg; fi

say "$t_done"
linuxdeploy-hardware
