# 開発・保守ガイド

[English](maintenance.md) | 日本語

Stateをビルドする人、取得結果を調べる人向けの手順です。データの流れと公開APIは [技術解説](architecture.ja.md) を参照してください。

## ビルド

次のものを用意し、Stateのリポジトリのルートで実行します。

- PowerShell 7.6以降
- `global.json` で指定した.NET 10 SDK
- Visual Studio C++ Build Tools (x64ビルドツールとWindows SDK)

```powershell
.\scripts\Build-GakumasState.ps1 -Version v0.1.0
```

ZIPは `dist/` に出力されます。セットアップとCLI・TUIの実行には、.NET 10ランタイムも必要です。

ZIPを展開したフォルダーで、配布ファイルを検証できます。

```powershell
.\GakumasStateSetup.exe --verify-package
```

## リリース

GitHub Actionsの「Build release draft」にバージョン番号を指定すると、ZIP付きのリリースドラフトを作成します。ドラフトとZIPを確認してから公開してください。

### 読み取りDLLの更新

StateとRPCは読み取りDLLを共有するため、DLLの内容とデータ形式の両方を管理します。

| 項目 | 変更する場面 |
| --- | --- |
| `GakumasIl2CppProbe` のアセンブリバージョン | DLLを変更して配布するとき |
| `ReaderContract` | データ形式の変更で古い読み取りライブラリから読めなくなるとき |
| `RuntimeId` | 共有ファイル一式から自動計算するため、手作業では変更しない |

`ReaderContract` を変更する場合は、`ReleasePackage.SupportedReaderContract` と [ReleaseTools.ps1](../scripts/ReleaseTools.ps1) の互換性番号を揃え、StateとRPCをビルドし直します。

共有ファイルを切り替える条件は次のとおりです。

- 互換性番号が同じで、パッケージの共有ファイルが古い場合は、インストール済みのものを検証して使います。
- アセンブリバージョンが同じでも内容が異なり、もう片方の製品もインストールされている場合は、競合として中止します。
- 互換性番号が違う場合は、もう片方の製品がインストールされておらず、パッケージの共有ファイルが新しい場合だけ切り替えます。

### ランタイムとライセンスの更新

ランタイムのバージョン・URL・SHA-256は [build/runtime.json](../build/runtime.json) で指定します。Doorstopの本体と対応ソースは同じバージョンに揃えます。.NETのCoreCLRと標準ライブラリは、同じ公式ランタイムZIPから取得します。

依存パッケージを更新したら、[licenses/packages.json](../licenses/packages.json) のバージョン・ソースコードURL・ライセンス文書のSHA-256も更新してください。ライセンス文書の改行を変えるとハッシュも変わるため、Gitの改行変換は `.gitattributes` で無効にしています。

ビルドは、未登録の依存パッケージ、ライセンス文書の欠落、ハッシュの不一致を検出すると停止します。ZIPには `LICENSE`、`THIRD-PARTY-NOTICES.txt`、`licenses/` と、DoorstopのLGPL 2.1本文・対応ソースを同梱します。これらはインストール後も製品フォルダーまたは共有ローダーのフォルダーに残ります。

更新後はStateとRPCをビルドし、両パッケージの `manifest.json` の `runtimeId` が一致することを確認します。

## 取得結果を確認する

`GakumasState.exe` のあるフォルダーで実行します。

```powershell
.\GakumasState.exe state '<ゲームのインストール先>'
.\GakumasState.exe doctor '<ゲームのインストール先>'
.\GakumasState.exe watch '<ゲームのインストール先>'
.\GakumasState.exe tui '<ゲームのインストール先>'
```

| コマンド | 用途 |
| --- | --- |
| `state` | 現在の読み取り結果をJSONで1件表示する |
| `doctor` | 読み取り状態、Probeの設定、DLLとJSONの場所、最終更新日時を調べる |
| `watch` | 画面・遷移情報・ローディングなどの変化を記録する |
| `tui` | 現在の状態を対話画面で確認する |

`watch` は再生位置などの全データを記録するコマンドではありません。記録項目は [ScreenObservation.cs](../src/GakumasState/ScreenObservation.cs) にあります。

