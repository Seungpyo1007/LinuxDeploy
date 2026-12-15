# Architecture

Solid boxes and arrows in the graphs work today. Dashed ones are written
but have not been run against a real disk or firmware yet; until they have
been, the program only makes practice runs (see "The lock").

## Components

The program is two binaries, and a third that it carries inside it:

- **LinuxDeploy.exe** (WPF, .NET Framework 4.8) owns the user interface,
  all text, the rules that judge the system check, the download, the
  install stages, the journal and rollback. Partitions are changed through
  the Windows Storage Management classes (WMI).
- **LinuxDeploy.Core.dll** (C++20, Win32) owns what needs raw Win32
  access: the queries behind the system check and UEFI boot entries. It
  reports facts and carries out single operations. It never decides and
  never shows text.
- **LinuxDeploy.Boot.efi** (C++20, no runtime library) is the boot menu of
  the installed computer. It is a UEFI program, embedded in
  LinuxDeploy.exe and copied to the Linux boot partition by the installer
  (see "The boot menu").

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

    subgraph NEXT["Install"]
        direction LR
        orchestrator("Install: plan, stages, journal, rollback, worker") ~~~ providers("Providers: Arch") ~~~ payload("Payload: download, SHA-256, image reader") ~~~ platform("Platform: disk, firmware, settings") ~~~ profiles("Profiles")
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
    cli -- "elevated worker" --> NEXT
    UI --> NEXT
    NEXT --> L10N
    NEXT -.-> INTEROP
    INTEROP -- "P/Invoke" --> core

    class cli entry
    class main,state,motion,device,onboarding,syscheck,steps ui
    class evaluator,formatter logic
    class localizer,strings text
    class nativecore,core native
    class providers,payload logic
    class orchestrator,platform,profiles planned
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
        bootentry("firmware: ld_boot_entry_create, ld_boot_next_set, ...")
    end

    storage(["Platform: StorageService"])

    subgraph OS["Windows"]
        fw("GetFirmwareType")
        reg("Registry: Secure Boot, Fast Startup")
        shell("Shell property: BitLocker state")
        power("GetSystemPowerStatus")
        ioctl("Disk and volume IOCTLs")
        vds("Storage Management classes (WMI)")
        nvram("UEFI variable access")
    end

    subgraph HW["This PC"]
        firmware[("UEFI firmware")]
        disk[("Disk: startup partition, Windows, Linux")]
    end

    interop -- "P/Invoke" --> corebase
    interop -- "P/Invoke" --> preflight
    interop -.-> bootentry
    storage -.-> vds

    corebase --> fw
    preflight --> fw
    preflight --> reg
    preflight --> shell
    preflight --> power
    preflight --> ioctl
    bootentry -.-> nvram

    fw --> firmware
    nvram -.-> firmware
    ioctl --> disk
    vds -.-> disk

    class interop,storage native
    class corebase,preflight core
    class fw,reg,shell,power,ioctl os
    class firmware,disk hw
    class bootentry,vds,nvram planned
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
cancelled or failed installation is rolled back from it. The download and
the verification work today; the dashed steps are written and locked.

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
        stage("Create three partitions, copy the installer")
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

    class intro,check,answers,review,image done
    class fast,shrink,stage,entry,installer,menu planned
    class journal,rollback,windows safety
    style WIN fill:#F4F7FB,stroke:#C9D6E6
    style BOOT fill:#F3F0FF,stroke:#CFC8FF
    style SAFE fill:#FFF8EE,stroke:#F0C993
