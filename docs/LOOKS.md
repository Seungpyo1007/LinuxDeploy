# Hyprland setups

On Hyprland, the first steps guide has the page "Looks" with three setups
that people made and share:

| Setup | Made by | Installed with |
| --- | --- | --- |
| [end-4](https://github.com/end-4/dots-hyprland) | end-4 and contributors, GPL-3.0 | `./setup install` of the repository |
| [Caelestia](https://github.com/caelestia-dots/caelestia) | caelestia-dots, GPL-3.0 | `caelestia install` from the package `caelestia-cli` in the AUR |
| [ML4W](https://github.com/mylinuxforwork/dotfiles) | Stephan Raabe, GPL-3.0 | The stable installer of ml4w.com |

LinuxDeploy contains nothing of them. `linuxdeploy-look` downloads and runs
the installer of the people who made the setup. It takes the version that
is current at that time, so a setup can change or break without a change in
LinuxDeploy. These installers use administrator rights and install packages
from the Arch User Repository, which users maintain.

```bash
linuxdeploy-look install caelestia
linuxdeploy-look restore
linuxdeploy-look current
```

## What is kept

Before anything is installed, the settings in `~/.config` and the settings
of the shell in the home folder are copied to
`~/.local/share/linuxdeploy/look/before`. The profiles of browsers and a few
programs with large data are left out, and are not touched when going back.

Going back, also by itself when an installation fails, replaces only what
the setup changed. What the setup wrote is moved to a folder `replaced-` with
the date next to the copy, and not deleted. The packages stay installed, and
so do small settings of the system such as the groups end-4 adds the user to.

Changing from one setup to another goes back first, so the settings kept are
always the user's own.

## What every setup gets

The setups know nothing of this computer. LinuxDeploy adds one line to the
file each of them has for the user's own settings. It loads
`~/.config/linuxdeploy/look.lua` with the keyboard layout, the input method,
the scale of the screen, the turning of the screen on tablets, and Super+F1
for the guide.

## Left out

HyDE is as well known as these, but its installer also changes GRUB, the
login screen and the settings of pacman, which would get in the way of the
boot menu and could not be taken back.

The pictures in `docs/assets/looks` were taken in a virtual machine.
