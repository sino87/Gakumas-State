# Gakumas Stateの仕組み

[English](architecture.md) | 日本語

Gakumas Stateは、DMM版『学園アイドルマスター』から、表示中の画面、プロデュースの進行状況、動画や音楽の再生状況を取得する。取得した情報はC#のライブラリから利用でき、付属のTUIでも確認できる。Gakumas RPC DMMもこのライブラリを使っている。

この文書では、ゲームの状態を取得し、利用するアプリへ渡すまでの仕組みを説明する。ビルドと配布の手順は [ビルドとリリース](maintenance.ja.md) を参照。

## 全体構成

ゲームの状態を読み取るDLLをProbeと呼ぶ。Probeはゲームプロセス内で動作し、取得した情報をJSONファイルへ書き出す。ゲーム外のアプリは、`GameStateReader` を使ってこのファイルを読み込む。

```mermaid
flowchart LR
    subgraph Game[ゲームプロセス]
        Doorstop[Unity Doorstop] --> Probe[GakumasIl2CppProbe]
        Objects[IL2CPPのゲーム内オブジェクト] --> Probe
    end
    Probe --> Snapshot[probe-result.json]
    Snapshot --> Reader[GakumasGameState]
    Reader --> TUI[StateのCLI・TUI]
    Reader --> RPC[Gakumas RPC DMM]
```

| プロジェクト | 役割 |
| --- | --- |
| [`GakumasIl2CppProbe`](../src/GakumasIl2CppProbe/) | ゲームプロセス内でIL2CPPのAPIを呼び出し、取得した状態をJSONへ書き出す |
| [`GakumasGameState`](../src/GakumasGameState/) | ゲーム外のアプリから使うライブラリ。ゲームの起動確認、JSONの読み取り、画面の分類、状態の監視を行う |
| [`GakumasState`](../src/GakumasState/) | CLI・TUIとして動作し、取得結果や診断情報を表示する |
| [`GakumasInstallation`](../src/GakumasInstallation/) | ファイルの配置・検証・削除を行う。StateとRPCのセットアップで共用する |
| [`GakumasStateSetup`](../src/GakumasStateSetup/) | Stateのセットアップ画面を表示し、`GakumasInstallation` の処理を呼び出す |
| [`GakumasStateLocalization`](../src/GakumasStateLocalization/) | セットアップとTUIの表示文や言語設定を管理する |

RPCは `GakumasGameState` を使ってJSONを読み込む。RPCの配布物にもProbeとローダーを含むので、RPCを使うためにStateのCLIやTUIを起動する必要はない。

## ゲーム起動時にProbeを読み込む

セットアップ時に、ゲームフォルダへ `winhttp.dll` と `doorstop_config.ini` を配置する。設定ファイルには、ProbeのDLLと、ゲームプロセス内で使うCoreCLRのパスを書き込む。ゲームが起動すると、Unity Doorstopがこの設定に従ってProbeを読み込み、`Doorstop.Entrypoint.Start()` を呼び出す。

Probeのビルド対象は `net10.0`・x64で、同梱したMicrosoft公式の.NET 10ランタイム上で動作する。ゲーム外で動く読み取りライブラリとCLIも.NET 10を使う。Probeと外部アプリはJSONファイルを介してデータをやり取りする。

[`Entrypoint.cs`](../src/GakumasIl2CppProbe/Entrypoint.cs) では、次の順で初期化する。

1. 読み込まれている `GameAssembly.dll` とIL2CPPのドメインを確認する。
2. IL2CPPのアセンブリ一覧から `Assembly-CSharp.dll` のイメージを探す。
3. シーン、画面レイヤー、ローディング、プロデュースの進行状況、各種マスターデータを取得するためのフィールドやgetterを探す。
4. 初期化の結果をJSONへ書き出し、状態を定期的に取得するタスクを開始する。

ゲーム内の型・フィールド・メソッドを名前で探すため、ゲームの更新で名前や構造が変わると、一部の情報を取得できなくなることがある。値の読み取りには `il2cpp_field_get_value_object`、getterの呼び出しには `il2cpp_runtime_invoke` などを使う。バックグラウンドで読み取る際は、必要に応じてスレッドをIL2CPPのドメインにアタッチし、読み取り後にデタッチする。