```

## Installing

### Disk layout

Windows shrinks by the chosen Linux size plus 1 GiB. Three partitions are
created in the freed space, from Windows:

| Partition | Size | Made by Windows as | Purpose |
| --- | --- | --- | --- |
| Linux boot | 1 GiB | EFI system type, unformatted | GRUB, kernels, the result file. Formatted by the installer |
| Linux root | Linux size minus 2 GiB | Linux type, unformatted | `/`. Formatted by the installer |
| Staging | 2 GiB, at the end | Basic data, FAT32, no drive letter | Installer image contents, the install script, its settings |

The existing EFI system partition is never written to. Windows cannot
choose a partition's identifier, so the identifiers are read back after
creation and passed to the installer, which formats only partitions it
finds under those identifiers with the expected size and type. On its
first start the installed system deletes the staging partition and grows
the root partition into it.

### Boot

- **Into the installer.** The native library writes a UEFI load option for
  `\EFI\BOOT\BOOTx64.EFI` on the staging partition and selects it with
  `BootNext`. The boot order is not changed, so anything that goes wrong
  before the installer finishes ends in Windows.
- **The installer.** The image's own systemd-boot and loader entries are
  copied; the entries get `script=` pointing at `linuxdeploy/install.sh`
  on the staging partition, and the menu timeout is set to zero. Files are
  read straight out of the image with a small ISO 9660 (Joliet) reader, so
  nothing is mounted.
- **The installed system.** Two firmware entries on the Linux boot
  partition: the boot menu, and behind it GRUB with an entry that
  chain-loads the Windows boot manager. Registering them is the script's
  last step.

### The boot menu

`src/LinuxDeploy.Boot` is started by the firmware and lives in
`\EFI\LinuxDeploy` on the Linux boot partition, with two files next to it:

| File | Written by | Contents |
| --- | --- | --- |
| `menu.bin` | The application, on Windows | The pictures and texts, already drawn. The firmware has no fonts, and Windows has them for every language |
| `menu.conf` | `install.sh` | The countdown, the identifier of the partition Windows starts from, the kernel and its parameters, the boot loader to fall back to |

It appears without a flicker because it keeps the screen mode the firmware
chose, reads what is on the screen and dims that to black before it draws,
and copies only finished pictures to the screen. Pictures are stored four
times as large as a screen 800 dots high needs and are averaged down to
the size at hand.

Linux is started by loading the kernel as a UEFI program, with the
parameters `grub-mkconfig` found; Windows by loading its own boot manager
from its own partition, which is only read. The menu writes nothing
anywhere, not even a setting.

Three things can go wrong, and each ends in GRUB: a missing or damaged
file or a screen the menu cannot use (it starts GRUB itself), a system
that does not start (the same), and a missing or damaged menu program
(the firmware goes on to its second entry). Esc opens GRUB on purpose, for
its repair entries. Changing `/etc/default/grub` later does not change
`menu.conf`.

### Programs

`Programs/ProgramCatalog.cs` reads the list of programs, the built-in one
and any file the user adds, and checks every value. What was chosen reaches
the installer as package names, addresses of install scripts and the name
of the default browser; the provider checks them once more, because the
settings file is read by a shell running as root. The script installs them
after the system, and one that fails is left out. Claude Code is not in
Arch Linux's repositories, so Anthropic's own installer runs as the new
user.

### Processes
The window never runs elevated. For a real run it starts
`LinuxDeploy.exe --apply <pipe>` with the `runas` verb. The plan,
including the password hash, travels over a named pipe and is not written
to disk by the window; progress and Cancel use the same pipe. A practice
run stays inside the window's process.

Stages implement `IInstallStage`; `InstallRunner` runs them in order and,
when one fails or the user cancels, runs `Rollback` if the journal has an
entry. Stages see the computer only through `IStorageService`,
`IFirmwareService` and `ISystemSettings`. Each has a real implementation
and a practice one that reads the real state, changes a copy in memory
and logs what it would have done.

### The lock

`Safety` decides whether changes are real. Until every write has been
exercised in a virtual machine (SAF-2), they are real only when the
program is started with `--unlock-disk-writes`. Without it, pressing
Install makes a practice run and the screen says so.

### Files

Everything is under `%ProgramData%\LinuxDeploy`:

| Path | Contents |
| --- | --- |
| `cache\` | Downloaded images; an unfinished download is kept as `.part` and continued |
| `logs\` | One log per run, without passwords, hashes or network keys |
| `journal.json` | Changes of a real run. While it has entries, the program opens on the manage view |
| `dry-run\` | Journal and staged files of the last practice run |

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
- how GUI choices translate into an unattended installation. For Arch
  this is a shell script built on `pacstrap`, shipped inside the
  executable, plus a settings file of single-quoted shell assignments.

Preflight, partition staging, boot-entry handling and rollback are
distribution-agnostic and must not reference a specific distribution.
Arch Linux is the first provider.

## ABI rules

- Exported functions use `__cdecl`, the `ld_` prefix and plain C types.
- Strings are UTF-16. Static strings are never freed by the caller.
- No C++ exception may cross the boundary.
- Every enum and struct in `core.h`, `preflight.h` and `firmware.h` has a
  mirror in `Interop/NativeCore.cs`; keep the values and layouts in sync.

## Roadmap

| Phase | Scope | State |
| --- | --- | --- |
| 0 | Toolchain, repository, empty build | Done |
| 1 | Read-only preflight checks | Done |
| 1.5 | Wizard, introduction, three languages | Done |
| 2 | Provider interface, Arch image download and verification | Done |
| 3 | Unattended install script (Arch) | Written |
| 4 | Partitions and one-shot boot entry, dry-run mode | Written; dry run done |
| 5 | Device profiles (ASUS ROG Flow Z13 first) | Written |
| 6 | Rollback | Written |
| 7 | CI builds and releases | Done |
| 8 | Every write exercised in a virtual machine, then the lock is removed | Next |
| 9 | PGP verification, root encryption, BitLocker suspend | Planned |
| 10 | Additional providers (Debian first) | Planned |
