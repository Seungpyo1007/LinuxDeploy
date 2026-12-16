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
> **미리보기 버전이에요. 실제 설치는 잠겨 있어요.** 가상 머신에서
> 시험했고, 실제 PC는 한 대에 설치해 봤어요. 더 많은 PC에서 확인할 때까지
> 설치하기를 누르면
> **연습 실행**이 시작돼요. 이미지를 내려받아 검증하고 설치 프로그램에 필요한
> 파일을 모두 만들지만, 바뀔 내용은 기록에만 적어요. 디스크는 전혀 바뀌지
> 않아요.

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

실선 단계는 지금 동작해요. 점선 단계는 만들어졌지만 아직 실제 디스크에서 돌려 보지 않았어요.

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
| 마법사: 배포판, 계정, 공간, 확인, Wi-Fi 넘겨주기, 계획 저장 | 완료 |
| 이미지 다운로드(이어받기, 다른 서버로 전환)와 SHA-256 검증 | 완료 |
| 연습 실행: 모든 단계를 진행하고, 바뀔 내용은 기록만 해요 | 완료 |
| 볼륨 축소, 파티션, 설치 파일 복사, 일회성 부팅 항목 | Windows 11 가상 머신에서 실제로 실행함, 아직 잠겨 있음 |
| 무인 설치 스크립트(`pacstrap`), Linux·Windows 부팅 메뉴 | 가상 머신과 ASUS ROG Flow Z13 (2025)에서 실행함 |
| 작업 기록, 되돌리기, "Linux 제거" | Windows 11 가상 머신에서 실제로 실행함, 아직 잠겨 있음 |
| 기기 프로파일(ASUS ROG Flow Z13부터) | 가상 머신에서 패키지 설치까지 확인, 실제 기기에서는 아직 |
| [하드웨어 검사](docs/HARDWARE.md): Linux에서 될 부품 알려 주기, 맞는 드라이버 설치 | 가상 머신에서 실행함, 실제 NVIDIA 카드에서는 아직 |
| 함께 설치할 프로그램 고르기: 브라우저, AI 코딩 도구, 편집기, 직접 만든 목록 | 가상 머신에서 설치까지 확인, 실제 기기에서는 아직 |
| 이미지 PGP 서명 검증 | 예정 |
| Linux 파티션 암호화, BitLocker가 켜진 PC에 설치 | 예정 |
| 다른 배포판(Debian부터) | 예정 |

## 아키텍처

프로그램은 두 부분으로 나뉘어요. `LinuxDeploy.exe`는 화면이에요. Rust로
만들었고, Windows 11이 직접 쓰는 화면 부품인 WinUI 3를 써요. 보여 주기만
하고, PC에 관한 판단과 작업은 모두 창이 없는 .NET Framework 프로그램인
`LinuxDeploy.Engine.exe`가 맡아요. C++로만 할 수 있는 일은 작은 네이티브
라이브러리에 있어요.

<picture>
  <source media="(prefers-color-scheme: dark)" srcset="docs/assets/architecture.ko.dark.svg">
  <img src="docs/assets/architecture.ko.light.svg" alt="아키텍처: 애플리케이션이 네이티브 라이브러리를 부르고, 라이브러리가 Windows와 하드웨어를 읽어요" width="100%">
</picture>

모든 단계와 구성 요소를 담은 자세한 그래프는
[docs/ARCHITECTURE.md](docs/ARCHITECTURE.md)에 있어요(영어).

