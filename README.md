<p align="center">
  <img src="docs/assets/icon.png" width="96" alt="LinuxDeploy icon: a penguin">
</p>

<h1 align="center">LinuxDeploy</h1>

<p align="center">
  Install Linux next to Windows, from Windows.<br>
  No USB stick and no bootloader setup by hand.
</p>

<p align="center">
  <b>English</b> | <a href="README.ko.md">한국어</a> | <a href="README.ja.md">日本語</a>
</p>

<p align="center">
  <a href="https://github.com/Seungpyo1007/LinuxDeploy/actions/workflows/build.yml"><img src="https://github.com/Seungpyo1007/LinuxDeploy/actions/workflows/build.yml/badge.svg?branch=develop" alt="Build"></a>
  <a href="https://github.com/Seungpyo1007/LinuxDeploy/releases"><img src="https://img.shields.io/github/v/release/Seungpyo1007/LinuxDeploy?include_prereleases&amp;label=release" alt="Release"></a>
  <a href="LICENSE"><img src="https://img.shields.io/github/license/Seungpyo1007/LinuxDeploy" alt="License: GPL-3.0"></a>
</p>

> [!WARNING]
> **Preview build. Installation is locked.** It has been tested in virtual
> machines and installed on one real computer. Until more have been
> tested, pressing Install starts
> a **practice run**: the image is downloaded and verified, every
> file for the installer is built, and each change is only written to a
> log. Nothing on your disk is changed.

## What it does

- **No USB stick.** The installer is started from a small partition on the
  same disk, through a one-time boot entry.
- **Windows stays.** The Windows volume is only made smaller. Nothing is
  deleted or formatted.
- **It can be undone.** Every finished change is written to a journal, so a
  cancelled or failed installation gives the space back to Windows.

Arch Linux is the first distribution. Distributions are added as providers,
so Debian and others can follow without touching the disk and boot logic.

## How it works

Solid steps work today. Dashed steps are written but have not been run on a real disk yet.

<picture>
  <source media="(prefers-color-scheme: dark)" srcset="docs/assets/flow.en.dark.svg">
  <img src="docs/assets/flow.en.light.svg" alt="Six steps from the system check to choosing Linux or Windows at startup" width="100%">
</picture>

## Status

| Area | State |
| --- | --- |
| System check: firmware, disk layout, Secure Boot, BitLocker, Fast Startup, free space, power | Done |
| Introduction with simple and advanced modes | Done |
| Interface in English, Korean and Japanese | Done |
| Wizard: distribution, account, space, review, Wi-Fi hand-over, saving the plan | Done |
| Image download with resume, mirror fallback and SHA-256 verification | Done |
| Practice run: every stage, with changes logged instead of made | Done |
| Volume shrink, partitions, installer files, one-time boot entry | Run for real in a virtual machine with Windows 11; still locked |
| Unattended install script (`pacstrap`), boot menu with Linux and Windows | Run in a virtual machine and on an ASUS ROG Flow Z13 (2025) |
| Journal, rollback and "Remove Linux" | Run for real in a virtual machine with Windows 11; still locked |
| Device profiles (ASUS ROG Flow Z13 first) | Packages installed in a virtual machine; not yet on the device |
| [Hardware detection](docs/HARDWARE.md): what will work in Linux, and the drivers that fit | Run in a virtual machine; no real NVIDIA card tried yet |
| Programs to install with Linux: browsers, AI coding tools, editors, own lists | Installed in a virtual machine; not yet on hardware |
| PGP signature verification of the image | Planned |
| Encrypting the Linux partition, installing next to BitLocker | Planned |
| More distributions (Debian first) | Planned |

## Architecture

The program is in two halves. `LinuxDeploy.exe` is the window, written in
Rust with WinUI 3, the controls of Windows 11 itself. It only shows things:
everything about the computer is decided and done by
`LinuxDeploy.Engine.exe`, a .NET Framework program without a window, with a
small native library for what only C++ can reach.

<picture>
  <source media="(prefers-color-scheme: dark)" srcset="docs/assets/architecture.en.dark.svg">
  <img src="docs/assets/architecture.en.light.svg" alt="Architecture: the application calls the native library, which reads Windows and the hardware" width="100%">
</picture>

Graphs of every step and every component are in
[docs/ARCHITECTURE.md](docs/ARCHITECTURE.md).

| Part | Owns |
| --- | --- |
| `LinuxDeploy.Ui` | The window: pages, texts on them and the way between them. Knows nothing about disks |
| `Serve` | `Session` answers the window, one line of JSON at a time, and is the only way in |
| `Localization` | `Localizer` reads `key = text` files that both halves share |
| `Preflight` | `PreflightEvaluator` turns raw facts into pass, warning or blocked, with a plain explanation and steps to fix |
| `Install` | The plan, the stages that carry it out, the journal of finished changes, rollback, and the elevated worker that makes real changes |
| `Providers` | Everything about one distribution: where its image is, and the script that installs it without questions |
| `Payload` | Download with resume, SHA-256, and reading files straight out of the image |
| `Platform` | Disk, firmware and Windows settings behind interfaces, each with a practice version that only logs |
| `Profiles` | Hardware-specific additions as data files |
| `Interop` | `NativeCore` is the only place that calls the native library |
| `LinuxDeploy.Core` | Reads firmware, registry, disk and power state, and writes UEFI boot entries. It never decides anything and never shows text |
| `LinuxDeploy.Boot` | The boot menu of the installed computer: a UEFI program inside the engine. It starts Linux or Windows and writes nothing |

