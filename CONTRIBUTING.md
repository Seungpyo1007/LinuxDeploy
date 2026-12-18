# Contributing

Thank you for helping. This page describes how changes get into the
project.

## Branches

The project follows [Git Flow](https://nvie.com/posts/a-successful-git-branching-model/).

| Branch | Purpose | Starts from | Merges into |
| --- | --- | --- | --- |
| `main` | Released code only. Every commit is a release and has a tag | | |
| `develop` | The next release. Default branch, target of pull requests | | |
| `feature/<name>` | One change or feature | `develop` | `develop` |
| `release/<version>` | Stabilising a release: version number, changelog, fixes | `develop` | `main` and `develop` |
| `hotfix/<version>` | Urgent fix for a released version | `main` | `main` and `develop` |

Rules:

- Nobody commits to `main` or `develop` directly. Work on a branch and open
  a pull request.
- Merges into `main` and `develop` keep a merge commit (`--no-ff`), so a
  feature can be seen and reverted as one unit.
- Branch names use lower case and hyphens: `feature/arch-image-download`.

### A feature

```
git switch develop
git pull
git switch -c feature/arch-image-download
# commit, push, open a pull request against develop
```

### A release

```
git switch -c release/0.2.0 develop
# set the version, move the "Unreleased" changelog entries under 0.2.0
git switch main
git merge --no-ff release/0.2.0
git tag -a v0.2.0 -m "LinuxDeploy 0.2.0"
git switch develop
git merge --no-ff release/0.2.0
git push origin main develop v0.2.0
```

Pushing the tag builds the release and attaches the zip to it.

### A hotfix

Same as a release, but the branch starts from `main` and is named
`hotfix/<version>`, with the patch number raised.

## Versions

Versions follow [Semantic Versioning](https://semver.org/). Until 1.0.0 the
minor number is raised for new features and the patch number for fixes.
The version is set in four places that must agree:

- `ld_core_version` in `src/LinuxDeploy.Core/src/core.cpp`,
- `AssemblyVersion` and `AssemblyFileVersion` in
  `src/LinuxDeploy.Engine/Properties/AssemblyInfo.cs`,
- `version` in `src/LinuxDeploy.Ui/Cargo.toml`,
- the heading in `CHANGELOG.md`.

Tags are `v<version>`, with a suffix such as `-preview` for pre-releases.

## Changelog

`CHANGELOG.md` follows [Keep a Changelog](https://keepachangelog.com/).
A pull request that changes what a user sees adds a line under
"Unreleased".

## Commit messages

This project follows [Conventional Commits](https://www.conventionalcommits.org/).

```
<type>(<optional scope>): <summary in imperative mood, no trailing period>

<optional body explaining why, wrapped at 72 columns>
```

Types: `feat`, `fix`, `docs`, `style`, `refactor`, `test`, `build`, `ci`,
`chore`.

Scopes: `core`, `boot`, `engine`, `ui`, `providers`, `profiles`, `docs`.

Examples:

```
feat(core): detect BitLocker protection state
fix(ui): keep the window responsive during ISO download
```

Keep each commit to one logical change that builds on its own.

## Pull requests

- Target `develop`, unless it is a release or a hotfix.
- The build check must pass.
- Fill in the template: what changed, why, and how it was tested.
- Keep a pull request to one topic. Two small ones are reviewed faster
  than one large one.

## Issues

Use the forms: a bug report asks for the output of
`LinuxDeploy.Engine.exe --preflight-report report.txt`, which describes the PC
without any personal data. Security problems are reported privately, see
[SECURITY.md](SECURITY.md).

## Code

- All code, comments and documentation are written in English. The
  translated READMEs and the interface texts are the exception.
- C++: C++20, warnings are errors (`/W4 /WX`). Nothing but plain C types
  crosses the `LinuxDeploy.Core` ABI.
- C#: targets .NET Framework 4.8, warnings are errors.
- Rust: `cargo clippy` without remarks. The window decides nothing about the
  computer; a rule belongs in the engine, where it can be tested.
- Formatting follows `.editorconfig`.
- A new interface text is added to all three files in
  `src/LinuxDeploy.Engine/Localization/Strings`.

## Safety

Any change that writes to a disk, partition table, registry or UEFI
variable must go through the services in `Platform`, so that it has a
practice version, must record itself in the journal, and must be exercised
in a virtual machine before it is merged.

Real changes are locked. Without options the program only makes practice
runs. To test the real path, use a virtual machine you can throw away
(`tools/vm-test/windows` builds one, see below) and start the program
there with:

```
LinuxDeploy.exe --unlock-disk-writes
```

Never use this switch on a computer whose data matters. The same switch is
needed to really remove what a real run changed; without it the manage
screen only simulates the removal.

## Tests

`tests/LinuxDeploy.Tests` is a console program without dependencies. Every
public static method without parameters in a class whose name ends in
`Tests` is a test. The window's tests are next to its code. `tools\build.ps1`
`-Test` runs both. The build puts the first next to the program:

```
bin\Debug\LinuxDeploy.Tests.exe            # all tests
bin\Debug\LinuxDeploy.Tests.exe Pipeline   # only tests whose name contains "Pipeline"
```

The exit code is the number of failed tests. Tests never write to a real
disk: they use a made-up disk layout, a made-up image and a web server on
this computer.

### On a real computer

[docs/HARDWARE-TEST.md](docs/HARDWARE-TEST.md) is the plan: seven rounds,
from a backup to a full installation and its removal. The virtual machine
comes first.

### In a virtual machine

`tools/vm-test` runs the Linux half of an installation in QEMU (with the
Windows Hypervisor Platform): the start from the staging partition, the
install script, the boot menu and the first start. It needs a build and
the image a practice run downloaded. Everything happens in a disk image
in a work folder (`%TEMP%\LinuxDeploy.vm` unless `-WorkDir` says
otherwise); the computer's own disk is not touched.

```
tools\vm-test\prepare.ps1 -Desktop none                              # kernel, staged files, empty disk
tools\vm-test\run.ps1 -Mode helper -Script prep.sh -Log prep.log     # lay out the disk like a Windows computer's
tools\vm-test\run.ps1 -Mode disk -Log install.log -NoReboot          # the firmware starts the installer; ends when it restarts
tools\vm-test\run.ps1 -Mode disk -Log boot.log -Qmp 4444             # first start of the installed system; keeps running
tools\vm-test\screen.ps1 -Name boot.png                              # picture of its screen
tools\vm-test\screen.ps1 -Command '{"execute":"quit"}'               # stop it
tools\vm-test\run.ps1 -Mode helper -Script inspect.sh -Log inspect.log   # what is on the disk now
```

`-Desktop` takes `none`, `plasma`, `gnome` or `hyprland`; `-Locale` and
`-Keyboard` choose the language and layout (`ja_JP` and `jp`, for
example). `prepare.ps1 -Programs firefox,codex` chooses programs, and `run.ps1 -Window`
opens the VM in a window to use it by hand. `run.ps1 -Audio` adds a sound card for the volume keys
(`keys.ps1 -Combo volumeup`). With a desktop,
log in on the login screen with `keys.ps1 -Text <password>`; a key chord
such as Super + Return is `keys.ps1 -Combo meta_l,ret`.

`prep.log` must end with `PREP-DONE` and no `PREP-FAILED`; `inspect.log`
lists the partitions, the firmware's boot entries, the install log and
errors of the last start. `-NoNet` on the install run exercises the
failure path.

`tools/vm-test/windows` covers what LinuxDeploy does from Windows. It
needs a Release build and a Windows 11 evaluation image from Microsoft's
Evaluation Center, saved as `win\win11-eval.iso` in the work folder (or
named with `-WindowsIso`). Windows is put on a 100 GB disk image, then
the stages of a real installation run inside it with the lock opened:

```
tools\vm-test\windows\windows.ps1 -Step install     # Windows, a real installation, Arch Linux; keeps running
tools\vm-test\windows\back.ps1                      # second console, at the Linux login prompt: back to Windows
```

`windows.ps1 -Step install -Phase window` leaves the installing to you:
the script in the guest only reports, and LinuxDeploy's own window is
used in the machine. Start it from the Run box (`keys.ps1 -Combo
meta_l,r`, then `-Text 'C:\ld\LinuxDeploy.exe --unlock-disk-writes'`),
look with `screen.ps1` and click with `click.ps1 -Port 4451 -X .. -Y ..`.
The prompt Windows shows before the elevated worker starts is on the
screen `screen.ps1` captures too, and `click.ps1` answers it.

`windows.ps1` returns when the script in the guest has removed Linux
again and reported `GUEST-DONE`. What it did is in `win-serial-<run>.log`
in the work folder: the partitions and boot entries before and after,
every stage, and the journal. The firmware's own lines at the top of each
log say which boot entry it started. `screen.ps1 -Port 4451` and
`keys.ps1 -Port 4451` look at and type into the running machine. The
account and password in `autounattend.xml` and `guest.ps1` exist only in
that machine.
