# Changelog

All notable changes to this project are documented in this file.

The format is based on [Keep a Changelog](https://keepachangelog.com/en/1.1.0/),
and this project adheres to [Semantic Versioning](https://semver.org/spec/v2.0.0.html).

## [Unreleased]

### Added

- Issue forms, a pull request template, a security policy and a code of
  conduct.
- Build check for every pull request and a workflow that builds a release
  from a tag.

### Changed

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
