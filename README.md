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

```mermaid
%%{init: {"theme": "base", "themeVariables": {"fontFamily": "Segoe UI, sans-serif", "fontSize": "18px", "primaryColor": "#EAF2FB", "primaryBorderColor": "#0B5CAD", "primaryTextColor": "#1B1B1B", "lineColor": "#52607A", "edgeLabelBackground": "#FFFFFF", "clusterBkg": "#F4F7FB", "clusterBorder": "#A9D4FA"}}}%%
flowchart TB
    classDef done fill:#0B5CAD,stroke:#083F78,stroke-width:2px,color:#FFFFFF
    classDef planned fill:#FFFFFF,stroke:#0B5CAD,stroke-width:2px,color:#083F78,stroke-dasharray:6 4
    classDef safety fill:#FFE9CC,stroke:#C9801F,stroke-width:2px,color:#1B1B1B

    f1("`**1. Check this PC**
firmware, disk, free space`")
    f2("`**2. Answer a few questions**
account and space for Linux`")
    f3("`**3. Review**
every change, before anything happens`")
    f4("`**4. Prepare**
download, shrink Windows, one-time boot entry`")
    f5("`**5. Restart**
the installer runs by itself`")
    f6(["`**6. Choose at startup**
Linux or Windows`"])
    fail("`**If anything fails**
Windows starts as before and gets its space back`")

    f1 ==> f2 ==> f3 ==> f4 ==> f5 ==> f6
    f4 -. "cancel or failure" .-> fail
    f5 -.-> fail

    class f1,f2,f3 done
    class f4,f5,f6 planned
    class fail safety
```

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

```mermaid
%%{init: {"theme": "base", "themeVariables": {"fontFamily": "Segoe UI, sans-serif", "fontSize": "18px", "primaryColor": "#EAF2FB", "primaryBorderColor": "#0B5CAD", "primaryTextColor": "#1B1B1B", "lineColor": "#52607A", "edgeLabelBackground": "#FFFFFF", "clusterBkg": "#F4F7FB", "clusterBorder": "#A9D4FA"}}}%%
flowchart TB
    classDef person fill:#1B1B1B,stroke:#1B1B1B,color:#FFFFFF
    classDef app fill:#0B5CAD,stroke:#083F78,stroke-width:2px,color:#FFFFFF
    classDef core fill:#5B4BC4,stroke:#3E3199,stroke-width:2px,color:#FFFFFF
    classDef os fill:#C9741A,stroke:#9A560E,stroke-width:2px,color:#FFFFFF
    classDef hw fill:#3A4350,stroke:#232A33,stroke-width:2px,color:#FFFFFF
    classDef planned fill:#FFFFFF,stroke:#0B5CAD,stroke-width:2px,color:#083F78,stroke-dasharray:6 4

    user(["`**You**`"])

    subgraph APP["LinuxDeploy.exe - WPF, .NET Framework 4.8"]
        ui("`**Wizard and Views**
introduction and the setup steps`")
        pre("`**Preflight**
judges each check: pass, warning, blocked`")
        l10n("`**Localization**
English, Korean, Japanese`")
        next("`**Planned**
download, unattended setup, disk changes, rollback`")
        interop("`**Interop**
NativeCore, the only way into native code`")
    end

    core("`**LinuxDeploy.Core.dll**
C++20. Reads facts, never decides`")
    win("`**Windows**
firmware, registry, BitLocker, disk, power`")
    pc[("`**This PC**
UEFI firmware and the disk`")]

    user ==> ui
    ui ==> pre
    ui --> l10n
    ui -.-> next
    pre ==> interop
    next -.-> interop
    interop == "P/Invoke" ==> core
    core ==> win
    win ==> pc

    class user person
    class ui,pre,l10n,interop app
    class next planned
    class core core
    class win os
    class pc hw
    style APP fill:#EAF2FB,stroke:#0B5CAD,stroke-width:2px
```

<details>
<summary>Detailed graphs</summary>

Every step, with the safety net:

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

Inside the application:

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

From the application down to the hardware:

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

</details>

| Part | Owns |
| --- | --- |
| `Views` | One screen each. A step implements `IWizardStep`: `Enter` shows it, `Leave` validates and stores its answers |
| `Wizard` | `MainWindow` moves between steps, `WizardState` holds the answers, `Motion` holds the animations |
| `Localization` | `Localizer` reads `key = text` files embedded in the executable and tells every screen when the language changes |
| `Preflight` | `PreflightEvaluator` turns raw facts into pass, warning or blocked, with a plain explanation and steps to fix |
| `Interop` | `NativeCore` is the only place that calls the native library |
| `LinuxDeploy.Core` | Reads firmware, registry, disk and power state. It never decides anything and never shows text |

### One step at run time

The system check is the step that touches every layer.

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

## Disk layout

```mermaid
%%{init: {"theme": "base", "themeVariables": {"fontFamily": "Segoe UI, sans-serif", "fontSize": "18px", "primaryColor": "#EAF2FB", "primaryBorderColor": "#0B5CAD", "primaryTextColor": "#1B1B1B", "lineColor": "#52607A", "edgeLabelBackground": "#FFFFFF", "clusterBkg": "#F4F7FB", "clusterBorder": "#A9D4FA"}}}%%
flowchart TB
    classDef small fill:#3A4350,stroke:#232A33,color:#FFFFFF
    classDef win fill:#0B5CAD,stroke:#083F78,stroke-width:2px,color:#FFFFFF
    classDef linux fill:#C9741A,stroke:#9A560E,stroke-width:2px,color:#FFFFFF

    subgraph BEFORE["Before"]
        direction LR
        b1("Startup partition") --- b2("`**Windows**`") --- b3("Other")
    end

    subgraph AFTER["After"]
        direction LR
        a1("Startup partition") --- a2("`**Windows, smaller**`") --- a4("`**Linux**`") --- a5("Other")
    end

    BEFORE ==> AFTER

    class b1,b3,a1,a5 small
    class b2,a2 win
    class a4 linux
    style BEFORE fill:#F4F7FB,stroke:#A9D4FA,stroke-width:2px
    style AFTER fill:#F4F7FB,stroke:#A9D4FA,stroke-width:2px
```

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
| `tools` | `make-icon.ps1` draws the application icon |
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