| 부분 | 맡은 일 |
| --- | --- |
| `LinuxDeploy.Ui` | 화면: 각 페이지와 문구, 페이지 사이의 이동. 디스크에 대해서는 아무것도 몰라요 |
| `Serve` | `Session`이 화면의 요청에 JSON 한 줄씩 답해요. 들어오는 길은 여기 하나뿐이에요 |
| `Localization` | `Localizer`가 `key = text` 파일을 읽어요. 화면과 엔진이 같은 파일을 써요 |
| `Preflight` | `PreflightEvaluator`가 날것의 사실을 통과·주의·막힘으로 바꾸고, 쉬운 설명과 해결 방법을 붙여요 |
| `Install` | 계획, 계획을 실행하는 단계들, 끝낸 변경의 기록, 되돌리기, 실제 변경을 맡는 관리자 권한 작업자 |
| `Providers` | 배포판 하나에 대한 모든 것: 이미지가 어디 있는지, 질문 없이 설치하는 스크립트 |
| `Payload` | 이어받기가 되는 다운로드, SHA-256, 이미지 안의 파일을 바로 읽기 |
| `Platform` | 디스크, 펌웨어, Windows 설정을 인터페이스 뒤에 두고, 각각 기록만 하는 연습용 구현이 있어요 |
| `Profiles` | 기기별 추가 설정을 담은 데이터 파일 |
| `Interop` | 네이티브 라이브러리를 부르는 곳은 `NativeCore` 하나뿐이에요 |
| `LinuxDeploy.Core` | 펌웨어, 레지스트리, 디스크, 전원 상태를 읽고 UEFI 부팅 항목을 써요. 판단하지 않고, 문구도 보여 주지 않아요 |
| `LinuxDeploy.Boot` | 설치한 PC의 부팅 메뉴. 엔진 안에 들어 있는 UEFI 프로그램이에요. Linux나 Windows를 시작할 뿐, 아무것도 쓰지 않아요 |

## 디스크 구성

<picture>
  <source media="(prefers-color-scheme: dark)" srcset="docs/assets/disk.ko.dark.svg">
  <img src="docs/assets/disk.ko.light.svg" alt="설치 전후의 디스크: Windows가 줄어들고 Linux가 추가돼요" width="100%">
</picture>

Linux는 항상 1 GiB짜리 시작용 파티션을 따로 가져요. 그래서 Windows 시작용
파티션(EFI 시스템 파티션)에는 아무것도 쓰지 않아요. 설치하는 동안에는 맨
끝의 2 GiB 파티션에 설치 프로그램이 들어가고, 설치가 끝나면 이 파티션은
지워져서 Linux 공간이 돼요.

## 필요한 것

| 조건 | 이유 |
| --- | --- |
| Windows 10(1903 이상) 또는 Windows 11, 64비트 | .NET Framework 4.8이 들어 있고 WinUI는 함께 들어가서, 따로 설치할 게 없어요 |
| UEFI 펌웨어와 GPT 디스크 | 일회성 부팅 항목은 UEFI 기능이에요 |
| 보안 부팅 꺼짐 | Arch 설치 이미지는 보안 부팅용으로 서명되어 있지 않아요 |
| Windows 볼륨에 51 GiB 여유 | 가장 작은 Linux 30 GiB, 시작용 파티션 1 GiB, Windows에 남길 20 GiB |
| 충전기 연결(권장) | 배터리로 쓰고 있으면 주의로 알려 주고, 30% 아래면 더 강하게 알려요 |

빠른 시작은 설치를 막지 않아요. 알아서 꺼 드려요. BitLocker가 켜져 있으면
PC 점검에서 주의로 알려 주고 연습 실행은 계속되지만, 실제 설치는 아직
거절해요.

다시 시작한 뒤 설치 프로그램이 Linux를 내려받기 때문에 인터넷이 필요해요.
랜선, 휴대폰 USB 테더링, 또는 Windows가 쓰고 있는 Wi-Fi를 쓸 수 있고,
Wi-Fi는 확인 단계에서 넘겨줄지 물어봐요.

## 빌드

