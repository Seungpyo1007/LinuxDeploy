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

## Login screens

On Hyprland the login screen is LinuxDeploy's own. The page offers it in two
more designs, Material and Material Dark. Their arrangement follows
`material-you` of [qylock](https://github.com/Darkkal44/qylock) (GPL-3.0). The
code and the backgrounds are drawn for LinuxDeploy, so no picture or font of
somebody else comes with them.

The page also offers two that others made, both under the GPL-3.0:

| Screen | Goes with |
| --- | --- |
| [Silent](https://github.com/uiriansan/SilentSDDM) | end-4 and ML4W, with the wallpaper they start with |
| [Astronaut](https://github.com/Keyitdev/sddm-astronaut-theme) | Caelestia |

`linuxdeploy-login set silent` copies a version that was tried to
`/usr/share/sddm/themes` and runs none of its scripts. The screen is opened as
a test first. When it does not load, the one in use stays, because nobody
could log in with it. Installing a setup changes the login screen as well, and
going back brings LinuxDeploy's.

## Left out

HyDE is as well known as these, but its installer also changes GRUB, the
login screen and the settings of pacman, which would get in the way of the
boot menu and could not be taken back.

The pictures in `docs/assets/looks` were taken in a virtual machine.