`Start()` は一度だけ実行される。初期化時にモジュールやドメインを確認できなかった場合は、その結果をJSONへ書き出して終了する。`Start()` 内で初期化をやり直す処理はない。

## 取得する情報と取得方法

### シーンと画面

[`SceneReader.cs`](../src/GakumasIl2CppProbe/SceneReader.cs) では、`AndroidBackKey` が保持するScenePresenterから現在のシーンを調べる。取得できなければ、撮影シーンのインスタンスも確認する。

通常の画面では、[`OutGameScreenReader.cs`](../src/GakumasIl2CppProbe/OutGameScreenReader.cs) がシーンの `_children` をたどり、前面にある画面のPresenterと、その親にあたる画面を調べる。探索は深さ12まで、ナビゲーションスタックは128要素までに制限している。

画面を識別するには、どこから開いたかも必要になる。たとえば同じカード詳細画面でも、プロデュース準備から開く場合と育成画面から開く場合では用途が異なる。そのため、現在の画面と、そこに至る遷移経路の両方を記録する。

| データ | 表すもの |
| --- | --- |
| `ScenePresenter` / `InGameMode` | 現在のシーンと、プロデュース・コンテストなどのゲームモード |
| `Screen.Presenter` / `Path` | 前面の画面を表すPresenterと、親から子へたどった画面の階層 |
| `NavigationStack` | 画面の用途を判定するための遷移情報 |
| `NavigationHomePage` / `NavigationCharacterId` | 遷移元のホームタブやキャラクター |
| `Title` / `Overlay` | 画面の見出しと、その上に重なる表示の情報 |

[`NavigationScope.cs`](../src/GakumasGameState/NavigationScope.cs) は、遷移情報のうち、現在の画面の判定に使う範囲を決める。ホームやコミュなどの画面を区切りとして、それ以降の情報を使う。このファイルと [`ScreenIds.cs`](../src/GakumasGameState/ScreenIds.cs) は、Probeと外部ライブラリの両方で同じソースを使ってビルドする。

### プロデュースの進行状況

[`ProgressReader.cs`](../src/GakumasIl2CppProbe/ProgressReader.cs) は `UserDataManager` の進行データを読み取り、シナリオ、難易度、担当キャラクター、現在の進行段階、週・日、試験名、次の試験までの残り期間などを取得する。

進行データを取得するのは、ゲームモードがプロデュースで、試験リプレイを再生していないときに限る。`ProduceScenePresenter` はコンテスト・セミナー・タワーでも使われるため、Presenter名に加えてゲームモードを確認する。

進行データを取得できなくても、シーンを取得できていれば `GameStateReader` は `Ready` を返すことがある。この場合の `Progress` は `null` になるので、利用するアプリでは `Ready` かどうかに加えて、必要な項目に値があるかも確認する。

### 再生状況と名前

ライブ、コミュ、音楽、メディア動画の再生位置・長さ・停止状態などは、それぞれのモデルやプレイヤーから取得する。

| 対象 | 主な実装 |
| --- | --- |
| ライブと開始待ち画面 | [`LiveReader.cs`](../src/GakumasIl2CppProbe/LiveReader.cs) |
| コミュのタイムライン | [`StoryProgressReader.cs`](../src/GakumasIl2CppProbe/StoryProgressReader.cs) |
| 音楽プレイヤー | [`MusicPlayerReader.cs`](../src/GakumasIl2CppProbe/MusicPlayerReader.cs) |
| メディア画面・動画 | [`MediaReader.cs`](../src/GakumasIl2CppProbe/MediaReader.cs) |

キャラクター名や曲名は、[`MasterReader.cs`](../src/GakumasIl2CppProbe/MasterReader.cs) がゲーム内のマスターデータから取得する。画面上の表示から取得した曲名は、別のフィールドに保存する。`MasterTitle` はマスターデータの曲名、`DisplayedTitle` は画面に表示されている曲名を表す。

