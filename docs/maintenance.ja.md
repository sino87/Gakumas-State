# 開発・保守ガイド

[English](maintenance.md) | 日本語

Stateのビルド方法と、取得結果を調べる手順をまとめています。データの流れと公開APIは [技術解説](architecture.ja.md) を参照してください。

## ビルド

次の環境を用意し、Stateのリポジトリのルートでコマンドを実行してください。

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

GitHub Actionsの「Build release draft」にバージョン番号を指定して実行すると、ZIP付きのリリースドラフトが作成されます。ドラフトとZIPを確認してから公開してください。

### 読み取りDLLの更新

StateとRPCは読み取りDLLを共有しているため、DLLの内容とデータ形式の両方を管理する必要があります。

| 項目 | 変更する場面 |
| --- | --- |
| `GakumasIl2CppProbe` のアセンブリバージョン | DLLを変更して配布するとき |
| `ReaderContract` | データ形式の変更で古い読み取りライブラリから読めなくなるとき |
| `RuntimeId` | 共有ファイル一式から自動計算するため、手作業では変更しない |

`ReaderContract` を変更する場合は、`ReleasePackage.SupportedReaderContract` と [ReleaseTools.ps1](../scripts/ReleaseTools.ps1) の互換性番号を揃えてから、StateとRPCをビルドし直してください。

共有ファイルを切り替える条件は次のとおりです。

- 互換性番号が同じで、パッケージの共有ファイルが古い場合は、インストール済みのものを検証して使います。
- アセンブリバージョンが同じでも内容が異なり、もう片方の製品もインストールされている場合は、競合として中止します。
- 互換性番号が違う場合は、もう片方の製品がインストールされておらず、パッケージの共有ファイルが新しい場合だけ切り替えます。

### ランタイムとライセンスの更新

どのパッケージにもDoorstop・.NETランタイム・終了制御用のDobbyが同梱され、バージョン・URL・SHA-256は [build/runtime.json](../build/runtime.json) で管理しています。これらを更新するときは、Doorstopの本体と対応ソースを同じバージョンに揃え、.NETのCoreCLRと標準ライブラリも同じ公式ランタイムZIPから取得してください。

取得済みのZIPを使う場合は、`doorstop.zip`・`doorstop-source.zip`・`dotnet.zip`・`dobby.zip` を置いたフォルダーを `-DependencyDirectory` に指定してください。

依存パッケージを更新したら、[licenses/packages.json](../licenses/packages.json) のバージョン・ソースコードURL・ライセンス文書のSHA-256も更新してください。ライセンス文書の改行を変えるとハッシュも変わるため、Gitの改行変換は `.gitattributes` で無効にしています。

ビルドには、未登録の依存パッケージ、ライセンス文書の欠落、ハッシュの不一致を検出して停止する検証が組み込まれています。配布ZIPの `LICENSE`、`THIRD-PARTY-NOTICES.txt`、`licenses/` と、DoorstopのLGPL 2.1本文・対応ソースは、インストール後も製品フォルダーまたは共有ローダーのフォルダーに残る構成です。

更新後はStateとRPCをビルドし、両パッケージの `manifest.json` の `runtimeId` が一致することを確認してください。

## 取得結果を確認する

次のコマンドは、`GakumasState.exe` のあるフォルダーで実行してください。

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

`watch` の記録対象は、画面やローディングなどの変化です。再生位置を含む全データの記録には対応していません。対象となる項目は [ScreenObservation.cs](../src/GakumasState/ScreenObservation.cs) にあります。

ゲームの更新後に情報を取得できなくなった場合は、まず `doctor` で設定と出力が更新されているかを調べ、そのうえで `state` の結果と実際の画面を比べてください。Probeの出力 `probe-result.json` にすでに値があるなら、公開モデルへの変換や画面分類が確認対象になります。

取得項目を追加するときは、Probeの該当する `*Reader.cs` とJSON出力、`GakumasGameState` のモデルと読み込みを揃えて変更してください。画面分類も変わるなら `ScreenIds`・`ScreenCatalog`・`GameMenu` も対象になります。CLI・TUIで取得結果を確認したうえで、Discordに表示する内容はRPC側へ追加します。

## 内部データを調べる

対応したProbeがインストールされていれば、ゲームを起動したまま診断を開始・停止でき、RPCとも併用できます。DLLを更新するときはゲームの再起動が必要ですが、調査対象のフィールドを変更するだけなら、そのまま調査を続けられます。

CLIのあるフォルダーから、次のコマンドで開始・調査・停止を行ってください。

```powershell
.\GakumasState.exe diagnostics start '<ゲームのインストール先>'
.\GakumasState.exe inspect '<ゲームのインストール先>' --request query.json --output result.json
.\GakumasState.exe diagnostics stop '<ゲームのインストール先>'
```

受付状態は `diagnostics status` で確認でき、処理中の要求はCtrl+Cで取り消せます。ゲームを起動し直すと、診断は無効な状態に戻ります。

### 調査要求

例えば、現在の画面の `_model` を調べる `query.json` は次の形です。

