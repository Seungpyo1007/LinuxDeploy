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
> **Preview build.** The wizard, the system check and the introduction work.
> Installation itself is not implemented yet, so nothing on your disk is
> changed. Do not rely on it until a release says otherwise.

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

Solid boxes exist today. Dashed boxes are planned.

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
| Wizard: distribution, account, space, review | Done (collects answers only) |
| Image download with SHA-256 and PGP verification | Planned |
| Unattended installer configuration (`archinstall`) | Planned |
| Volume shrink, partitions, one-time boot entry | Planned |
| Journal and rollback | Planned |
| Device profiles (ASUS ROG Flow Z13 first) | Planned |
| More distributions (Debian first) | Planned |

## Architecture

The program is two binaries. The window, the wizard and all text live in a
.NET Framework application. Everything that needs raw Win32 access lives in
a native library behind a small C interface.

<picture>
  <source media="(prefers-color-scheme: dark)" srcset="docs/assets/architecture.en.dark.svg">
  <img src="docs/assets/architecture.en.light.svg" alt="Architecture: the application calls the native library, which reads Windows and the hardware" width="100%">
</picture>

Graphs of every step and every component are in
[docs/ARCHITECTURE.md](docs/ARCHITECTURE.md).

| Part | Owns |
| --- | --- |
| `Views` | One screen each. A step implements `IWizardStep`: `Enter` shows it, `Leave` validates and stores its answers |
| `Wizard` | `MainWindow` moves between steps, `WizardState` holds the answers, `Motion` holds the animations |
| `Localization` | `Localizer` reads `key = text` files embedded in the executable and tells every screen when the language changes |
| `Preflight` | `PreflightEvaluator` turns raw facts into pass, warning or blocked, with a plain explanation and steps to fix |
| `Interop` | `NativeCore` is the only place that calls the native library |
| `LinuxDeploy.Core` | Reads firmware, registry, disk and power state. It never decides anything and never shows text |

## Disk layout

<picture>
  <source media="(prefers-color-scheme: dark)" srcset="docs/assets/disk.en.dark.svg">
  <img src="docs/assets/disk.en.light.svg" alt="The disk before and after: Windows becomes smaller and Linux is added" width="100%">
</picture>

The separate Linux startup partition is only created when the existing
startup partition (the EFI system partition) is smaller than 300 MiB, which
is the case on most PCs that shipped with Windows.

## Requirements

| Requirement | Why |
| --- | --- |
| Windows 10 (1903 or later) or Windows 11, 64-bit | .NET Framework 4.8 is built in, so nothing has to be installed first |
| UEFI firmware and a GPT disk | The one-time boot entry is a UEFI feature |
| Secure Boot off | The Arch installer image is not signed for Secure Boot |
| 51 GiB free on the Windows volume | 30 GiB smallest Linux, 1 GiB startup partition, 20 GiB left for Windows |
| Charger connected (recommended) | Running on battery is a warning, with a stronger one below 30% |

BitLocker and Fast Startup do not block: you are told to save the recovery
key, and Fast Startup is turned off for you.

## Building

Visual Studio 2022 or the Build Tools, with the *Desktop development with
C++* and *.NET desktop build tools* workloads and the .NET Framework 4.8
targeting pack.

```powershell
msbuild LinuxDeploy.sln /p:Configuration=Release /p:Platform=x64
```

The result is `bin\Release\LinuxDeploy.exe` with `LinuxDeploy.Core.dll`
beside it.

## Running

```powershell
bin\Release\LinuxDeploy.exe
```

| Option | Effect |
| --- | --- |
| `--lang en`, `--lang ko`, `--lang ja` | Use this language instead of the Windows display language |
| `--preflight-report <file>` | Write the system check to a text file without opening a window. Exit code 0 means ready, 1 means blocked |

## Repository layout

| Path | Contents |
| --- | --- |
| `src/LinuxDeploy.Core` | Native library. Public headers are in `include/linuxdeploy` |
| `src/LinuxDeploy.App/Views` | Wizard screens and the introduction |
| `src/LinuxDeploy.App/Wizard` | Step interface, shared state, animations |
| `src/LinuxDeploy.App/Localization` | Language files and their loader |
| `src/LinuxDeploy.App/Preflight` | Rules that judge the system check |
| `src/LinuxDeploy.App/Interop` | P/Invoke declarations |
| `tools` | `make-icon.ps1` draws the application icon, `make-diagrams.ps1` draws the diagrams on this page |
| `docs` | [Specification](docs/SPEC.md) and [architecture notes](docs/ARCHITECTURE.md) |

## Roadmap

| Phase | Scope | State |
| --- | --- | --- |
| 0 | Toolchain, repository, empty build | Done |
| 1 | Read-only system check | Done |
| 1.5 | Wizard, introduction, three languages | Done |
| 2 | Provider interface, Arch image download and verification | Next |
| 3 | Unattended installer configuration | Planned |
| 4 | Staging partition and one-time boot entry, dry-run mode | Planned |
| 5 | Device profiles | Planned |
| 6 | Rollback | Planned |
| 7 | CI builds and releases | Planned |
| 8 | More distributions | Planned |

## Contributing

See [CONTRIBUTING.md](CONTRIBUTING.md). Commits follow Conventional
Commits; code, comments and documentation are written in English.

## License

[GPL-3.0](LICENSE)
