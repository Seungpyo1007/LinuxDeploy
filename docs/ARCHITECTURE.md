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

<picture>
  <source media="(prefers-color-scheme: dark)" srcset="assets/architecture.en.dark.svg">
  <img src="assets/architecture.en.light.svg" alt="Architecture: the application calls the native library, which reads Windows and the hardware" width="100%">
</picture>

### Inside the application

```mermaid
%%{init: {"theme": "base", "themeVariables": {"fontFamily": "Segoe UI, sans-serif", "primaryColor": "#EAF2FB", "primaryBorderColor": "#0B5CAD", "primaryTextColor": "#1B1B1B", "lineColor": "#6B7A90", "edgeLabelBackground": "#FFFFFF", "clusterBkg": "#F4F7FB", "clusterBorder": "#C9D6E6"}}}%%
flowchart TB
    classDef entry fill:#0B5CAD,stroke:#083F78,color:#FFFFFF
    classDef ui fill:#D6E9FB,stroke:#0B5CAD,color:#1B1B1B
    classDef logic fill:#E6E1FF,stroke:#7A6BD1,color:#1B1B1B
    classDef text fill:#FFE9CC,stroke:#C9801F,color:#1B1B1B
    classDef native fill:#E3E7EC,stroke:#5C6B7E,color:#1B1B1B
    classDef planned fill:#FFFFFF,stroke:#8A93A0,color:#4A5360,stroke-dasharray:5 4

    cli(["App: window or command line"])

    subgraph WIZ["Wizard"]
        direction LR
        main("MainWindow") ~~~ state("WizardState") ~~~ motion("Motion") ~~~ device("DeviceInfo")
    end

    subgraph UI["Views"]
        direction LR
        onboarding("OnboardingView") ~~~ syscheck("SystemCheckView") ~~~ steps("Distribution, Setup, Disk, Review, Install")
    end

    subgraph PRE["Preflight"]
        direction LR
        evaluator("PreflightEvaluator") ~~~ formatter("PreflightReportFormatter")
    end

    subgraph L10N["Localization"]
        direction LR
        localizer("Localizer") ~~~ strings("en.txt, ko.txt, ja.txt")
    end

    subgraph NEXT["Planned"]
        direction LR
        orchestrator("Install orchestrator and journal") ~~~ providers("Providers: Arch, Debian") ~~~ payload("Payload: download, SHA-256, PGP") ~~~ unattended("Unattended configuration") ~~~ profiles("Device profiles")
    end

    subgraph INTEROP["Interop"]
        nativecore("NativeCore")
    end

    core(["LinuxDeploy.Core.dll"])

    cli --> WIZ
    cli -- "report without a window" --> PRE
    WIZ --> UI
    UI --> PRE
    UI --> L10N
    PRE --> L10N
    UI --> INTEROP
    UI -.-> NEXT
    NEXT -.-> INTEROP
    INTEROP -- "P/Invoke" --> core

    class cli entry
    class main,state,motion,device,onboarding,syscheck,steps ui
    class evaluator,formatter logic
    class localizer,strings text
    class nativecore,core native
    class orchestrator,providers,payload,unattended,profiles planned
    style WIZ fill:#F4F7FB,stroke:#A9D4FA
    style UI fill:#F4F7FB,stroke:#A9D4FA
    style PRE fill:#F6F4FF,stroke:#CFC8FF
    style L10N fill:#FFF8EE,stroke:#F0C993
    style INTEROP fill:#F2F4F7,stroke:#B8C2CF
    style NEXT fill:#FFFFFF,stroke:#8A93A0,stroke-dasharray:5 4
```

### From the application down to the hardware

