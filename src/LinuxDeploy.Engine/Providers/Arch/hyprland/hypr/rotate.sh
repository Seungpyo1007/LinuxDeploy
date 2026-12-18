#!/usr/bin/env bash
# Turns the built-in screen, the touchscreen and the pen with the device.
# Started by hyprland.lua; take the line out there to keep the screen still.
# Does nothing on a computer without the program that reads the sensor.

command -v monitor-sensor > /dev/null || exit 0

# Name, resolution, refresh rate and scale of the built-in screen, so that
# turning it changes nothing else. A screen on a cable is left alone. Only
# the four spaces in front tell its name from the names of its workspaces.
screen() {
    hyprctl monitors -j | tr -d '",' | awk '
        /^ {4}name:/ { builtin = ($2 ~ /^(eDP|LVDS|DSI)/); if (builtin) name = $2 }
        builtin && $1 == "width:" { width = $2 }
        builtin && $1 == "height:" { height = $2 }
        builtin && $1 == "refreshRate:" { rate = $2 }
        builtin && $1 == "scale:" { print name, width "x" height "@" rate, $2; exit }'
}

turn() {
    local name mode scale
    read -r name mode scale < <(screen)
    [ -n "$scale" ] || return 0
    hyprctl eval "hl.monitor({ output = \"$name\", mode = \"$mode\", position = \"auto\", scale = $scale, transform = $1 })
        hl.config({ input = { touchdevice = { transform = $1 }, tablet = { transform = $1 } } })" > /dev/null
}

# "left-up" means that the left edge of the device points up.
monitor-sensor | while read -r line; do
    case "$line" in
        *orientation*normal*) turn 0 ;;
        *orientation*left-up*) turn 1 ;;
        *orientation*bottom-up*) turn 2 ;;
        *orientation*right-up*) turn 3 ;;
    esac
done
