<p align="center">
  <img src="docs/assets/icon.png" width="96" alt="LinuxDeploy 아이콘: 펭귄">
</p>

<h1 align="center">LinuxDeploy</h1>

<p align="center">
  Windows를 쓰던 그대로, Windows 옆에 Linux를 설치해요.<br>
  USB도, 부트로더를 손으로 잡는 일도 필요 없어요.
</p>

<p align="center">
  <a href="README.md">English</a> | <b>한국어</b> | <a href="README.ja.md">日本語</a>
</p>

> [!WARNING]
> **미리보기 버전이에요.** 마법사, PC 점검, 소개 화면은 동작해요.
> 실제 설치는 아직 구현되지 않아서 디스크는 전혀 바뀌지 않아요.
> 정식 릴리스가 나오기 전에는 믿고 쓰지 마세요.

## 무엇을 하나요

- **USB가 필요 없어요.** 같은 디스크의 작은 파티션에 설치 프로그램을 넣고,
  한 번만 쓰는 부팅 항목으로 시작해요.
- **Windows는 그대로예요.** Windows 볼륨 크기만 줄여요. 지우거나 포맷하는
  건 없어요.
- **되돌릴 수 있어요.** 끝낸 작업을 하나하나 기록해 두기 때문에, 취소하거나
  실패하면 그 공간을 Windows에 돌려줘요.

첫 배포판은 Arch Linux예요. 배포판은 프로바이더로 추가하는 구조라서,
디스크·부팅 로직을 건드리지 않고 Debian 등을 이어서 넣을 수 있어요.

## 어떻게 동작하나요

실선 상자는 지금 구현된 것, 점선 상자는 예정된 것이에요.

```mermaid
%%{init: {"theme": "base", "themeVariables": {"fontFamily": "Segoe UI, sans-serif", "fontSize": "18px", "primaryColor": "#EAF2FB", "primaryBorderColor": "#0B5CAD", "primaryTextColor": "#1B1B1B", "lineColor": "#52607A", "edgeLabelBackground": "#FFFFFF", "clusterBkg": "#F4F7FB", "clusterBorder": "#A9D4FA"}}}%%
flowchart TB
    classDef done fill:#0B5CAD,stroke:#083F78,stroke-width:2px,color:#FFFFFF
    classDef planned fill:#FFFFFF,stroke:#0B5CAD,stroke-width:2px,color:#083F78,stroke-dasharray:6 4
    classDef safety fill:#FFE9CC,stroke:#C9801F,stroke-width:2px,color:#1B1B1B

    f1("`**1. PC 점검**
펌웨어, 디스크, 남은 공간`")
    f2("`**2. 몇 가지 질문에 답하기**
계정과 Linux에 줄 공간`")
    f3("`**3. 확인**
바뀌는 내용을 실행 전에 모두 보여 줘요`")
    f4("`**4. 준비**
다운로드, Windows 줄이기, 일회성 부팅 항목`")
    f5("`**5. 다시 시작**
설치 프로그램이 알아서 진행해요`")
    f6(["`**6. 켤 때 고르기**
Linux 또는 Windows`"])
    fail("`**문제가 생기면**
Windows가 전처럼 켜지고 공간도 돌려받아요`")

    f1 ==> f2 ==> f3 ==> f4 ==> f5 ==> f6
    f4 -. "취소 또는 실패" .-> fail
    f5 -.-> fail

    class f1,f2,f3 done
    class f4,f5,f6 planned
    class fail safety
```

## 진행 상황

| 영역 | 상태 |
| --- | --- |
| PC 점검: 펌웨어, 디스크 구성, 보안 부팅, BitLocker, 빠른 시작, 남은 공간, 전원 | 완료 |
| 소개 화면과 간단/자세히 모드 | 완료 |
| 영어·한국어·일본어 화면 | 완료 |
| 마법사: 배포판, 계정, 공간, 확인 | 완료(답만 모아요) |
| 이미지 다운로드와 SHA-256·PGP 검증 | 예정 |
| 무인 설치 설정(`archinstall`) | 예정 |
| 볼륨 축소, 파티션, 일회성 부팅 항목 | 예정 |
| 작업 기록과 되돌리기 | 예정 |
| 기기 프로파일(ASUS ROG Flow Z13부터) | 예정 |
| 다른 배포판(Debian부터) | 예정 |

