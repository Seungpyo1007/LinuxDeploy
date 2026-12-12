# Architecture

## Components

```
LinuxDeploy.exe (WPF, .NET Framework 4.8)
        |  P/Invoke, C ABI
LinuxDeploy.Core.dll (C++20, Win32)
```

- **LinuxDeploy.App** owns the user interface, downloads, configuration
  generation and orchestration.
- **LinuxDeploy.Core** owns everything that needs raw Win32 access: firmware
  queries, disk and partition operations, UEFI boot entries.

.NET Framework 4.8 ships with Windows 10 and 11, so the application runs
without installing a runtime.

## Distribution providers

Everything specific to one distribution lives behind a provider:

- where to download the installer image and how to verify it,
- which kernel, initrd and boot parameters start the installer,
- how GUI choices translate into an unattended configuration
  (`archinstall` JSON for Arch, preseed for Debian, ...).

Preflight, partition staging, boot-entry handling and rollback are
distribution-agnostic and must not reference a specific distribution.
Arch Linux is the first provider.

## ABI rules

- Exported functions use `__cdecl`, the `ld_` prefix and plain C types.
- Strings are UTF-16. Static strings are never freed by the caller.
- No C++ exception may cross the boundary.
- Every enum in `core.h` has a mirror in `Interop/NativeCore.cs`; keep the
  numeric values in sync.

## Roadmap

| Phase | Scope |
| --- | --- |
| 0 | Toolchain, repository, empty build |
| 1 | Read-only preflight checks |
| 2 | Provider interface, Arch image download and verification |
| 3 | Unattended install configuration (Arch) |
| 4 | Staging partition and one-shot boot entry, dry-run mode |
| 5 | Device profiles (ASUS ROG Flow Z13 first) |
| 6 | Rollback |
| 7 | CI builds and releases |
| 8 | Additional providers (Debian first) |
