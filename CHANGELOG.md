# Changelog

All notable changes to this project are documented in this file.

The format is based on [Keep a Changelog](https://keepachangelog.com/en/1.1.0/),
and this project adheres to [Semantic Versioning](https://semver.org/spec/v2.0.0.html).

## [Unreleased]

## [0.3.0-preview] - 2026-12-18

Installed on one real computer, an ASUS ROG Flow Z13 (2025), next to Windows.
Installation stays locked until more computers have been tried: Install
starts a practice run.

### Added

- A boot menu of its own, `LinuxDeploy.Boot`: a graphical screen to choose
  Linux or Windows with the keyboard, a mouse or a finger, in the language
  of the installation. It starts the Linux kernel directly. GRUB stays
  behind it: Esc opens it, and it starts by itself when the menu cannot.
- A guide to the first steps opens at the first login to Linux: opening
  programs, shortcuts of the desktop, installing and updating programs, and
  settings, with buttons to try them. On Hyprland it also changes the
  wallpaper: three to choose from, or a picture of your own.
- A login screen of its own on Hyprland, with an on-screen keyboard. The guide
  also offers two that others made, and each setup brings the one that goes
  with it.
- The guide fits a narrow window, as next to other windows or on a screen
  with another scale: nothing is cut off at its right edge any more.
- The login screen appears out of black. The guide can replace the messages
  of a starting Linux with an animation, the logo and a bar (off at first).
- Two more designs of the login screen after Material 3, light and dark, in
  eight colours or in the colour of the wallpaper.
- The guide is called LinuxDeploy, with its icon, like the window in Windows.
  Its language can be changed in its settings, and for all of Linux with
  `linuxdeploy-language`.
- One command brings a Linux that an earlier version installed up to date
  (`tools/update-linux.sh`).
- Three well-known Hyprland setups to choose from in the guide: end-4,
  Caelestia and ML4W. The earlier settings are kept and come back with one
  button (docs/LOOKS.md).
- The messages of a starting Linux are shown after choosing it in the boot
  menu, as Arch Linux is known for.
- A page to choose programs: browsers, AI coding tools (Claude Code, Codex,
  Gemini CLI, opencode, Qwen Code) and code editors. They are ready at the
  first start. The list is a JSON file that can be extended
  (docs/PROGRAMS.md).
- The screen turns with the device on the ASUS ROG Flow Z13.
- Drivers that fit the computer: Vulkan for the graphics card, the driver from
  NVIDIA for cards from the GTX 16 and RTX 20 series on, support for
  fingerprint readers and more. When the NVIDIA driver does not work on the
  first start, the open source driver takes over.
- `linuxdeploy-hardware` tells in Linux which parts have a driver, and makes
  a report without personal data to share (docs/HARDWARE.md).
- The check page says what to expect from the graphics card, Wi-Fi, sound and
  other parts in Linux: confirmed on this model, should work, not known or
  will not work. It warns when no network device is expected to work.

### Changed

- The window is new: built with WinUI 3, the controls of Windows 11, with
  the steps on the left. It follows light and dark mode, scrolls with a
  finger and opens in about half the time.
- The program is two programs now. `LinuxDeploy.exe` is the window and
  `LinuxDeploy.Engine.exe` does the work; the administrator prompt names
  the second. The download grows to about 57 MB unpacked, because the parts
  of WinUI come along.
- `--preflight-report` moved to `LinuxDeploy.Engine.exe`.
- A desktop no longer brings Firefox by itself; it is ticked on the new
  page. It comes in the language of the installation.
- When Windows cannot be made small enough, the message names the file in
  the way, and says what helps: a restart, or turning off point-in-time restore.
- Files of NTFS itself that keep Windows from shrinking, such as the map
  of the file table, are moved out of the way with the interface Windows'
  own defragmenter uses.

### Fixed

- The on-screen keyboard of the end-4 setup did not type until the computer
  was restarted. After installing a setup the guide now restarts it.
- Hyprland no longer opens a window with its release news after the first
  start.
- The Vulkan driver for the graphics card is installed, so games and
  programs that need it can draw with the card.
- Bluetooth works after the installation; Hyprland gets Blueman to pair
  devices.
- The clock in Windows is no longer off by the time zone after an
  installation.
- The installer saves how far it came at every step, so a computer that
  was switched off halfway leaves a trace, and shows the time left while
  it waits for the internet instead of looking frozen.

## [0.2.0-preview] - 2026-12-15

Installing and removing work in a virtual machine with Windows 11. On a
real computer installation stays locked: Install starts a practice run.

### Added

- The install step downloads the Arch Linux image, continues an
  interrupted download, falls back to another mirror, and checks the
  SHA-256 checksum published on archlinux.org.
- Practice run: every stage is carried out as far as it can be without
  changing the computer, and each change is written to a log instead.
  Real installation stays locked until it has been tested in a virtual
  machine.
- Written, and locked behind the practice run: shrinking the Windows
  volume, creating the partitions, copying the installer, the one-time
  boot entry, the unattended install script, the journal, rollback and a
  manage screen that removes Linux again.
- The review step offers to hand the current Wi-Fi network to the
  installer and can save the plan as a text file.
- Device profile for the ASUS ROG Flow Z13 (2025).
- `--dry-run` option. Downloads and logs are kept under
  `%ProgramData%\LinuxDeploy`.
- Tests, run by the build check. They include running the install script
  and its first-start script in a sandbox with stand-in programs.
- `tools/vm-test`: runs the installer, the installed system's boot menu
  and its first start in a QEMU virtual machine.
- Hyprland as a desktop choice. It is installed ready to use: a bar, a
  program launcher, a terminal, a lock screen, a login screen, sound
  and, for Korean and Japanese, an input method, with their settings in
  the new user's home folder.
- `tools/vm-test/windows`: puts Windows 11 in a virtual machine and runs
  a real installation and its removal there.
- Issue forms, a pull request template, a security policy and a code of
  conduct.
- Build check for every pull request and a workflow that builds a release
  from a tag.

### Fixed

- Rollback finds a partition that was created but not yet recorded, never
  deletes one that is not where it was created, and says so instead of
  reporting success when Windows did not get its space back.
- Only partitions that can be the program's own are ever formatted or
  deleted, whatever the journal names.
- The installer's boot entry never takes a number the boot order still
  names, and is removed once Linux is installed.
- The installer is told to keep its partition mounted.
- Found by running the installer in a virtual machine: the boot menu no
  longer lists every firmware entry, the install log is kept in the new
  system, waiting for a network no longer fills the screen with errors,
  the hardware clock is read as local time but never written, the clock
  is synchronised before packages are checked, and the first-start files
  remove themselves.

- Found by a real installation in a virtual machine with Windows: the
  installer's boot entry named its partition by the number Windows
  reports, which is not the partition's place on the disk, so the
  firmware started Windows again. The place is now read from the disk.
- Mounting the installer's partition no longer fails with "invalid
  parameter".
- Removing Linux a second time, after a first attempt that did not
  finish, no longer mistakes the regrown Windows partition for a
  stranger's.
- A second installation is refused while an earlier one is still
  recorded.
- The window no longer opens taller than the screen, where its buttons
  ended up under the taskbar.
- The image is no longer said to be checked against a PGP signature,
  which this version does not do.
- Answering No to the administrator prompt when removing Linux no
  longer reads as a removal that failed halfway.
- When the installer fails, its reason is kept in the program's log. It
  used to be deleted together with the installer's partition.
- The installer gives up on a network without internet after three
  minutes, as it says, instead of up to thirteen.
- The line under a page title is no longer cut off when the page is
  scrolled.

### Changed

- Linux always gets its own 1 GiB startup partition; the Windows startup
  partition is never written to.
- Encrypting the Linux partition is shown as unavailable.
- Only one LinuxDeploy window can be open at a time.
- The README shows drawn images only, so nothing appears as code where
  Mermaid is not rendered.
- The project follows Git Flow: `develop` is the default branch.

## [0.1.0-preview] - 2026-12-13

First preview. Nothing is installed and nothing on the disk is changed.

### Added

- System check: firmware, disk layout, Secure Boot, BitLocker, Fast
  Startup, free space and power, each with a plain explanation and steps
  to fix.
- Animated introduction with a simple and an advanced mode.
- Interface in English, Korean and Japanese.
- Wizard: distribution, account, space and a review of every change.
- `--preflight-report <file>` writes the system check to a text file
  without opening a window.
- `--lang` selects the interface language.

[Unreleased]: https://github.com/Seungpyo1007/LinuxDeploy/compare/v0.3.0-preview...develop
[0.3.0-preview]: https://github.com/Seungpyo1007/LinuxDeploy/compare/v0.2.0-preview...v0.3.0-preview
[0.2.0-preview]: https://github.com/Seungpyo1007/LinuxDeploy/compare/v0.1.0-preview...v0.2.0-preview
[0.1.0-preview]: https://github.com/Seungpyo1007/LinuxDeploy/releases/tag/v0.1.0-preview