## 아키텍처

프로그램은 바이너리 두 개로 이루어져요. 창, 마법사, 모든 문구는 .NET
Framework 애플리케이션에 있고, Win32를 직접 다뤄야 하는 부분은 작은 C
인터페이스 뒤의 네이티브 라이브러리에 있어요.

```mermaid
%%{init: {"theme": "base", "themeVariables": {"fontFamily": "Segoe UI, sans-serif", "fontSize": "18px", "primaryColor": "#EAF2FB", "primaryBorderColor": "#0B5CAD", "primaryTextColor": "#1B1B1B", "lineColor": "#52607A", "edgeLabelBackground": "#FFFFFF", "clusterBkg": "#F4F7FB", "clusterBorder": "#A9D4FA"}}}%%
flowchart TB
    classDef person fill:#1B1B1B,stroke:#1B1B1B,color:#FFFFFF
    classDef app fill:#0B5CAD,stroke:#083F78,stroke-width:2px,color:#FFFFFF
    classDef core fill:#5B4BC4,stroke:#3E3199,stroke-width:2px,color:#FFFFFF
    classDef os fill:#C9741A,stroke:#9A560E,stroke-width:2px,color:#FFFFFF
    classDef hw fill:#3A4350,stroke:#232A33,stroke-width:2px,color:#FFFFFF
    classDef planned fill:#FFFFFF,stroke:#0B5CAD,stroke-width:2px,color:#083F78,stroke-dasharray:6 4

    user(["`**사용자**`"])

    subgraph APP["LinuxDeploy.exe - WPF, .NET Framework 4.8"]
        ui("`**Wizard와 Views**
소개 화면과 설정 단계`")
        pre("`**Preflight**
점검 항목 판정: 통과, 주의, 막힘`")
        l10n("`**Localization**
영어, 한국어, 일본어`")
        next("`**예정**
다운로드, 무인 설치, 디스크 변경, 되돌리기`")
        interop("`**Interop**
NativeCore, 네이티브 코드로 가는 유일한 길`")
    end

    core("`**LinuxDeploy.Core.dll**
C++20. 사실만 읽고 판단은 안 해요`")
    win("`**Windows**
펌웨어, 레지스트리, BitLocker, 디스크, 전원`")
    pc[("`**이 PC**
UEFI 펌웨어와 디스크`")]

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
<summary>자세한 그래프</summary>

안전장치까지 포함한 전체 단계:

```mermaid
%%{init: {"theme": "base", "themeVariables": {"fontFamily": "Segoe UI, sans-serif", "primaryColor": "#EAF2FB", "primaryBorderColor": "#0B5CAD", "primaryTextColor": "#1B1B1B", "lineColor": "#6B7A90", "edgeLabelBackground": "#FFFFFF", "clusterBkg": "#F4F7FB", "clusterBorder": "#C9D6E6"}}}%%
flowchart TD
    classDef done fill:#D6E9FB,stroke:#0B5CAD,stroke-width:1.5px,color:#1B1B1B
    classDef planned fill:#FFFFFF,stroke:#8A93A0,color:#4A5360,stroke-dasharray:5 4
    classDef safety fill:#FFE9CC,stroke:#C9801F,color:#1B1B1B,stroke-dasharray:5 4

    subgraph WIN["Windows 안에서"]
        intro(["소개: 언어와 모드 선택"])
        check{"PC 점검"}
        answers("질문에 답하기: 계정, 공간, 옵션")
        review("바뀌는 내용 확인")
        image("설치 이미지 내려받고 검증")
        fast("빠른 시작 끄기")
        shrink("Windows 볼륨 줄이기")
        stage("파티션 만들고 설치 프로그램 복사")
        entry("한 번만 쓰는 부팅 항목 추가")
    end

    subgraph BOOT["다시 시작한 뒤"]
        installer("무인 설치 프로그램")
        menu(["부팅 메뉴: Linux 또는 Windows"])
    end

    subgraph SAFE["안전장치"]
        journal[("끝낸 작업 기록")]
        rollback("되돌리기: Windows에 공간 반환")
        windows("PC가 다시 Windows로 켜짐")
    end

    intro --> check
    check -- "막힘: 해결하고 다시 점검" --> check
    check -- "준비됨" --> answers
    answers --> review
    review -- "설치하기" --> image
    image --> fast
    fast --> shrink
    shrink --> stage
    stage --> entry
    entry -- "다시 시작" --> installer
    installer --> menu

    fast -.-> journal
    shrink -.-> journal
    stage -.-> journal
    entry -.-> journal
    journal -- "취소 또는 실패" --> rollback
    installer -- "시작 못 함 또는 실패" --> windows
    windows --> rollback

    class intro,check,answers,review done
    class image,fast,shrink,stage,entry,installer,menu planned
    class journal,rollback,windows safety
    style WIN fill:#F4F7FB,stroke:#C9D6E6
    style BOOT fill:#F3F0FF,stroke:#CFC8FF
    style SAFE fill:#FFF8EE,stroke:#F0C993