イベントコミュのイベント名は、再生元のコミュ一覧のモデルから取得する。通常の一覧とユニットイベントの一覧ではモデルが異なるため、それぞれのコミュグループを読む。再生中のコミュIDがそのグループに含まれることを確認し、確認できなければ親イベントページの名前で補わない。

取得できなかった項目には `null` が入ることがある。利用するアプリでは、値が不明な状態を `false` や0と区別する。たとえば再生位置の `null` は未取得を表し、0秒とは意味が異なる。

## JSONの書き出しと更新間隔

[`StateReader.cs`](../src/GakumasIl2CppProbe/StateReader.cs) は、タスクを開始してから4秒待った後、通常は1秒ごとに状態を取得する。取得した情報は、[`Entrypoint.cs`](../src/GakumasIl2CppProbe/Entrypoint.cs) の `Publish()` が次の条件で書き出す。

- 内容が変わった場合は、新しいJSONを書き出す。
- 内容が同じ場合も、前回の書き出しから5秒以上経過したら更新する。
- `probe-result.json.tmp` を書き終えてから `probe-result.json` に置き換える。

同じ内容でも定期的に書き直すことで、画面に変化がないときも、ファイルの更新日時からProbeが動いているかを確認できる。JSONファイルには常に最新の状態を1件だけ保存する。

JSONファイルは、環境変数 `DOORSTOP_INVOKE_DLL_PATH` に指定されたProbeのDLLと同じフォルダへ保存する。`GameStateReader` は `doorstop_config.ini` の `target_assembly` からDLLのパスを読み、そのフォルダのJSONファイルを開く。

Probeが出力するJSONには、`probe`、`sceneProbe`、`scenePresenter`、`screen`、`progress`、`live`、`loading` などが含まれる。`GameStateReader` はこれを読み込み、公開APIの戻り値である `GameStateReadResult` に変換するため、両者のデータ構造は異なる。CLIが読み取り結果をJSONで出力する際は、列挙値をcamelCaseの文字列に変換する。

## 状態の読み取りと更新の監視

[`GameProcess.cs`](../src/GakumasGameState/GameProcess.cs) は、起動中の `gakumas` プロセスから、指定したゲームフォルダの実行ファイルとパスが一致するものを探す。一致したプロセスの起動時刻とJSONファイルの更新日時をもとに、[`GameStateReader.cs`](../src/GakumasGameState/GameStateReader.cs) が読み取り結果を判定する。

実行ファイルのパスは、[`ProcessExecutable.cs`](../src/Shared/ProcessExecutable.cs) の `QueryFullProcessImageName` で取得する。この処理はセットアップの終了判定でも共用し、`Process.MainModule` を取得できないゲームも確認できるようにしている。

| `GameStateReadStatus` | 意味 |
| --- | --- |
| `NotRunning` | 対象のゲームは見つからなかった。プロセス情報の読み取りエラーもなかった |
| `ProcessUnavailable` | プロセス情報を読み取れないものがあり、対象のゲームが起動しているか確認できなかった |
| `ProbeUnavailable` | Probeの設定・DLL・出力に問題がある、またはProbeが利用可能な結果を返していない |
| `Starting` | 起動直後の出力待ち、またはProbeの初期化中 |
| `Stale` | ゲーム起動後に出力されたJSONが、15秒を超えて更新されていない |
| `ReadFailed` | 設定やJSONを読み取れない、またはJSONを解釈できない |
| `SceneUnavailable` | Probeは初期化済みだが、現在のScenePresenterを取得できない |
| `Ready` | ScenePresenterを取得し、`GameState` を作成できた |

JSONファイルがない場合や、前回のゲーム起動時のファイルが残っている場合は、起動から15秒以内なら `Starting`、それ以降なら `ProbeUnavailable` を返す。前回のファイルかどうかは、更新日時が今回のゲーム起動時刻より前かどうかで判定する。

`Read()` は、呼び出した時点の状態を1回読み取る。`WatchAsync()` は `FileSystemWatcher` でファイルの作成・変更・名前変更を検知するたびに読み直す。通知が来ない場合も1秒ごとに読み直すので、ゲームの終了やProbeの更新停止を検出できる。通知を受けるChannelの容量は1件とし、短時間に複数の通知が来ても、再読込の要求をため込まない。