```mermaid
%%{init: {"theme": "base", "themeVariables": {"fontFamily": "Segoe UI, sans-serif", "primaryColor": "#EAF2FB", "primaryBorderColor": "#0B5CAD", "primaryTextColor": "#1B1B1B", "lineColor": "#6B7A90", "edgeLabelBackground": "#FFFFFF", "clusterBkg": "#F4F7FB", "clusterBorder": "#C9D6E6"}}}%%
flowchart LR
    classDef native fill:#E3E7EC,stroke:#5C6B7E,color:#1B1B1B
    classDef core fill:#E6E1FF,stroke:#7A6BD1,color:#1B1B1B
    classDef os fill:#D6E9FB,stroke:#0B5CAD,color:#1B1B1B
    classDef hw fill:#FFE9CC,stroke:#C9801F,color:#1B1B1B
    classDef planned fill:#FFFFFF,stroke:#8A93A0,color:#4A5360,stroke-dasharray:5 4

    interop(["Interop: NativeCore"])

    subgraph CORE["LinuxDeploy.Core.dll - C++20, C interface"]
        corebase("core: ld_core_version, ld_firmware_get_type")
        preflight("preflight: ld_preflight_run")
        volume("volume: shrink")
        partition("partition: create, format")
        bootentry("bootentry: one-time entry")
    end

    subgraph OS["Windows"]
        fw("GetFirmwareType")
        reg("Registry: Secure Boot, Fast Startup")
        shell("Shell property: BitLocker state")
        power("GetSystemPowerStatus")
        ioctl("Disk and volume IOCTLs")
        vds("Volume and partition management")
        nvram("UEFI variable access")
    end

    subgraph HW["This PC"]
        firmware[("UEFI firmware")]
        disk[("Disk: startup partition, Windows, Linux")]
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

    class interop native
    class corebase,preflight core
    class fw,reg,shell,power,ioctl os
    class firmware,disk hw
    class volume,partition,bootentry,vds,nvram planned
    style CORE fill:#F6F4FF,stroke:#CFC8FF
    style OS fill:#F4F7FB,stroke:#A9D4FA
    style HW fill:#FFF8EE,stroke:#F0C993
```

The preflight runs without administrator rights. That is why the BitLocker
state is read from the shell property
`System.Volume.BitLockerProtection` and not from the WMI provider, which
is administrator-only.

## Install flow

Every step, with the safety net. Changing steps write to a journal, and a
cancelled or failed installation is rolled back from it.

```mermaid
%%{init: {"theme": "base", "themeVariables": {"fontFamily": "Segoe UI, sans-serif", "primaryColor": "#EAF2FB", "primaryBorderColor": "#0B5CAD", "primaryTextColor": "#1B1B1B", "lineColor": "#6B7A90", "edgeLabelBackground": "#FFFFFF", "clusterBkg": "#F4F7FB", "clusterBorder": "#C9D6E6"}}}%%
flowchart TD
    classDef done fill:#D6E9FB,stroke:#0B5CAD,stroke-width:1.5px,color:#1B1B1B
    classDef planned fill:#FFFFFF,stroke:#8A93A0,color:#4A5360,stroke-dasharray:5 4
    classDef safety fill:#FFE9CC,stroke:#C9801F,color:#1B1B1B,stroke-dasharray:5 4

    subgraph WIN["In Windows"]
        intro(["Introduction: language and mode"])
        check{"System check"}
        answers("Your answers: account, space, options")
        review("Review every change")
        image("Download and verify the image")
        fast("Turn off Fast Startup")
        shrink("Shrink the Windows volume")
        stage("Create partitions, copy the installer")
        entry("Add a one-time boot entry")
    end

    subgraph BOOT["After restart"]
        installer("Unattended installer")
        menu(["Boot menu: Linux or Windows"])
    end

    subgraph SAFE["Safety net"]
        journal[("Journal of finished changes")]
        rollback("Roll back: Windows gets its space back")
        windows("PC starts Windows again")
    end

    intro --> check
    check -- "blocked: fix it, check again" --> check
    check -- "ready" --> answers
    answers --> review
    review -- "Install" --> image
    image --> fast
    fast --> shrink
    shrink --> stage
    stage --> entry
    entry -- "restart" --> installer
    installer --> menu

    fast -.-> journal
    shrink -.-> journal
    stage -.-> journal
    entry -.-> journal
    journal -- "cancel or failure" --> rollback
    installer -- "cannot start or fails" --> windows
    windows --> rollback

    class intro,check,answers,review done
    class image,fast,shrink,stage,entry,installer,menu planned
    class journal,rollback,windows safety
    style WIN fill:#F4F7FB,stroke:#C9D6E6
    style BOOT fill:#F3F0FF,stroke:#CFC8FF
    style SAFE fill:#FFF8EE,stroke:#F0C993
```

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