```

애플리케이션 내부:

```mermaid
%%{init: {"theme": "base", "themeVariables": {"fontFamily": "Segoe UI, sans-serif", "primaryColor": "#EAF2FB", "primaryBorderColor": "#0B5CAD", "primaryTextColor": "#1B1B1B", "lineColor": "#6B7A90", "edgeLabelBackground": "#FFFFFF", "clusterBkg": "#F4F7FB", "clusterBorder": "#C9D6E6"}}}%%
flowchart TB
    classDef entry fill:#0B5CAD,stroke:#083F78,color:#FFFFFF
    classDef ui fill:#D6E9FB,stroke:#0B5CAD,color:#1B1B1B
    classDef logic fill:#E6E1FF,stroke:#7A6BD1,color:#1B1B1B
    classDef text fill:#FFE9CC,stroke:#C9801F,color:#1B1B1B
    classDef native fill:#E3E7EC,stroke:#5C6B7E,color:#1B1B1B
    classDef planned fill:#FFFFFF,stroke:#8A93A0,color:#4A5360,stroke-dasharray:5 4

    cli(["App: 창 또는 명령줄"])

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

    subgraph NEXT["예정"]
        direction LR
        orchestrator("설치 진행 관리와 작업 기록") ~~~ providers("프로바이더: Arch, Debian") ~~~ payload("페이로드: 다운로드, SHA-256, PGP") ~~~ unattended("무인 설치 설정") ~~~ profiles("기기 프로파일")
    end

    subgraph INTEROP["Interop"]
        nativecore("NativeCore")
    end

    core(["LinuxDeploy.Core.dll"])

    cli --> WIZ
    cli -- "창 없이 보고서만" --> PRE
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

애플리케이션에서 하드웨어까지:

```mermaid
%%{init: {"theme": "base", "themeVariables": {"fontFamily": "Segoe UI, sans-serif", "primaryColor": "#EAF2FB", "primaryBorderColor": "#0B5CAD", "primaryTextColor": "#1B1B1B", "lineColor": "#6B7A90", "edgeLabelBackground": "#FFFFFF", "clusterBkg": "#F4F7FB", "clusterBorder": "#C9D6E6"}}}%%
flowchart LR
    classDef native fill:#E3E7EC,stroke:#5C6B7E,color:#1B1B1B
    classDef core fill:#E6E1FF,stroke:#7A6BD1,color:#1B1B1B
    classDef os fill:#D6E9FB,stroke:#0B5CAD,color:#1B1B1B
    classDef hw fill:#FFE9CC,stroke:#C9801F,color:#1B1B1B
    classDef planned fill:#FFFFFF,stroke:#8A93A0,color:#4A5360,stroke-dasharray:5 4

    interop(["Interop: NativeCore"])

    subgraph CORE["LinuxDeploy.Core.dll - C++20, C 인터페이스"]
        corebase("core: ld_core_version, ld_firmware_get_type")
        preflight("preflight: ld_preflight_run")
        volume("volume: 축소")
        partition("partition: 생성, 포맷")
        bootentry("bootentry: 일회성 항목")
    end

    subgraph OS["Windows"]
        fw("GetFirmwareType")
        reg("레지스트리: 보안 부팅, 빠른 시작")
        shell("셸 속성: BitLocker 상태")
        power("GetSystemPowerStatus")
        ioctl("디스크·볼륨 IOCTL")
        vds("볼륨·파티션 관리")
        nvram("UEFI 변수 접근")
    end

    subgraph HW["이 PC"]
        firmware[("UEFI 펌웨어")]
        disk[("디스크: 시작용 파티션, Windows, Linux")]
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

| 부분 | 맡은 일 |
| --- | --- |
| `Views` | 화면 하나씩. 각 단계는 `IWizardStep`을 구현해요. `Enter`에서 보여 주고, `Leave`에서 검증하고 답을 저장해요 |
| `Wizard` | `MainWindow`가 단계 사이를 옮겨 다니고, `WizardState`가 답을 들고 있고, `Motion`이 애니메이션을 맡아요 |
| `Localization` | `Localizer`가 실행 파일에 포함된 `key = text` 파일을 읽고, 언어가 바뀌면 모든 화면에 알려요 |
| `Preflight` | `PreflightEvaluator`가 날것의 사실을 통과·주의·막힘으로 바꾸고, 쉬운 설명과 해결 방법을 붙여요 |
| `Interop` | 네이티브 라이브러리를 부르는 곳은 `NativeCore` 하나뿐이에요 |
| `LinuxDeploy.Core` | 펌웨어, 레지스트리, 디스크, 전원 상태를 읽어요. 판단하지 않고, 문구도 보여 주지 않아요 |

### 한 단계가 실행될 때

PC 점검은 모든 계층을 거치는 단계예요.

```mermaid
sequenceDiagram
    actor User as 사용자
    participant Main as MainWindow
    participant Step as SystemCheckView
    participant Native as NativeCore
    participant Core as LinuxDeploy.Core.dll
    participant Win as Windows
    participant Eval as PreflightEvaluator
    participant Loc as Localizer

    User->>Main: 소개를 끝냄
    Main->>Step: Enter(state)
    Step->>Native: RunPreflight()
    Native->>Core: ld_preflight_run(report)
    Core->>Win: 펌웨어, 레지스트리, 디스크, 전원 조회
    Win-->>Core: 날것의 사실
    Core-->>Native: ld_preflight_report
    Native-->>Step: PreflightReport
    Step->>Eval: Evaluate(report)
    Eval->>Loc: 각 항목의 문구
    Eval-->>Step: 점검 결과: 통과, 주의, 막힘
    Step-->>Main: HeaderChanged

    User->>Main: 다음
    Main->>Step: Leave(state)
    alt 막힌 항목이 있음
        Step-->>Main: 보여 줄 메시지
    else 막힌 항목이 없음
        Step-->>Main: null
        Main->>Main: Show(다음 단계)
    end

    User->>Main: 다른 언어 선택
    Main->>Loc: Language 설정
    Loc-->>Main: LanguageChanged
    Main->>Step: Enter(state) 다시 호출, 문구를 새로 만듦
```

## 디스크 구성

```mermaid
%%{init: {"theme": "base", "themeVariables": {"fontFamily": "Segoe UI, sans-serif", "fontSize": "18px", "primaryColor": "#EAF2FB", "primaryBorderColor": "#0B5CAD", "primaryTextColor": "#1B1B1B", "lineColor": "#52607A", "edgeLabelBackground": "#FFFFFF", "clusterBkg": "#F4F7FB", "clusterBorder": "#A9D4FA"}}}%%
flowchart TB
    classDef small fill:#3A4350,stroke:#232A33,color:#FFFFFF
    classDef win fill:#0B5CAD,stroke:#083F78,stroke-width:2px,color:#FFFFFF
    classDef linux fill:#C9741A,stroke:#9A560E,stroke-width:2px,color:#FFFFFF

    subgraph BEFORE["설치 전"]
        direction LR
        b1("시작용 파티션") --- b2("`**Windows**`") --- b3("기타")
    end

    subgraph AFTER["설치 후"]
        direction LR
        a1("시작용 파티션") --- a2("`**Windows, 줄어듦**`") --- a4("`**Linux**`") --- a5("기타")
    end

    BEFORE ==> AFTER

    class b1,b3,a1,a5 small
    class b2,a2 win
    class a4 linux
    style BEFORE fill:#F4F7FB,stroke:#A9D4FA,stroke-width:2px
    style AFTER fill:#F4F7FB,stroke:#A9D4FA,stroke-width:2px