`WatchAsync()` は、前回と同じ内容を返すこともある。表示や送信の更新を省くかどうかは、利用するアプリで判断する。

## 公開モデルとCLI・TUI

ゲームの状態を表す主な型は、[`GameState.cs`](../src/GakumasGameState/GameState.cs) に定義している。

| 型 | 表す情報 |
| --- | --- |
| `GameStateReadResult` | 読み取りの成否、ゲームの起動時刻、ローディングの状態、取得した `GameState` |
| `GameState` | シーン、画面、プロデュースの進行状況、ライブの再生状況 |
| `GameScreen` | 画面名、遷移経路、見出し、画面ごとの詳細情報 |
| `ProduceProgress` | 進行段階、実行中の行動、シナリオ、次の試験など |
| `StoryPlayback` / `LivePlayback` など | 再生対象、タイトル、位置、長さ、再生状態など |

`SceneKind`、`Screen.Kind`、`MenuSection` は、Presenter名、ゲームモード、遷移情報をもとに決める。[`ScreenCatalog.cs`](../src/GakumasGameState/ScreenCatalog.cs) と [`GameMenu.cs`](../src/GakumasGameState/GameMenu.cs) に画面の分類処理がある。たとえばホームでは同じPresenterを使っていてもタブごとに分類を変え、試験画面ではリプレイやタワーの情報も確認して種類を決める。

CLIの処理は [`Program.cs`](../src/GakumasState/Program.cs) にある。`GakumasState.exe` のあるフォルダで、次のように実行する。

```powershell
.\GakumasState.exe state '<ゲームのインストール先>'
.\GakumasState.exe doctor '<ゲームのインストール先>'
.\GakumasState.exe watch '<ゲームのインストール先>'
.\GakumasState.exe tui '<ゲームのインストール先>'
```

`state` は読み取り結果を1件出力する。`doctor` はProbeの設定、DLLとJSONのパス、JSONの更新日時などを出力する。

`watch` は画面や遷移情報、ローディング状態などに変化があったときに出力する。記録する項目は [`ScreenObservation`](../src/GakumasState/ScreenObservation.cs) で選んでおり、再生位置などの全データを記録するわけではない。TUIの表示処理は [`TerminalView.cs`](../src/GakumasState/TerminalView.cs) にある。

## StateとRPCで共有するファイル

ファイルの配置と更新は [`Installation.cs`](../src/GakumasInstallation/Installation.cs)、配布パッケージの検証は [`ReleasePackage.cs`](../src/GakumasInstallation/ReleasePackage.cs) で行う。インストール後のゲームフォルダは、次の構成になる。

```text
<ゲームのインストール先>/
  gakumas.exe
  winhttp.dll
  doorstop_config.ini
  GakumasState/
    installation.json
    runtime/<runtimeId>/
      probe/GakumasIl2CppProbe.dll
      probe/probe-result.json
      loader/...
    products/
      state/releases/<id>/cli/...
      rpc/releases/<id>/bridge/...
```

`runtime` には両製品で共用するProbeとローダーを置き、`products` にはStateとRPCの実行ファイルを分けて置く。`installation.json` には、使用中の共有ファイル、インストール済みの製品、完了していないインストールや削除の情報を記録する。

製品のライセンス資料は `cli/` または `bridge/`、共有部分の資料は `loader/` に置く。Doorstopの対応ソースも共有部分に含め、ライセンス資料を含む全ファイルをマニフェストのSHA-256で検証する。配布ZIPの直下に置くライセンス資料は、製品側に保存する同じ資料と照合する。

インストールは次の順で進む。

1. 配布パッケージのファイル一覧とSHA-256を検証し、同じゲームへのインストール処理が重ならないようロックを取得する。
2. ゲームと関連アプリが終了していることを確認し、使用する共有ファイルを決める。
3. これからインストールする内容を `Pending` に記録し、製品のファイルと必要な共有ファイルをコピーする。
4. Doorstopの設定を切り替え、製品固有の登録処理を行う。
5. インストールの完了を記録し、不要になった古いファイルを削除する。

