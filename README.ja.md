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
> **プレビュー版です。実際のインストールはロックされています。** 仮想マシンで
> テスト済みで、実際の PC には 1 台にインストールしました。さらに多くの PC で
> 確認できるまで、「インストール」を押すと
> **練習実行**が始まります。イメージをダウンロードして検証し、インストーラーに
> 必要なファイルをすべて作りますが、変更内容はログに書くだけです。ディスクは
> 一切変更されません。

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

実線のステップは動作します。破線のステップは実装済みですが、まだ実際のディスクでは実行していません。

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
| ウィザード: ディストリビューション、アカウント、容量、確認、Wi-Fi の引き継ぎ、計画の保存 | 完了 |
| イメージのダウンロード(再開、別サーバーへの切り替え)と SHA-256 検証 | 完了 |
| 練習実行: すべてのステップを進め、変更はログに書くだけ | 完了 |
| ボリューム縮小、パーティション、インストーラーのコピー、一度だけの起動項目 | Windows 11 の仮想マシンで実際に実行済み、まだロック中 |
| 無人インストールスクリプト(`pacstrap`)、Linux と Windows の起動メニュー | 仮想マシンと ASUS ROG Flow Z13 (2025) で実行済み |
| 変更の記録、ロールバック、「Linux を削除」 | Windows 11 の仮想マシンで実際に実行済み、まだロック中 |
| デバイスプロファイル(まず ASUS ROG Flow Z13) | 仮想マシンでパッケージの導入まで確認、実機では未実行 |
| [ハードウェアの確認](docs/HARDWARE.md): Linux で動く部品の表示と、合うドライバーの導入 | 仮想マシンで実行済み、実際の NVIDIA カードでは未確認 |
| 一緒に入れるアプリの選択: ブラウザー、AI コーディングツール、エディター、自作リスト | 仮想マシンで導入まで確認、実機では未実行 |
| イメージの PGP 署名検証 | 予定 |
| Linux パーティションの暗号化、BitLocker が有効な PC へのインストール | 予定 |
| ほかのディストリビューション(まず Debian) | 予定 |

## アーキテクチャ

プログラムは 2 つに分かれています。`LinuxDeploy.exe` はウィンドウで、Rust と
Windows 11 自身が使う部品 WinUI 3 で作られています。表示するだけで、PC に
関する判断と作業はすべて、ウィンドウを持たない .NET Framework プログラム
`LinuxDeploy.Engine.exe` が行います。C++ でしか届かない部分は、小さな
ネイティブライブラリにあります。

<picture>
  <source media="(prefers-color-scheme: dark)" srcset="docs/assets/architecture.ja.dark.svg">
  <img src="docs/assets/architecture.ja.light.svg" alt="アーキテクチャ: アプリケーションがネイティブライブラリを呼び、ライブラリが Windows とハードウェアを読みます" width="100%">
</picture>

すべてのステップと構成要素を示す詳しいグラフは
[docs/ARCHITECTURE.md](docs/ARCHITECTURE.md) にあります(英語)。

| 部分 | 役割 |
| --- | --- |
| `LinuxDeploy.Ui` | ウィンドウ: 各ページと文言、ページ間の移動。ディスクのことは何も知りません |
| `Serve` | `Session` がウィンドウの要求に JSON を 1 行ずつ返します。入口はここだけです |
| `Localization` | `Localizer` が `key = text` ファイルを読みます。ウィンドウとエンジンが同じファイルを使います |
| `Preflight` | `PreflightEvaluator` が生の情報を合格・注意・ブロックに変え、やさしい説明と直し方を付けます |
| `Install` | 計画、それを実行するステップ、完了した変更の記録、ロールバック、実際の変更を行う管理者権限のワーカー |
| `Providers` | 1 つのディストリビューションに関するすべて: イメージの場所と、質問なしでインストールするスクリプト |
| `Payload` | 再開できるダウンロード、SHA-256、イメージ内のファイルの直接読み取り |
| `Platform` | ディスク、ファームウェア、Windows の設定をインターフェイスの裏に置き、それぞれログに書くだけの練習用実装があります |
| `Profiles` | 機種ごとの追加設定を収めたデータファイル |
| `Interop` | ネイティブライブラリを呼ぶのは `NativeCore` だけです |
| `LinuxDeploy.Core` | ファームウェア、レジストリ、ディスク、電源の状態を読み、UEFI の起動項目を書きます。判断はせず、文言も表示しません |
| `LinuxDeploy.Boot` | インストールした PC のブートメニュー。エンジンに含まれる UEFI プログラムです。Linux か Windows を起動するだけで、何も書き込みません |

## ディスク構成

<picture>
  <source media="(prefers-color-scheme: dark)" srcset="docs/assets/disk.ja.dark.svg">
  <img src="docs/assets/disk.ja.light.svg" alt="インストール前後のディスク: Windows が小さくなり、Linux が加わります" width="100%">
</picture>

Linux は常に専用の 1 GiB の起動用パーティションを持ちます。そのため、
Windows の起動用パーティション(EFI システムパーティション)には何も
書き込みません。インストール中は末尾の 2 GiB のパーティションに
インストーラーが入り、終わるとこのパーティションは削除されて Linux の
領域になります。

## 必要なもの

