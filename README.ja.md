<p align="center">
  <img src="docs/assets/icon.png" width="96" alt="LinuxDeploy のアイコン: ペンギン">
</p>

<h1 align="center">LinuxDeploy</h1>

<p align="center">
  Windows を使いながら、Windows の隣に Linux をインストールします。<br>
  USB メモリも、ブートローダーの手動設定も必要ありません。
</p>

<p align="center">
  <a href="README.md">English</a> | <a href="README.ko.md">한국어</a> | <b>日本語</b>
</p>

> [!WARNING]
> **プレビュー版です。** ウィザード、PC のチェック、紹介画面は動作します。
> インストール本体はまだ実装されていないため、ディスクは一切変更されません。
> 正式リリースが出るまでは、頼りにしないでください。

## できること

- **USB メモリが不要です。** 同じディスク上の小さなパーティションに
  インストーラーを置き、一度だけ使う起動項目から起動します。
- **Windows はそのままです。** Windows のボリュームを小さくするだけで、
  削除やフォーマットは行いません。
- **元に戻せます。** 完了した変更をすべて記録するので、中止や失敗のときは
  空けた領域を Windows に返します。

最初のディストリビューションは Arch Linux です。ディストリビューションは
プロバイダーとして追加する構造なので、ディスクや起動まわりの処理に触れずに
Debian などを追加できます。

## 動作の流れ

実線の箱は実装済み、破線の箱は予定です。

```mermaid
%%{init: {"theme": "base", "themeVariables": {"fontFamily": "Segoe UI, sans-serif", "fontSize": "18px", "primaryColor": "#EAF2FB", "primaryBorderColor": "#0B5CAD", "primaryTextColor": "#1B1B1B", "lineColor": "#52607A", "edgeLabelBackground": "#FFFFFF", "clusterBkg": "#F4F7FB", "clusterBorder": "#A9D4FA"}}}%%
flowchart TB
    classDef done fill:#0B5CAD,stroke:#083F78,stroke-width:2px,color:#FFFFFF
    classDef planned fill:#FFFFFF,stroke:#0B5CAD,stroke-width:2px,color:#083F78,stroke-dasharray:6 4
    classDef safety fill:#FFE9CC,stroke:#C9801F,stroke-width:2px,color:#1B1B1B

    f1("`**1. PC のチェック**
ファームウェア、ディスク、空き容量`")
    f2("`**2. いくつかの質問に答える**
アカウントと Linux に使う容量`")
    f3("`**3. 確認**
変更内容を実行前にすべて表示`")
    f4("`**4. 準備**
ダウンロード、Windows の縮小、一度だけの起動項目`")
    f5("`**5. 再起動**
インストーラーが自動で進みます`")
    f6(["`**6. 起動時に選ぶ**
Linux または Windows`"])
    fail("`**問題が起きたら**
Windows は元どおり起動し、領域も戻ります`")

    f1 ==> f2 ==> f3 ==> f4 ==> f5 ==> f6
    f4 -. "中止または失敗" .-> fail
    f5 -.-> fail

    class f1,f2,f3 done
    class f4,f5,f6 planned
    class fail safety
```

## 進み具合

| 項目 | 状態 |
| --- | --- |
| PC のチェック: ファームウェア、ディスク構成、セキュアブート、BitLocker、高速スタートアップ、空き容量、電源 | 完了 |
| 紹介画面と、かんたん/くわしいモード | 完了 |
| 英語・韓国語・日本語の画面 | 完了 |
| ウィザード: ディストリビューション、アカウント、容量、確認 | 完了(回答を集めるだけ) |
| イメージのダウンロードと SHA-256・PGP 検証 | 予定 |
| 無人インストール設定(`archinstall`) | 予定 |
| ボリューム縮小、パーティション、一度だけの起動項目 | 予定 |
| 変更の記録とロールバック | 予定 |
| デバイスプロファイル(まず ASUS ROG Flow Z13) | 予定 |
| ほかのディストリビューション(まず Debian) | 予定 |

## アーキテクチャ