Visual Studio 2022 또는 Build Tools가 필요해요. *C++를 사용한 데스크톱
개발*과 *.NET 데스크톱 빌드 도구* 워크로드, .NET Framework 4.8 타기팅 팩,
그리고 [Rust](https://rustup.rs) 1.95 이상을 설치해 주세요.

```powershell
tools\build.ps1
```

결과물은 `bin\Release`에 있어요. `tools\build.ps1 -Package <폴더>`는 실행에
필요한 파일만 복사해요. 약 57MB이고 대부분 WinUI예요.

## 실행

```powershell
bin\Release\LinuxDeploy.exe
```

| 옵션 | 동작 |
| --- | --- |
| `--lang en`, `--lang ko`, `--lang ja` | Windows 표시 언어 대신 이 언어를 써요 |
| `LinuxDeploy.Engine.exe --preflight-report <file>` | 창을 띄우지 않고 PC 점검 결과를 텍스트 파일로 써요. 종료 코드 0은 준비됨, 1은 막힘이에요 |
| `--dry-run` | 연습 실행. 설치가 잠겨 있는 동안에는 옵션이 없어도 이렇게 동작해요 |

내려받은 파일, 기록, 연습 실행이 만든 파일은 `%ProgramData%\LinuxDeploy`에
있어요.

## 이미 설치한 Linux 업데이트하기

예전 LinuxDeploy로 설치한 Linux에도 명령 하나로 새 기능을 넣을 수 있어요.
Linux 화면의 터미널에서 실행하세요. 직접 바꾼 설정은 그대로 남아요.

```bash
bash <(curl -fsSL https://raw.githubusercontent.com/Seungpyo1007/LinuxDeploy/develop/tools/update-linux.sh)
```

## 저장소 구성

| 경로 | 내용 |
| --- | --- |
| `src/LinuxDeploy.Core` | 네이티브 라이브러리. 공개 헤더는 `include/linuxdeploy`에 있어요 |
| `src/LinuxDeploy.Boot` | 부팅 메뉴. 런타임 라이브러리 없이 도는 UEFI 프로그램 |
| `src/LinuxDeploy.Ui` | 화면. Rust와 WinUI 3 |
| `src/LinuxDeploy.Engine/Serve` | 화면이 요청할 수 있는 것 |
| `src/LinuxDeploy.Engine/Localization` | 언어 파일과 로더 |
| `src/LinuxDeploy.Engine/Preflight` | PC 점검을 판정하는 규칙 |
| `src/LinuxDeploy.Engine/Install` | 계획, 단계, 작업 기록, 되돌리기, 관리자 권한 작업자 |
| `src/LinuxDeploy.Engine/Providers` | 배포판 프로바이더. `Arch/install.sh`가 무인 설치 스크립트예요 |
| `src/LinuxDeploy.Engine/Payload` | 다운로드, 체크섬, 이미지 읽기 |
| `src/LinuxDeploy.Engine/Platform` | 디스크, 펌웨어, 설정 서비스(실제용과 연습용) |
| `src/LinuxDeploy.Engine/Profiles` | 기기 프로파일 |
| `src/LinuxDeploy.Engine/Interop` | P/Invoke 선언 |
| `tests/LinuxDeploy.Tests` | 테스트. 빌드 검사에서 실행돼요 |
| `tools` | `make-icon.ps1`이 앱 아이콘을, `make-diagrams.ps1`이 이 페이지의 그림을 그려요 |
| `docs` | [명세서](docs/SPEC.md)와 [아키텍처 노트](docs/ARCHITECTURE.md)(영어) |

## 로드맵

| 단계 | 범위 | 상태 |
| --- | --- | --- |
| 0 | 툴체인, 저장소, 빈 빌드 | 완료 |
| 1 | 읽기 전용 PC 점검 | 완료 |
| 1.5 | 마법사, 소개 화면, 3개 언어 | 완료 |
| 2 | 프로바이더 인터페이스, Arch 이미지 다운로드와 검증 | 완료 |
| 3 | 무인 설치 스크립트 | 구현됨 |
| 4 | 파티션과 일회성 부팅 항목, 연습 실행 | 구현됨, 연습 실행은 완료 |
| 5 | 기기 프로파일 | 구현됨 |
| 6 | 되돌리기 | 구현됨 |
| 7 | CI 빌드와 릴리스 | 완료 |
| 8 | 가상 머신과 실제 PC에서 모든 쓰기 검증, 그다음 설치 잠금 해제 | 가상 머신 완료 |
| 9 | PGP 검증, 암호화, BitLocker | 예정 |
| 10 | 다른 배포판 | 예정 |

## 기여

[CONTRIBUTING.md](CONTRIBUTING.md)를 봐 주세요(영어). 커밋은 Conventional
Commits를 따르고, 코드·주석·문서는 영어로 써요.

## 라이선스

[GPL-3.0](LICENSE)
