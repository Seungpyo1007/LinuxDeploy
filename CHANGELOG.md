# Changelog

All notable changes to this project are documented in this file.

The format is based on [Keep a Changelog](https://keepachangelog.com/en/1.1.0/),
and this project adheres to [Semantic Versioning](https://semver.org/spec/v2.0.0.html).

## [Unreleased]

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
- Tests, run by the build check.
- Issue forms, a pull request template, a security policy and a code of
  conduct.
- Build check for every pull request and a workflow that builds a release
  from a tag.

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

[Unreleased]: https://github.com/Seungpyo1007/LinuxDeploy/compare/v0.1.0-preview...develop
[0.1.0-preview]: https://github.com/Seungpyo1007/LinuxDeploy/releases/tag/v0.1.0-preview