プログラムは 2 つのバイナリでできています。ウィンドウ、ウィザード、
すべての文言は .NET Framework アプリケーションにあり、Win32 を直接扱う
部分は小さな C インターフェイスの裏にあるネイティブライブラリにあります。

```mermaid
%%{init: {"theme": "base", "themeVariables": {"fontFamily": "Segoe UI, sans-serif", "fontSize": "18px", "primaryColor": "#EAF2FB", "primaryBorderColor": "#0B5CAD", "primaryTextColor": "#1B1B1B", "lineColor": "#52607A", "edgeLabelBackground": "#FFFFFF", "clusterBkg": "#F4F7FB", "clusterBorder": "#A9D4FA"}}}%%
flowchart TB
    classDef person fill:#1B1B1B,stroke:#1B1B1B,color:#FFFFFF
    classDef app fill:#0B5CAD,stroke:#083F78,stroke-width:2px,color:#FFFFFF
    classDef core fill:#5B4BC4,stroke:#3E3199,stroke-width:2px,color:#FFFFFF
    classDef os fill:#C9741A,stroke:#9A560E,stroke-width:2px,color:#FFFFFF
    classDef hw fill:#3A4350,stroke:#232A33,stroke-width:2px,color:#FFFFFF
    classDef planned fill:#FFFFFF,stroke:#0B5CAD,stroke-width:2px,color:#083F78,stroke-dasharray:6 4

    user(["`**ユーザー**`"])

    subgraph APP["LinuxDeploy.exe - WPF, .NET Framework 4.8"]
        ui("`**Wizard と Views**
紹介画面と設定のステップ`")
        pre("`**Preflight**
各チェックを判定: 合格、注意、ブロック`")
        l10n("`**Localization**
英語、韓国語、日本語`")
        next("`**予定**
ダウンロード、無人設定、ディスク変更、ロールバック`")
        interop("`**Interop**
NativeCore、ネイティブコードへの唯一の入口`")
    end

    core("`**LinuxDeploy.Core.dll**
C++20。情報を読むだけで判断しません`")
    win("`**Windows**
ファームウェア、レジストリ、BitLocker、ディスク、電源`")
    pc[("`**この PC**
UEFI ファームウェアとディスク`")]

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
<summary>詳しいグラフ</summary>

安全のしくみを含むすべてのステップ:

```mermaid
%%{init: {"theme": "base", "themeVariables": {"fontFamily": "Segoe UI, sans-serif", "primaryColor": "#EAF2FB", "primaryBorderColor": "#0B5CAD", "primaryTextColor": "#1B1B1B", "lineColor": "#6B7A90", "edgeLabelBackground": "#FFFFFF", "clusterBkg": "#F4F7FB", "clusterBorder": "#C9D6E6"}}}%%
flowchart TD
    classDef done fill:#D6E9FB,stroke:#0B5CAD,stroke-width:1.5px,color:#1B1B1B
    classDef planned fill:#FFFFFF,stroke:#8A93A0,color:#4A5360,stroke-dasharray:5 4
    classDef safety fill:#FFE9CC,stroke:#C9801F,color:#1B1B1B,stroke-dasharray:5 4

    subgraph WIN["Windows の中で"]
        intro(["紹介: 言語とモードの選択"])
        check{"PC のチェック"}
        answers("質問に答える: アカウント、容量、オプション")
        review("変更内容の確認")
        image("イメージのダウンロードと検証")
        fast("高速スタートアップを無効にする")
        shrink("Windows のボリュームを縮小")
        stage("パーティション作成、インストーラーをコピー")
        entry("一度だけ使う起動項目を追加")
    end

    subgraph BOOT["再起動のあと"]
        installer("無人インストーラー")
        menu(["起動メニュー: Linux または Windows"])
    end

    subgraph SAFE["安全のしくみ"]
        journal[("完了した変更の記録")]
        rollback("元に戻す: Windows に領域を返す")
        windows("PC はまた Windows で起動")
    end

    intro --> check
    check -- "ブロック: 直して再チェック" --> check
    check -- "準備完了" --> answers
    answers --> review
    review -- "インストール" --> image
    image --> fast
    fast --> shrink
    shrink --> stage
    stage --> entry
    entry -- "再起動" --> installer
    installer --> menu

    fast -.-> journal
    shrink -.-> journal
    stage -.-> journal
    entry -.-> journal
    journal -- "中止または失敗" --> rollback
    installer -- "起動できない、または失敗" --> windows
    windows --> rollback

    class intro,check,answers,review done
    class image,fast,shrink,stage,entry,installer,menu planned
    class journal,rollback,windows safety
    style WIN fill:#F4F7FB,stroke:#C9D6E6
    style BOOT fill:#F3F0FF,stroke:#CFC8FF
    style SAFE fill:#FFF8EE,stroke:#F0C993
