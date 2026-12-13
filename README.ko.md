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

<p align="center">
  <a href="https://github.com/Seungpyo1007/LinuxDeploy/actions/workflows/build.yml"><img src="https://github.com/Seungpyo1007/LinuxDeploy/actions/workflows/build.yml/badge.svg?branch=develop" alt="Build"></a>
  <a href="https://github.com/Seungpyo1007/LinuxDeploy/releases"><img src="https://img.shields.io/github/v/release/Seungpyo1007/LinuxDeploy?include_prereleases&amp;label=release" alt="Release"></a>
  <a href="LICENSE"><img src="https://img.shields.io/github/license/Seungpyo1007/LinuxDeploy" alt="License: GPL-3.0"></a>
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

<picture>
  <source media="(prefers-color-scheme: dark)" srcset="docs/assets/flow.ko.dark.svg">
  <img src="docs/assets/flow.ko.light.svg" alt="PC 점검부터 켤 때 Linux 또는 Windows를 고르기까지 여섯 단계" width="100%">
</picture>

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

<picture>
  <source media="(prefers-color-scheme: dark)" srcset="docs/assets/architecture.ko.dark.svg">
  <img src="docs/assets/architecture.ko.light.svg" alt="아키텍처: 애플리케이션이 네이티브 라이브러리를 부르고, 라이브러리가 Windows와 하드웨어를 읽어요" width="100%">
</picture>

모든 단계와 구성 요소를 담은 자세한 그래프는
[docs/ARCHITECTURE.md](docs/ARCHITECTURE.md)에 있어요(영어).

| 부분 | 맡은 일 |
| --- | --- |
| `Views` | 화면 하나씩. 각 단계는 `IWizardStep`을 구현해요. `Enter`에서 보여 주고, `Leave`에서 검증하고 답을 저장해요 |
| `Wizard` | `MainWindow`가 단계 사이를 옮겨 다니고, `WizardState`가 답을 들고 있고, `Motion`이 애니메이션을 맡아요 |
| `Localization` | `Localizer`가 실행 파일에 포함된 `key = text` 파일을 읽고, 언어가 바뀌면 모든 화면에 알려요 |
| `Preflight` | `PreflightEvaluator`가 날것의 사실을 통과·주의·막힘으로 바꾸고, 쉬운 설명과 해결 방법을 붙여요 |
| `Interop` | 네이티브 라이브러리를 부르는 곳은 `NativeCore` 하나뿐이에요 |
| `LinuxDeploy.Core` | 펌웨어, 레지스트리, 디스크, 전원 상태를 읽어요. 판단하지 않고, 문구도 보여 주지 않아요 |

## 디스크 구성

<picture>
  <source media="(prefers-color-scheme: dark)" srcset="docs/assets/disk.ko.dark.svg">
  <img src="docs/assets/disk.ko.light.svg" alt="설치 전후의 디스크: Windows가 줄어들고 Linux가 추가돼요" width="100%">
</picture>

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
| `tools` | `make-icon.ps1`이 앱 아이콘을, `make-diagrams.ps1`이 이 페이지의 그림을 그려요 |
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
