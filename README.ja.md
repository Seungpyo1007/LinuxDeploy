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

<p align="center">
  <a href="https://github.com/Seungpyo1007/LinuxDeploy/actions/workflows/build.yml"><img src="https://github.com/Seungpyo1007/LinuxDeploy/actions/workflows/build.yml/badge.svg?branch=develop" alt="Build"></a>
  <a href="https://github.com/Seungpyo1007/LinuxDeploy/releases"><img src="https://img.shields.io/github/v/release/Seungpyo1007/LinuxDeploy?include_prereleases&amp;label=release" alt="Release"></a>
  <a href="LICENSE"><img src="https://img.shields.io/github/license/Seungpyo1007/LinuxDeploy" alt="License: GPL-3.0"></a>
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

<picture>
  <source media="(prefers-color-scheme: dark)" srcset="docs/assets/flow.ja.dark.svg">
  <img src="docs/assets/flow.ja.light.svg" alt="PC のチェックから、起動時に Linux か Windows を選ぶまでの 6 ステップ" width="100%">
</picture>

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

<picture>
  <source media="(prefers-color-scheme: dark)" srcset="docs/assets/architecture.ja.dark.svg">
  <img src="docs/assets/architecture.ja.light.svg" alt="アーキテクチャ: アプリケーションがネイティブライブラリを呼び、ライブラリが Windows とハードウェアを読みます" width="100%">
</picture>

すべてのステップと構成要素を示す詳しいグラフは
[docs/ARCHITECTURE.md](docs/ARCHITECTURE.md) にあります(英語)。

| 部分 | 役割 |
| --- | --- |
| `Views` | 画面を 1 つずつ担当します。各ステップは `IWizardStep` を実装し、`Enter` で表示、`Leave` で検証して回答を保存します |
| `Wizard` | `MainWindow` がステップ間を移動し、`WizardState` が回答を保持し、`Motion` がアニメーションを担当します |
| `Localization` | `Localizer` が実行ファイルに埋め込まれた `key = text` ファイルを読み、言語が変わるとすべての画面に知らせます |
| `Preflight` | `PreflightEvaluator` が生の情報を合格・注意・ブロックに変え、やさしい説明と直し方を付けます |
| `Interop` | ネイティブライブラリを呼ぶのは `NativeCore` だけです |
| `LinuxDeploy.Core` | ファームウェア、レジストリ、ディスク、電源の状態を読みます。判断はせず、文言も表示しません |

## ディスク構成

<picture>
  <source media="(prefers-color-scheme: dark)" srcset="docs/assets/disk.ja.dark.svg">
  <img src="docs/assets/disk.ja.light.svg" alt="インストール前後のディスク: Windows が小さくなり、Linux が加わります" width="100%">
</picture>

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
| `tools` | `make-icon.ps1` がアプリのアイコンを、`make-diagrams.ps1` がこのページの図を描きます |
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