終了が必要なアプリが起動していれば、そのアプリ名をすべて表示する。同名でも別のインストール先のアプリは対象に含めず、実行ファイルの場所を確認できない場合は、確認できなかったアプリ名を表示して操作を中止する。

途中で失敗した場合も記録は残るため、同じパッケージを使って再開できる。失敗時にインストール前の状態へ一括で戻す処理はない。パスの検証と、一時ファイルを使った書き込みは [`InstallFiles.cs`](../src/GakumasInstallation/InstallFiles.cs) で行う。

### 使用する読み取りDLLの選択

| マニフェストの値 | 用途 |
| --- | --- |
| `Version` / `Id` | 製品のバージョンと、配布パッケージを識別するID |
| `RuntimeVersion` | 共有ファイルのバージョン。Probeのアセンブリバージョンを使う |
| `RuntimeId` | 共有ファイル一式を識別するID。バージョン、`ReaderContract`、ファイルのパスとハッシュから計算する |
| `ReaderContract` | 読み取りデータの互換性を管理する番号 |

インストール済みの共有ファイルとパッケージを比較し、次の条件で使用するものを決める。

- `ReaderContract` が同じで、パッケージ内の共有ファイルのほうが古い場合は、インストール済みのものを検証して使う。
- `RuntimeVersion` が同じでも `RuntimeId` が異なる場合は、もう一方の製品もインストールされていれば、競合として処理を中止する。
- `ReaderContract` が異なる場合は、もう一方の製品がインストールされておらず、パッケージ内の共有ファイルのほうが新しいときだけ切り替える。

アンインストールでは、対象製品のフォルダを削除する。StateかRPCのどちらかがインストールされたままなら、共有ファイルは残す。両方がアンインストールされた時点で、`winhttp.dll`、`doorstop_config.ini`、`GakumasState` フォルダも削除する。

## 画面遷移の調査機能

Probeのフォルダに次のファイルを置くと、画面遷移の記録や、遷移時の再取得を有効にできる。

| ファイル | 動作 |
| --- | --- |
| `trace-screen-transitions` | 125ミリ秒ごとに画面やローディングの状態を確認し、変化があれば `screen-transitions.jsonl` に記録する |
| `refresh-on-transition` | `dobby.dll` がある場合に対象メソッドをフックし、ローディング終了などをきっかけに状態の再取得を要求する |

Probeは初期化時に、これらのファイルがあるかを確認する。`trace-screen-transitions` と `dobby.dll` が両方あれば、対象メソッドが呼ばれた際のコールバックも記録する。フックしたメソッドでは、元の処理を実行してから、記録や再取得の要求を行う。実装は [`ScreenTransitionTrace.cs`](../src/GakumasIl2CppProbe/ScreenTransitionTrace.cs) と [`TransitionCallbackTrace.cs`](../src/GakumasIl2CppProbe/TransitionCallbackTrace.cs) にある。

通常の配布ビルドにはDobbyを含めず、RPCのビルドで `-IncludeTransitionDiagnostics` を指定した場合に追加する。これらの機能を有効にしても、通常の1秒ごとの取得処理は続ける。

## 機能を追加・修正するとき

取得する画面や項目を追加するときは、次の順で実装と確認を進める。

1. ゲーム内の型名・フィールド・getterを確認し、Probeの該当する `*Reader.cs` で取得してJSONへ書き出す。
2. `GakumasGameState` のモデルへ項目を追加し、`GameStateReader` で受け取る。
3. 分類が必要なら `ScreenIds`、`ScreenCatalog`、`GameMenu` を更新する。
4. CLI・TUIで取得した値を確認し、RPCで使う場合はRPC側にも表示処理を追加する。

修正後は `state` で取得した値と画面の分類を確認し、`watch` で画面を切り替えたときの変化を確認する。ゲーム更新後に不具合が出たら、`doctor` の出力と `probe-result.json` の内容を確認する。Probeが情報を取得できていないのか、取得後の読み込みや画面分類に問題があるのかを切り分ける。

読み取りDLLの配布バージョンやデータ互換性を変える場合の手順は、[読み取りDLLの更新](maintenance.ja.md#読み取りdllの更新) を参照。