```json
{
  "root": "current",
  "path": [{ "field": "_model" }],
  "depth": 1,
  "includeMetadata": true
}
```

| 項目 | 指定内容 |
| --- | --- |
| `root` | `roots` (起点一覧)、`scene`、`current`、`previous`、`parent`、`navigation`、`overlay`、`type` |
| `rootIndex` | `parent` は現在の画面に近い順、`navigation` は一覧に記録された順。いずれも0始まり |
| `type` | `root: "type"` の場合、`assembly`・`namespace`・`name` で型を指定。静的フィールドを読める |
| `path` | `{"field":"名前"}`、`{"index":0}`、`{"getter":"プロパティ名"}` を順にたどる |
| `depth` | 選択した値から展開する深さ。0〜8、既定値1 |
| `offset` / `count` | 配列・リストで展開する範囲。0始まり、既定値は先頭から32件、最大128件 |
| `includeMetadata` | 選択した型のフィールド・プロパティ・メソッドの定義も取得。既定値 `true` |

静的フィールドから調べる場合の例です。

```json
{
  "root": "type",
  "type": {
    "assembly": "Assembly-CSharp.dll",
    "namespace": "Campus.Common.User",
    "name": "UserDataManager"
  },
  "path": [
    { "field": "_instance" },
    { "field": "_apiResponseCacheData" }
  ],
  "depth": 1
}
```

フィールド名には内部の名前をそのまま指定してください。要素を展開できるのは配列、`List<T>`、`RepeatedField<T>` で、その他のコレクションはフィールドと型の定義を調べる形になります。

プロパティの一覧を取得するだけならgetterは実行されず、`getter` を明示した場合に限って引数なしのgetterが呼び出されます。getterにも副作用があり得る点には注意してください。値の書き換えや任意のメソッド実行には対応していません。

C#からは `GakumasGameState.Diagnostics.DiagnosticsClient` の `StartAsync()`・`InspectAsync(query)`・`StopAsync()` を使えます。

### 結果と制限

結果には、`value` に値と展開したフィールド、`members` に型の定義、`before` / `after` に画面情報が入っています。`null`・フィールド未検出・未対応の型・getterの例外は別々の状態として記録され、0・false・空文字列は値を変えずに保存されます。

調査対象のオブジェクトは要求ごとに起点から取り直す仕組みで、前回の参照を次の要求へ持ち越すことはありません。取得中に画面が変わった場合や上限に達した場合は、その内容が `issues` に記録され、`status` は `partial` になります。

探索の上限は1,024ノード、型の定義1,024件、1文字列32,768文字、文字情報の合計262,144文字、50ミリ秒に設定されています。ただし、実行中のネイティブ呼び出しは強制中断できないため、50ミリ秒が厳密な実行時間の上限になるわけではありません。要求は10秒で失効します。

受付状態やスレッド情報は、Probeの隣にある `diagnostics-status.json` でも確認できます。診断ファイルにはプレイヤー情報が含まれる場合があるため、共有前に内容を確認してください。

## UIの構造を調べる

診断を開始した状態で次のコマンドを実行すると、画面のテキストやUnityオブジェクトの階層を1回取得できます。

```powershell
.\GakumasState.exe ui-dump '<ゲームのインストール先>' --output ui-dump.json
```

`--output` を省くと結果は標準出力へ表示され、`--include-inactive` を付けると非アクティブなオブジェクトも取得対象になります。

`nodes` に入るのは、名前、親ID、パス、アクティブ状態、コンポーネントとテキストです。テキストは整形や重複排除をせず、そのまま保存しています。ただし、`Selectable.interactable` と `CanvasGroup.alpha` の値だけで、実際の見え方やクリック可否まで判断することはできません。

取得の上限は6,000ノード、深さ24、1ノード128コンポーネント、1文字列32,768文字、文字情報の合計1,000,000文字、探索50ミリ秒です。上限に達した場合や画面が変わった場合も、`issues` にその内容を記録して、取得できた範囲を返すようにしています。UIの取得に必要な型がない場合でも、内部データの調査と通常の状態取得は引き続き利用できます。

## 画面遷移を記録する

ゲームを終了し、ProbeのDLLと同じフォルダーに必要な空ファイルを作ってから起動します。

| ファイル | 動作 |
| --- | --- |
| `trace-screen-transitions` | 125ミリ秒ごとに確認し、画面やローディングの変化を `screen-transitions.jsonl` に記録する |
| `refresh-on-transition` | ローディング終了などの通知で、通常の1秒ごとの取得に加えて再取得する |

`trace-screen-transitions` では、対象メソッドの呼び出しも記録されます。診断用フックが登録されるのは、空ファイルで有効にした場合だけです。元のゲーム処理を実行してから記録・再取得を行うようにしています。

実装は [ScreenTransitionTrace.cs](../src/GakumasIl2CppProbe/ScreenTransitionTrace.cs) と [TransitionCallbackTrace.cs](../src/GakumasIl2CppProbe/TransitionCallbackTrace.cs) にあります。
