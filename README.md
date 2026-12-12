# LinuxDeploy

Install Linux from a running Windows system, without a USB drive and
without setting up the bootloader by hand.

Arch Linux is the first supported distribution. Distributions are plugged
in as providers, so Debian and others can follow without touching the
staging and boot logic.

> **Status: early development.** Nothing here touches your disk yet. Do not
> use it on a machine you care about until a release says otherwise.

## How it will work

1. **Preflight** – check firmware mode, Secure Boot, BitLocker, disk layout
   and free space, and refuse to continue if anything is unsafe.
2. **Payload** – download the distribution's official installer image and
   verify its checksum and PGP signature.
3. **Configure** – pick distribution, user, locale, desktop and disk size
   in the GUI; the choices become an unattended installer configuration
   (`archinstall` for Arch, preseed for Debian).
4. **Stage** – shrink the Windows volume, copy the installer to a small
   staging partition and register a one-shot UEFI boot entry.
5. **Install** – reboot; the installer runs unattended and sets up the
   bootloader for dual boot. If it fails, the machine boots back to Windows.
6. **Roll back** – remove the boot entry and partitions and give the space
   back to Windows.

Device profiles add hardware-specific setup on top, starting with the
ASUS ROG Flow Z13 (2025).

## Layout

| Path | Contents |
| --- | --- |
| `src/LinuxDeploy.Core` | Native C++ library: firmware, disk and boot-entry operations behind a C ABI |
| `src/LinuxDeploy.App` | WPF front end (.NET Framework 4.8) |
| `docs/` | Design notes |

## Building

Requirements: Visual Studio 2022 (or Build Tools) with the *Desktop
development with C++* and *.NET desktop build tools* workloads and the
.NET Framework 4.8 targeting pack.

```powershell
msbuild LinuxDeploy.sln /p:Configuration=Release /p:Platform=x64
```

The executable is written to `bin\Release\LinuxDeploy.exe`.

## Contributing

See [CONTRIBUTING.md](CONTRIBUTING.md).