```

アプリケーションの内部:

```mermaid
%%{init: {"theme": "base", "themeVariables": {"fontFamily": "Segoe UI, sans-serif", "primaryColor": "#EAF2FB", "primaryBorderColor": "#0B5CAD", "primaryTextColor": "#1B1B1B", "lineColor": "#6B7A90", "edgeLabelBackground": "#FFFFFF", "clusterBkg": "#F4F7FB", "clusterBorder": "#C9D6E6"}}}%%
flowchart TB
    classDef entry fill:#0B5CAD,stroke:#083F78,color:#FFFFFF
    classDef ui fill:#D6E9FB,stroke:#0B5CAD,color:#1B1B1B
    classDef logic fill:#E6E1FF,stroke:#7A6BD1,color:#1B1B1B
    classDef text fill:#FFE9CC,stroke:#C9801F,color:#1B1B1B
    classDef native fill:#E3E7EC,stroke:#5C6B7E,color:#1B1B1B
    classDef planned fill:#FFFFFF,stroke:#8A93A0,color:#4A5360,stroke-dasharray:5 4

    cli(["App: ウィンドウまたはコマンドライン"])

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

    subgraph NEXT["予定"]
        direction LR
        orchestrator("インストールの進行管理と記録") ~~~ providers("プロバイダー: Arch, Debian") ~~~ payload("ペイロード: ダウンロード, SHA-256, PGP") ~~~ unattended("無人インストール設定") ~~~ profiles("デバイスプロファイル")
    end

    subgraph INTEROP["Interop"]
        nativecore("NativeCore")
    end

    core(["LinuxDeploy.Core.dll"])

    cli --> WIZ
    cli -- "ウィンドウなしでレポート" --> PRE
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

アプリケーションからハードウェアまで:

```mermaid
%%{init: {"theme": "base", "themeVariables": {"fontFamily": "Segoe UI, sans-serif", "primaryColor": "#EAF2FB", "primaryBorderColor": "#0B5CAD", "primaryTextColor": "#1B1B1B", "lineColor": "#6B7A90", "edgeLabelBackground": "#FFFFFF", "clusterBkg": "#F4F7FB", "clusterBorder": "#C9D6E6"}}}%%
flowchart LR
    classDef native fill:#E3E7EC,stroke:#5C6B7E,color:#1B1B1B
    classDef core fill:#E6E1FF,stroke:#7A6BD1,color:#1B1B1B
    classDef os fill:#D6E9FB,stroke:#0B5CAD,color:#1B1B1B
    classDef hw fill:#FFE9CC,stroke:#C9801F,color:#1B1B1B
    classDef planned fill:#FFFFFF,stroke:#8A93A0,color:#4A5360,stroke-dasharray:5 4

    interop(["Interop: NativeCore"])

    subgraph CORE["LinuxDeploy.Core.dll - C++20, C インターフェイス"]
        corebase("core: ld_core_version, ld_firmware_get_type")
        preflight("preflight: ld_preflight_run")
        volume("volume: 縮小")
        partition("partition: 作成, フォーマット")
        bootentry("bootentry: 一度だけの項目")
    end

    subgraph OS["Windows"]
        fw("GetFirmwareType")
        reg("レジストリ: セキュアブート, 高速スタートアップ")
        shell("シェルプロパティ: BitLocker の状態")
        power("GetSystemPowerStatus")
        ioctl("ディスクとボリュームの IOCTL")
        vds("ボリュームとパーティションの管理")
        nvram("UEFI 変数へのアクセス")
    end

    subgraph HW["この PC"]
        firmware[("UEFI ファームウェア")]
        disk[("ディスク: 起動用パーティション, Windows, Linux")]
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

| 部分 | 役割 |
| --- | --- |
| `Views` | 画面を 1 つずつ担当します。各ステップは `IWizardStep` を実装し、`Enter` で表示、`Leave` で検証して回答を保存します |
| `Wizard` | `MainWindow` がステップ間を移動し、`WizardState` が回答を保持し、`Motion` がアニメーションを担当します |
| `Localization` | `Localizer` が実行ファイルに埋め込まれた `key = text` ファイルを読み、言語が変わるとすべての画面に知らせます |
| `Preflight` | `PreflightEvaluator` が生の情報を合格・注意・ブロックに変え、やさしい説明と直し方を付けます |
| `Interop` | ネイティブライブラリを呼ぶのは `NativeCore` だけです |
| `LinuxDeploy.Core` | ファームウェア、レジストリ、ディスク、電源の状態を読みます。判断はせず、文言も表示しません |

### 1 つのステップが動くとき

PC のチェックは、すべての層を通るステップです。

```mermaid
sequenceDiagram
    actor User as ユーザー
    participant Main as MainWindow
    participant Step as SystemCheckView
    participant Native as NativeCore
    participant Core as LinuxDeploy.Core.dll
    participant Win as Windows
    participant Eval as PreflightEvaluator
    participant Loc as Localizer

    User->>Main: 紹介を終える
    Main->>Step: Enter(state)
    Step->>Native: RunPreflight()
    Native->>Core: ld_preflight_run(report)
    Core->>Win: ファームウェア、レジストリ、ディスク、電源の照会
    Win-->>Core: 生の情報
    Core-->>Native: ld_preflight_report
    Native-->>Step: PreflightReport
    Step->>Eval: Evaluate(report)
    Eval->>Loc: 各項目の文言
    Eval-->>Step: チェック結果: 合格、注意、ブロック
    Step-->>Main: HeaderChanged

    User->>Main: 次へ
    Main->>Step: Leave(state)
    alt ブロックされた項目がある
        Step-->>Main: 表示するメッセージ
    else ブロックなし
        Step-->>Main: null
        Main->>Main: Show(次のステップ)
    end

    User->>Main: 別の言語を選ぶ
    Main->>Loc: Language を設定
    Loc-->>Main: LanguageChanged
    Main->>Step: Enter(state) をもう一度、文言を作り直す
```

## ディスク構成

```mermaid
%%{init: {"theme": "base", "themeVariables": {"fontFamily": "Segoe UI, sans-serif", "fontSize": "18px", "primaryColor": "#EAF2FB", "primaryBorderColor": "#0B5CAD", "primaryTextColor": "#1B1B1B", "lineColor": "#52607A", "edgeLabelBackground": "#FFFFFF", "clusterBkg": "#F4F7FB", "clusterBorder": "#A9D4FA"}}}%%
flowchart TB
    classDef small fill:#3A4350,stroke:#232A33,color:#FFFFFF
    classDef win fill:#0B5CAD,stroke:#083F78,stroke-width:2px,color:#FFFFFF
    classDef linux fill:#C9741A,stroke:#9A560E,stroke-width:2px,color:#FFFFFF

    subgraph BEFORE["インストール前"]
        direction LR
        b1("起動用パーティション") --- b2("`**Windows**`") --- b3("その他")
    end

    subgraph AFTER["インストール後"]
        direction LR
        a1("起動用パーティション") --- a2("`**Windows、縮小後**`") --- a4("`**Linux**`") --- a5("その他")
    end

    BEFORE ==> AFTER

    class b1,b3,a1,a5 small
    class b2,a2 win
    class a4 linux
    style BEFORE fill:#F4F7FB,stroke:#A9D4FA,stroke-width:2px
    style AFTER fill:#F4F7FB,stroke:#A9D4FA,stroke-width:2px