## Disk layout

<picture>
  <source media="(prefers-color-scheme: dark)" srcset="docs/assets/disk.en.dark.svg">
  <img src="docs/assets/disk.en.light.svg" alt="The disk before and after: Windows becomes smaller and Linux is added" width="100%">
</picture>

Linux always gets its own 1 GiB startup partition, so the Windows startup
partition (the EFI system partition) is never written to. During
installation a 2 GiB partition at the end holds the installer; it is
removed afterwards and its space goes to Linux.

## Requirements

| Requirement | Why |
| --- | --- |
| Windows 10 (1903 or later) or Windows 11, 64-bit | .NET Framework 4.8 is built in and WinUI comes along, so nothing has to be installed first |
| UEFI firmware and a GPT disk | The one-time boot entry is a UEFI feature |
| Secure Boot off | The Arch installer image is not signed for Secure Boot |
| 51 GiB free on the Windows volume | 30 GiB smallest Linux, 1 GiB startup partition, 20 GiB left for Windows |
| Charger connected (recommended) | Running on battery is a warning, with a stronger one below 30% |

Fast Startup does not block: it is turned off for you. With BitLocker on,
the system check warns and a practice run continues, but a real
installation is refused for now.

The installer downloads Linux after the restart, so it needs the internet:
a network cable, a phone with USB tethering, or the Wi-Fi network Windows
is using, which the review step offers to hand over.

## Building

Visual Studio 2022 or the Build Tools, with the *Desktop development with
C++* and *.NET desktop build tools* workloads and the .NET Framework 4.8
targeting pack, and [Rust](https://rustup.rs) 1.95 or later.

```powershell
tools\build.ps1
```

The result is in `bin\Release`. `tools\build.ps1 -Package <folder>` copies
only what is needed to run it: about 57 MB, most of it WinUI.

## Running

```powershell
bin\Release\LinuxDeploy.exe
```

| Option | Effect |
| --- | --- |
| `--lang en`, `--lang ko`, `--lang ja` | Use this language instead of the Windows display language |
| `LinuxDeploy.Engine.exe --preflight-report <file>` | Write the system check to a text file without opening a window. Exit code 0 means ready, 1 means blocked |
| `--dry-run` | Practice run. This is already what happens without any option while installation is locked |

Downloads, logs and the files of a practice run are kept under
`%ProgramData%\LinuxDeploy`.

## Updating an installed Linux

A Linux that an earlier LinuxDeploy installed gets what was added since with
one command, in a terminal on its desktop. Your own settings stay.

```bash
bash <(curl -fsSL https://raw.githubusercontent.com/Seungpyo1007/LinuxDeploy/develop/tools/update-linux.sh)
```

## Repository layout

| Path | Contents |
| --- | --- |
| `src/LinuxDeploy.Core` | Native library. Public headers are in `include/linuxdeploy` |
| `src/LinuxDeploy.Boot` | Boot menu, a UEFI program without a runtime library |
| `src/LinuxDeploy.Ui` | The window, in Rust with WinUI 3 |
| `src/LinuxDeploy.Engine/Serve` | What the window can ask for |
| `src/LinuxDeploy.Engine/Localization` | Language files and their loader |
| `src/LinuxDeploy.Engine/Preflight` | Rules that judge the system check |
| `src/LinuxDeploy.Engine/Install` | Plan, stages, journal, rollback, elevated worker |
| `src/LinuxDeploy.Engine/Providers` | Distribution providers; `Arch/install.sh` is the unattended installer |
| `src/LinuxDeploy.Engine/Payload` | Download, checksum, image reader |
| `src/LinuxDeploy.Engine/Platform` | Disk, firmware and settings services, real and practice |
| `src/LinuxDeploy.Engine/Profiles` | Device profiles |
| `src/LinuxDeploy.Engine/Interop` | P/Invoke declarations |
| `tests/LinuxDeploy.Tests` | Tests, run by the build check |
| `tools` | `make-icon.ps1` draws the application icon, `make-diagrams.ps1` draws the diagrams on this page |
| `docs` | [Specification](docs/SPEC.md) and [architecture notes](docs/ARCHITECTURE.md) |

## Roadmap

| Phase | Scope | State |
| --- | --- | --- |
| 0 | Toolchain, repository, empty build | Done |
| 1 | Read-only system check | Done |
| 1.5 | Wizard, introduction, three languages | Done |
| 2 | Provider interface, Arch image download and verification | Done |
| 3 | Unattended install script | Written |
| 4 | Partitions and one-time boot entry, practice run | Written; practice run done |
| 5 | Device profiles | Written |
| 6 | Rollback | Written |
| 7 | CI builds and releases | Done |
| 8 | Testing every write in a virtual machine, then on a real computer, then unlocking installation | Virtual machine done |
| 9 | PGP verification, encryption, BitLocker | Planned |
| 10 | More distributions | Planned |

## Contributing

See [CONTRIBUTING.md](CONTRIBUTING.md). Commits follow Conventional
Commits; code, comments and documentation are written in English.

## License

[GPL-3.0](LICENSE)