```

Linux 시작용 파티션은 기존 시작용 파티션(EFI 시스템 파티션)이 300 MiB보다
작을 때만 따로 만들어요. Windows가 설치된 채로 나온 PC는 대부분 여기에
해당해요.

## 필요한 것

| 조건 | 이유 |
| --- | --- |
| Windows 10(1903 이상) 또는 Windows 11, 64비트 | .NET Framework 4.8이 들어 있어서 따로 설치할 게 없어요 |
| UEFI 펌웨어와 GPT 디스크 | 일회성 부팅 항목은 UEFI 기능이에요 |
| 보안 부팅 꺼짐 | Arch 설치 이미지는 보안 부팅용으로 서명되어 있지 않아요 |
| Windows 볼륨에 51 GiB 여유 | 가장 작은 Linux 30 GiB, 시작용 파티션 1 GiB, Windows에 남길 20 GiB |
| 충전기 연결(권장) | 배터리로 쓰고 있으면 주의로 알려 주고, 30% 아래면 더 강하게 알려요 |

BitLocker와 빠른 시작은 설치를 막지 않아요. BitLocker는 복구 키를 저장해
두라고 안내하고, 빠른 시작은 알아서 꺼 드려요.

## 빌드

Visual Studio 2022 또는 Build Tools가 필요해요. *C++를 사용한 데스크톱
개발*과 *.NET 데스크톱 빌드 도구* 워크로드, 그리고 .NET Framework 4.8
타기팅 팩을 설치해 주세요.

```powershell
msbuild LinuxDeploy.sln /p:Configuration=Release /p:Platform=x64
```

결과물은 `bin\Release\LinuxDeploy.exe`이고, 같은 폴더에
`LinuxDeploy.Core.dll`이 함께 만들어져요.

## 실행

```powershell
bin\Release\LinuxDeploy.exe
```

| 옵션 | 동작 |
| --- | --- |
| `--lang en`, `--lang ko`, `--lang ja` | Windows 표시 언어 대신 이 언어를 써요 |
| `--preflight-report <file>` | 창을 띄우지 않고 PC 점검 결과를 텍스트 파일로 써요. 종료 코드 0은 준비됨, 1은 막힘이에요 |

## 저장소 구성

| 경로 | 내용 |
| --- | --- |
| `src/LinuxDeploy.Core` | 네이티브 라이브러리. 공개 헤더는 `include/linuxdeploy`에 있어요 |
| `src/LinuxDeploy.App/Views` | 마법사 화면과 소개 화면 |
| `src/LinuxDeploy.App/Wizard` | 단계 인터페이스, 공유 상태, 애니메이션 |
| `src/LinuxDeploy.App/Localization` | 언어 파일과 로더 |
| `src/LinuxDeploy.App/Preflight` | PC 점검을 판정하는 규칙 |
| `src/LinuxDeploy.App/Interop` | P/Invoke 선언 |
| `tools` | `make-icon.ps1`이 앱 아이콘을 그려요 |
| `docs` | [명세서](docs/SPEC.md)와 [아키텍처 노트](docs/ARCHITECTURE.md)(영어) |

## 로드맵

| 단계 | 범위 | 상태 |
| --- | --- | --- |
| 0 | 툴체인, 저장소, 빈 빌드 | 완료 |
| 1 | 읽기 전용 PC 점검 | 완료 |
| 1.5 | 마법사, 소개 화면, 3개 언어 | 완료 |
| 2 | 프로바이더 인터페이스, Arch 이미지 다운로드와 검증 | 다음 |
| 3 | 무인 설치 설정 | 예정 |
| 4 | 설치용 파티션과 일회성 부팅 항목, 드라이런 모드 | 예정 |
| 5 | 기기 프로파일 | 예정 |
| 6 | 되돌리기 | 예정 |
| 7 | CI 빌드와 릴리스 | 예정 |
| 8 | 다른 배포판 | 예정 |

## 기여

[CONTRIBUTING.md](CONTRIBUTING.md)를 봐 주세요(영어). 커밋은 Conventional
Commits를 따르고, 코드·주석·문서는 영어로 써요.

## 라이선스

[GPL-3.0](LICENSE)
