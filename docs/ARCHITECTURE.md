# Architecture

Solid boxes and arrows in the graphs exist today. Dashed ones are planned.

## Components

The program is two binaries:

- **LinuxDeploy.exe** (WPF, .NET Framework 4.8) owns the user interface,
  all text, the rules that judge the system check and, later, downloads,
  configuration generation and orchestration.
- **LinuxDeploy.Core.dll** (C++20, Win32) owns everything that needs raw
  Win32 access: firmware queries, disk and partition operations, UEFI boot
  entries. It reports facts. It never decides and never shows text.

.NET Framework 4.8 ships with Windows 10 (1903 and later) and Windows 11,
so the application runs without installing a runtime.

### Inside the application

```mermaid
flowchart LR
    classDef planned stroke-dasharray: 5 5

    cli["App: window or command line"]

    subgraph WIZ["Wizard"]
        main["MainWindow"]
        state["WizardState"]
        motion["Motion"]
        device["DeviceInfo"]
    end

    subgraph UI["Views"]
        onboarding["OnboardingView"]
        steps["SystemCheck, Distribution, Setup, Disk, Review, Install"]
    end

    subgraph PRE["Preflight"]
        evaluator["PreflightEvaluator"]
        formatter["PreflightReportFormatter"]
    end

    subgraph L10N["Localization"]
        localizer["Localizer"]
        strings["en.txt, ko.txt, ja.txt"]
    end

    subgraph NEXT["Planned"]
        orchestrator["Install orchestrator and journal"]
        providers["Providers: Arch, Debian"]
        payload["Payload: download, SHA-256, PGP"]
        unattended["Unattended configuration"]
        profiles["Device profiles"]
    end

    interop["Interop: NativeCore"]

    cli --> main
    cli --> formatter
    main --> onboarding
    main --> steps
    main --> state
    onboarding --> motion
    onboarding --> localizer
    steps --> motion
    steps --> device
    steps --> evaluator
    steps --> localizer
    steps --> interop
    formatter --> evaluator
    evaluator --> localizer
    localizer --> strings

    steps -.-> orchestrator
    orchestrator -.-> providers
    orchestrator -.-> payload
    orchestrator -.-> unattended
    orchestrator -.-> profiles
    orchestrator -.-> interop

    class orchestrator,providers,payload,unattended,profiles planned
```

### From the application down to the hardware

```mermaid
flowchart LR
    classDef planned stroke-dasharray: 5 5

    interop["Interop: NativeCore"]

    subgraph CORE["LinuxDeploy.Core.dll - C++20, C interface"]
        corebase["core: ld_core_version, ld_firmware_get_type"]
        preflight["preflight: ld_preflight_run"]
        volume["volume: shrink"]
        partition["partition: create, format"]
        bootentry["bootentry: one-time entry"]
    end

    subgraph OS["Windows"]
        fw["GetFirmwareType"]
        reg["Registry: Secure Boot, Fast Startup"]
        shell["Shell property: BitLocker state"]
        power["GetSystemPowerStatus"]
        ioctl["Disk and volume IOCTLs"]
        vds["Volume and partition management"]
        nvram["UEFI variable access"]
    end

    subgraph HW["This PC"]
        firmware["UEFI firmware"]
        disk["Disk: startup partition, Windows, Linux"]
    end

    interop -- "P/Invoke" --> corebase
    interop -- "P/Invoke" --> preflight
    interop -.-> volume
    interop -.-> partition
    interop -.-> bootentry

    corebase --> fw
    preflight --> fw
    preflight --> reg
    preflight --> shell
    preflight --> power
    preflight --> ioctl
    volume -.-> vds
    partition -.-> vds
    bootentry -.-> nvram

    fw --> firmware
    nvram -.-> firmware
    ioctl --> disk
    vds -.-> disk

    class volume,partition,bootentry,vds,nvram planned
```

The preflight runs without administrator rights. That is why the BitLocker
state is read from the shell property
`System.Volume.BitLockerProtection` and not from the WMI provider, which
is administrator-only.

## Wizard

`MainWindow` hosts one step at a time. A step is a `UserControl` that
implements `IWizardStep`:

- `Enter(state)` shows the step and reads what earlier steps stored,
- `Leave(state)` validates, stores the answers in `WizardState` and returns
  `null`, or returns the message to show and keeps the user on the step,
- `HeaderChanged` tells the window that the title or the state of the Next
  button changed.

`WizardState.SimpleMode` decides which steps exist. Simple mode skips the
distribution step and hides the optional cards; advanced mode shows all six
steps. `OnboardingView` covers the window until the introduction is
finished and can be reopened with the "?" button.

```mermaid
sequenceDiagram
    actor User
    participant Main as MainWindow
    participant Step as SystemCheckView
    participant Native as NativeCore
    participant Core as LinuxDeploy.Core.dll
    participant Win as Windows
    participant Eval as PreflightEvaluator
    participant Loc as Localizer

    User->>Main: finish the introduction
    Main->>Step: Enter(state)
    Step->>Native: RunPreflight()
    Native->>Core: ld_preflight_run(report)
    Core->>Win: firmware, registry, disk and power queries
    Win-->>Core: raw facts
    Core-->>Native: ld_preflight_report
    Native-->>Step: PreflightReport
    Step->>Eval: Evaluate(report)
    Eval->>Loc: text for each check
    Eval-->>Step: checks: pass, warning or blocked
    Step-->>Main: HeaderChanged

    User->>Main: Next
    Main->>Step: Leave(state)
    alt a check is blocked
        Step-->>Main: message to show
    else nothing blocks
        Step-->>Main: null
        Main->>Main: Show(next step)
    end

    User->>Main: choose another language
    Main->>Loc: set Language
    Loc-->>Main: LanguageChanged
    Main->>Step: Enter(state) again, texts are rebuilt
```

## Localization

- Texts live in `Localization/Strings/<language>.txt` as `key = text`
  lines, embedded in the executable. `\n` is a line break and `{0}` a
  placeholder.
- XAML uses the `{l:T Key}` markup extension, which binds to
  `Localizer.Instance` and updates when the language changes. Code uses
  `L.T(key)` and `L.F(key, args)`.
- Fixed-list choices are stored as identifiers (`en_US`, `plasma`), never
  as the displayed text, so a language change cannot alter an answer.
- English is the fallback for a missing key. Every key must exist in all
  three files.
- The command-line report is English unless `--lang` is given, so reports
  attached to issues are readable by maintainers.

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
- Every enum in `core.h` and `preflight.h` has a mirror in
  `Interop/NativeCore.cs`; keep the numeric values in sync.

## Roadmap

| Phase | Scope | State |
| --- | --- | --- |
| 0 | Toolchain, repository, empty build | Done |
| 1 | Read-only preflight checks | Done |
| 1.5 | Wizard, introduction, three languages | Done |
| 2 | Provider interface, Arch image download and verification | Next |
| 3 | Unattended install configuration (Arch) | Planned |
| 4 | Staging partition and one-shot boot entry, dry-run mode | Planned |
| 5 | Device profiles (ASUS ROG Flow Z13 first) | Planned |
| 6 | Rollback | Planned |
| 7 | CI builds and releases | Planned |
| 8 | Additional providers (Debian first) | Planned |