```

Linux 起動用パーティションは、既存の起動用パーティション(EFI システム
パーティション)が 300 MiB より小さい場合だけ別に作ります。Windows が
入った状態で出荷された PC の多くがこれに当たります。

## 必要なもの

| 条件 | 理由 |
| --- | --- |
| Windows 10(1903 以降)または Windows 11、64 ビット | .NET Framework 4.8 が入っているので、事前のインストールが不要です |
| UEFI ファームウェアと GPT ディスク | 一度だけの起動項目は UEFI の機能です |
| セキュアブートがオフ | Arch のインストールイメージはセキュアブート用に署名されていません |
| Windows ボリュームに 51 GiB の空き | 最小の Linux 30 GiB、起動用パーティション 1 GiB、Windows に残す 20 GiB |
| 充電器を接続(推奨) | バッテリー駆動中は注意として知らせ、30% 未満ではより強く知らせます |

BitLocker と高速スタートアップはインストールを妨げません。BitLocker は
回復キーを保存するよう案内し、高速スタートアップは自動で無効にします。

## ビルド

Visual Studio 2022 または Build Tools が必要です。*C++ によるデスクトップ
開発* と *.NET デスクトップ ビルド ツール* のワークロード、および
.NET Framework 4.8 ターゲティング パックを入れてください。

```powershell
msbuild LinuxDeploy.sln /p:Configuration=Release /p:Platform=x64
```

成果物は `bin\Release\LinuxDeploy.exe` で、同じフォルダーに
`LinuxDeploy.Core.dll` が作られます。

## 実行

```powershell
bin\Release\LinuxDeploy.exe
```

| オプション | 動作 |
| --- | --- |
| `--lang en`, `--lang ko`, `--lang ja` | Windows の表示言語の代わりに、この言語を使います |
| `--preflight-report <file>` | ウィンドウを開かずに、PC のチェック結果をテキストファイルに書きます。終了コード 0 は準備完了、1 はブロックです |

## リポジトリの構成

| パス | 内容 |
| --- | --- |
| `src/LinuxDeploy.Core` | ネイティブライブラリ。公開ヘッダーは `include/linuxdeploy` にあります |
| `src/LinuxDeploy.App/Views` | ウィザードの画面と紹介画面 |
| `src/LinuxDeploy.App/Wizard` | ステップのインターフェイス、共有状態、アニメーション |
| `src/LinuxDeploy.App/Localization` | 言語ファイルとその読み込み |
| `src/LinuxDeploy.App/Preflight` | PC のチェックを判定するルール |
| `src/LinuxDeploy.App/Interop` | P/Invoke 宣言 |
| `tools` | `make-icon.ps1` がアプリのアイコンを描きます |
| `docs` | [仕様書](docs/SPEC.md)と[アーキテクチャノート](docs/ARCHITECTURE.md)(英語) |

## ロードマップ

| フェーズ | 範囲 | 状態 |
| --- | --- | --- |
| 0 | ツールチェーン、リポジトリ、空のビルド | 完了 |
| 1 | 読み取り専用の PC チェック | 完了 |
| 1.5 | ウィザード、紹介画面、3 言語 | 完了 |
| 2 | プロバイダーのインターフェイス、Arch イメージのダウンロードと検証 | 次 |
| 3 | 無人インストール設定 | 予定 |
| 4 | インストーラー用パーティションと一度だけの起動項目、ドライランモード | 予定 |
| 5 | デバイスプロファイル | 予定 |
| 6 | ロールバック | 予定 |
| 7 | CI ビルドとリリース | 予定 |
| 8 | ほかのディストリビューション | 予定 |

## コントリビュート

[CONTRIBUTING.md](CONTRIBUTING.md) をご覧ください(英語)。コミットは
Conventional Commits に従い、コード・コメント・ドキュメントは英語で書きます。

## ライセンス

[GPL-3.0](LICENSE)