| 条件 | 理由 |
| --- | --- |
| Windows 10(1903 以降)または Windows 11、64 ビット | .NET Framework 4.8 が入っていて WinUI は同梱なので、事前のインストールが不要です |
| UEFI ファームウェアと GPT ディスク | 一度だけの起動項目は UEFI の機能です |
| セキュアブートがオフ | Arch のインストールイメージはセキュアブート用に署名されていません |
| Windows ボリュームに 51 GiB の空き | 最小の Linux 30 GiB、起動用パーティション 1 GiB、Windows に残す 20 GiB |
| 充電器を接続(推奨) | バッテリー駆動中は注意として知らせ、30% 未満ではより強く知らせます |

高速スタートアップはインストールを妨げません。自動で無効にします。
BitLocker が有効な場合、PC のチェックで注意として知らせ、練習実行は
続きますが、実際のインストールは今のところ拒否します。

再起動後にインストーラーが Linux をダウンロードするため、インターネットが
必要です。LAN ケーブル、スマートフォンの USB テザリング、または Windows が
使っている Wi-Fi を使えます。Wi-Fi は確認のステップで引き継ぐかどうかを
尋ねます。

## ビルド

Visual Studio 2022 または Build Tools が必要です。*C++ によるデスクトップ
開発* と *.NET デスクトップ ビルド ツール* のワークロード、.NET Framework
4.8 ターゲティング パック、そして [Rust](https://rustup.rs) 1.95 以降を
入れてください。

```powershell
tools\build.ps1
```

成果物は `bin\Release` にあります。`tools\build.ps1 -Package <フォルダー>` は
実行に必要なファイルだけをコピーします。約 57 MB で、大部分は WinUI です。

## 実行

```powershell
bin\Release\LinuxDeploy.exe
```

| オプション | 動作 |
| --- | --- |
| `--lang en`, `--lang ko`, `--lang ja` | Windows の表示言語の代わりに、この言語を使います |
| `LinuxDeploy.Engine.exe --preflight-report <file>` | ウィンドウを開かずに、PC のチェック結果をテキストファイルに書きます。終了コード 0 は準備完了、1 はブロックです |
| `--dry-run` | 練習実行。インストールがロックされている間は、オプションなしでもこの動作になります |

ダウンロードしたファイル、ログ、練習実行で作られたファイルは
`%ProgramData%\LinuxDeploy` にあります。

## インストール済みの Linux を更新する

以前の LinuxDeploy で入れた Linux にも、コマンド 1 つで新しい機能を追加できます。
Linux のデスクトップのターミナルで実行してください。自分で変えた設定は残ります。

```bash
bash <(curl -fsSL https://raw.githubusercontent.com/Seungpyo1007/LinuxDeploy/develop/tools/update-linux.sh)
```

## リポジトリの構成

| パス | 内容 |
| --- | --- |
| `src/LinuxDeploy.Core` | ネイティブライブラリ。公開ヘッダーは `include/linuxdeploy` にあります |
| `src/LinuxDeploy.Boot` | ブートメニュー。ランタイムライブラリを使わない UEFI プログラム |
| `src/LinuxDeploy.Ui` | ウィンドウ。Rust と WinUI 3 |
| `src/LinuxDeploy.Engine/Serve` | ウィンドウが要求できること |
| `src/LinuxDeploy.Engine/Localization` | 言語ファイルとその読み込み |
| `src/LinuxDeploy.Engine/Preflight` | PC のチェックを判定するルール |
| `src/LinuxDeploy.Engine/Install` | 計画、ステップ、変更の記録、ロールバック、管理者権限のワーカー |
| `src/LinuxDeploy.Engine/Providers` | ディストリビューションのプロバイダー。`Arch/install.sh` が無人インストールスクリプトです |
| `src/LinuxDeploy.Engine/Payload` | ダウンロード、チェックサム、イメージの読み取り |
| `src/LinuxDeploy.Engine/Platform` | ディスク、ファームウェア、設定のサービス(実際用と練習用) |
| `src/LinuxDeploy.Engine/Profiles` | デバイスプロファイル |
| `src/LinuxDeploy.Engine/Interop` | P/Invoke 宣言 |
| `tests/LinuxDeploy.Tests` | テスト。ビルドチェックで実行されます |
| `tools` | `make-icon.ps1` がアプリのアイコンを、`make-diagrams.ps1` がこのページの図を描きます |
| `docs` | [仕様書](docs/SPEC.md)と[アーキテクチャノート](docs/ARCHITECTURE.md)(英語) |

## ロードマップ

| フェーズ | 範囲 | 状態 |
| --- | --- | --- |
| 0 | ツールチェーン、リポジトリ、空のビルド | 完了 |
| 1 | 読み取り専用の PC チェック | 完了 |
| 1.5 | ウィザード、紹介画面、3 言語 | 完了 |
| 2 | プロバイダーのインターフェイス、Arch イメージのダウンロードと検証 | 完了 |
| 3 | 無人インストールスクリプト | 実装済み |
| 4 | パーティションと一度だけの起動項目、練習実行 | 実装済み、練習実行は完了 |
| 5 | デバイスプロファイル | 実装済み |
| 6 | ロールバック | 実装済み |
| 7 | CI ビルドとリリース | 完了 |
| 8 | 仮想マシンと実際の PC ですべての書き込みを検証し、インストールのロックを解除 | 仮想マシンは完了 |
| 9 | PGP 検証、暗号化、BitLocker | 予定 |
| 10 | ほかのディストリビューション | 予定 |

## コントリビュート

[CONTRIBUTING.md](CONTRIBUTING.md) をご覧ください(英語)。コミットは
Conventional Commits に従い、コード・コメント・ドキュメントは英語で書きます。

## ライセンス

[GPL-3.0](LICENSE)