ゲームの更新後に取得できなくなった場合は、まず `doctor` で設定と出力の更新を確認します。次に `state` と実際の画面を比べます。Probeの出力 `probe-result.json` に値があれば、公開モデルへの変換や画面分類を確認してください。

機能を追加するときは、Probeの該当する `*Reader.cs`、JSONの出力、`GakumasGameState` のモデルと読み込みを更新します。画面分類が必要なら `ScreenIds`・`ScreenCatalog`・`GameMenu` も更新し、CLI・TUIで取得結果を確認します。RPCへの表示追加はRPC側で行います。

## UIの構造を調べる

`ui-dump` は、画面内のテキストやコンポーネント、親子関係をJSONで取得します。開発用の機能で、通常の配布パッケージでは無効です。共有ファイルの競合を避けるため、RPCを併用しない検証環境で行います。

1. `-IncludeUiDiagnostics` を付けてビルドし、検証用パッケージをインストールします。この指定でフック用ライブラリDobbyを同梱します。
2. ゲームを終了した状態で、ProbeのDLLと同じフォルダーに空の `enable-ui-dump` ファイルを作ります。DLLの場所は `doctor` で確認できます。
3. ゲームを起動して調べる画面を開き、CLIのフォルダーで次のコマンドを実行します。

```powershell
.\GakumasState.exe ui-dump '<ゲームのインストール先>' --output '<保存先>\ui-dump.json'
```

`--output` を省くと標準出力へ表示します。`--include-inactive` を付けると、見つかったルートCanvas配下の非アクティブなオブジェクトも取得します。Ctrl+Cで要求を取り消せます。要求の有効期間は10秒で、取得開始後のキャンセルは読み取りの区切りで確認します。

### 結果の見方

| 項目 | 内容 |
| --- | --- |
| `nodes` | 名前、親ID、番号付きパス、アクティブ状態、コンポーネントの型・有効状態・テキストなど |
| `before` / `after` | 取得前後の画面・モーダル・遷移情報 |
| `status` | `complete`・`partial`・`cancelled`・`failed` |
| `issues` / `limits` | 取得の問題や、適用した上限 |

テキストは整形・重複排除せず保存します。`Selectable.interactable` や `CanvasGroup.alpha` も記録しますが、これらの値だけで実際の見え方やクリック可否は判断できません。

取得の上限は6,000ノード、深さ24、1ノード128コンポーネント、1文字列32,768文字、文字列と名前の合計1,000,000文字です。探索は50ミリ秒を超えたら打ち切りますが、実行中のネイティブ呼び出しは強制中断できません。上限に達した場合や、取得前後で画面が変わった場合は `partial` になります。

利用できない場合は、Probeの隣の `ui-dump-status.json` で受付状態やスレッド情報を確認します。必要な型・メソッド・Dobbyがない場合はUI診断を停止しますが、通常の状態取得は続けます。

### 診断を終える

ゲームを終了して `enable-ui-dump` を削除します。次の起動ではUI診断を有効にしません。診断用の状態・要求・結果・ロックファイルと、保存したダンプも削除できます。

ダンプにはプレイヤー名などが含まれます。共有する前に内容を確認してください。

## 画面遷移を記録する

ゲームを終了し、ProbeのDLLと同じフォルダーに必要な空ファイルを作ってから起動します。

| ファイル | 動作 |
| --- | --- |
| `trace-screen-transitions` | 125ミリ秒ごとに確認し、画面やローディングの変化を `screen-transitions.jsonl` に記録する |
| `refresh-on-transition` | ローディング終了などの通知で、通常の1秒ごとの取得に加えて再取得する。Dobbyが必要 |

RPCの検証用ビルドで `-IncludeTransitionDiagnostics` を指定するとDobbyを同梱します。`trace-screen-transitions` とDobbyが揃っていれば、対象メソッドの呼び出しも記録します。フックしたメソッドは元の処理を実行してから記録・再取得を行います。

実装は [ScreenTransitionTrace.cs](../src/GakumasIl2CppProbe/ScreenTransitionTrace.cs) と [TransitionCallbackTrace.cs](../src/GakumasIl2CppProbe/TransitionCallbackTrace.cs) にあります。
