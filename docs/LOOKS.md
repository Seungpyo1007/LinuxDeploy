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
more designs, Material and Material Dark, each in eight colours or in the
colour that stands out in the wallpaper, with that wallpaper behind it. Their arrangement follows
`material-you` of [qylock](https://github.com/Darkkal44/qylock) (GPL-3.0). The
code and the backgrounds are drawn for LinuxDeploy, so no picture or font of
somebody else comes with them.

The page also offers two that others made, both under the GPL-3.0:

- [Silent](https://github.com/uiriansan/SilentSDDM)
- [Astronaut](https://github.com/Keyitdev/sddm-astronaut-theme)

`linuxdeploy-login set silent` copies a version that was tried to
`/usr/share/sddm/themes` and runs none of its scripts. The screen is opened as
a test first. When it does not load, the one in use stays, because nobody
could log in with it. Installing a setup changes the login screen to Material Dark with the
wallpaper the setup starts with, and going back brings LinuxDeploy's.

## Left out

HyDE is as well known as these, but its installer also changes GRUB, the
login screen and the settings of pacman, which would get in the way of the
boot menu and could not be taken back.

## The start

Linux starts with its messages, as Arch Linux is known for. LinuxDeploy's
login screens then appear out of black instead of all at once.

The guide's settings can replace the messages with an animation: the logo of
Arch Linux and a bar on black, with Plymouth. The logo is taken from the
installed system, so LinuxDeploy does not contain it. `linuxdeploy-boot-animation
on` builds the start image anew and only then adds the parameters to the boot
menu; when anything fails, it takes everything back. GRUB behind the menu is
not changed and keeps starting Linux with the messages. Esc shows the
messages during the animation.

## Pictures and licences

The licence of a setup or a login screen covers its code. It does not say
whose the wallpapers are that come with it, and their makers do not always
know. For that reason:

- LinuxDeploy contains no file of them. They are copied from their makers
  when somebody chooses them.
- `docs/assets/looks` holds pictures only of what LinuxDeploy draws itself,
  taken in a virtual machine. For what others made, the guide shows the
  picture its maker publishes, from the maker's own address.
- A screen is added to the list only when its code has a free licence and
  it shows no characters or marks of games, films or companies.
