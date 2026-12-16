# Gakumas Stateの仕組み

[English](architecture.md) | 日本語

Gakumas Stateは、ゲーム内で状態を取得する読み取りDLLと、その結果をゲーム外で使うC#ライブラリで構成されています。CLI・TUIやGakumas RPC DMMは、このC#ライブラリを通じて取得結果を利用しています。

導入方法は [README](../README.ja.md)、ビルドや調査の手順は [開発・保守ガイド](maintenance.ja.md) を参照してください。

## データの流れ

ゲーム内の読み取りDLL (**Probe**) がオブジェクトから情報を取得して最新の状態を `probe-result.json` に保存し、そのファイルをゲーム外のアプリが `GameStateReader` で読む仕組みです。

```mermaid
flowchart TB
    Game["ゲーム内のオブジェクト"] --> Probe["読み取りDLL (Probe)"]
    Probe --> JSON["probe-result.json"]
    JSON --> Reader["C#ライブラリ (GameStateReader)"]
    Reader --> CLI["StateのCLI・TUI"]
    Reader --> RPC["Gakumas RPC DMM"]
```

ゲーム内の情報取得と、取得後の画面分類・データ変換は処理を分けています。Discordへの表示内容はRPC側で決めていて、必要な読み取りファイルもRPCに同梱されているため、StateのCLI・TUIを起動しておく必要はありません。

| プロジェクト | 役割 |
| --- | --- |
| [GakumasIl2CppProbe](../src/GakumasIl2CppProbe/) | ゲーム内の情報取得とJSONの保存 |
| [GakumasGameState](../src/GakumasGameState/) | ゲームの起動確認、JSONの読み取り、画面分類、更新の監視 |
| [GakumasState](../src/GakumasState/) | 取得結果を表示するCLI・TUI |
| [GakumasInstallation](../src/GakumasInstallation/) | StateとRPCで共用するインストール処理 |
| [GakumasStateSetup](../src/GakumasStateSetup/) | Stateのセットアップ |
| [GakumasStateLocalization](../src/GakumasStateLocalization/) | セットアップとTUIの翻訳・言語設定 |

## ゲーム内での読み取り

ゲーム起動時には **Unity Doorstop** が、ゲームフォルダーの `doorstop_config.ini` に指定されたDLLと.NETランタイムのパスを使ってProbeを読み込みます。Probeは同梱の.NET 10ランタイムで動作しますが、ゲーム外のアプリには別途インストールした.NET 10が必要です。

Probeではゲームが使うIL2CPPのAPIを通じて、型・フィールド・プロパティを名前で探しています。初期化の処理は [Entrypoint.cs](../src/GakumasIl2CppProbe/Entrypoint.cs)、定期読み取りは [StateReader.cs](../src/GakumasIl2CppProbe/StateReader.cs) にあります。

通常の読み取りは、初期化後に4秒待ってから1秒ごとに行われます。JSONは内容の変化時に保存し、変化がなくても5秒ごとに保存する仕組みです。一時ファイルへの書き込みを終えてから置き換えることで、外部のアプリが書きかけのJSONを読むのを防いでいます。

ゲーム終了時の読み取りを制御するため、状態取得の開始前に、同梱のDobbyで `il2cpp_shutdown` の終了通知を受け取る処理を登録しています。終了通知後は新しい読み取りを止めて待機中の処理を取り消し、実行中の読み取りが終わるのを待ってからゲーム本来の終了処理へ進みます。この通知を登録できなければ状態取得は開始されません。実装は [RuntimeHooks.cs](../src/GakumasIl2CppProbe/RuntimeHooks.cs) と [ReaderLifetime.cs](../src/GakumasIl2CppProbe/ReaderLifetime.cs) にあります。

JSONはProbeのDLLと同じフォルダーに保存され、`GameStateReader` は `doorstop_config.ini` の `target_assembly` からその保存先を調べています。

ゲームの更新で型名や構造が変わると、取得できなくなる項目があります。また、起動時に必要なモジュールやIL2CPPの実行環境を取得できなかった場合は、結果を記録したうえで初期化を終了し、自動でのやり直しは行わない仕様です。

## ライブラリから使う

`Read()` は最新の状態を1回読むメソッド、`WatchAsync()` は継続して更新を受け取るためのメソッドです。後者はファイル変更時に読み直すほか、通知がなくても1秒ごとにゲームの終了や更新停止を確認しています。同じ内容が繰り返し返る場合もあるので、表示や送信の更新が必要かどうかは呼び出し側で判断してください。

```csharp
using GakumasGameState;

var reader = new GameStateReader(gamePath);
var result = reader.Read();

if (result.Status == GameStateReadStatus.Ready)
{
    Console.WriteLine(result.State?.Screen?.Title);
}
```

主な型は [GameState.cs](../src/GakumasGameState/GameState.cs) にあります。

| 型 | 内容 |
| --- | --- |
| `GameStateReadResult` | 読み取り状態、ゲームの起動時刻、ローディング状態、取得結果 |
| `GameState` | シーン、画面、プロデュース進行、ライブ情報 |
| `GameScreen` | 画面の種類・見出し・階層と、機能ごとの情報 |
| `ProduceProgress` | シナリオ、難易度、進行段階、行動、試験ラウンド、次の試験 |
| `TopsProgress` | TOPSのタイトル、アイドル、現在のセクション、画面に表示する段階名 |
| `StoryPlayback` / `LivePlayback` など | 再生対象、位置、長さ、再生状態 |

### 読み取り状態

`GameStateReadResult.Status` は、ゲームの起動状態とProbeの出力から決まります。判定は [GameStateReader.cs](../src/GakumasGameState/GameStateReader.cs) にあります。

| 状態 | 意味 |
| --- | --- |
| `Ready` | シーンを取得できた |
| `Starting` | 起動直後の出力待ち、またはProbeの初期化中 |
| `NotRunning` | 指定したインストール先のゲームが起動していない |
| `ProcessUnavailable` | プロセス情報を読めず、起動状態を確認できない |
| `ProbeUnavailable` | Probeの設定・DLL・出力を利用できない |
| `Stale` | 今回のゲーム起動後の出力が15秒を超えて更新されていない |
| `ReadFailed` | 設定やJSONを読み取れない、またはJSONを解釈できない |
| `SceneUnavailable` | Probeは初期化済みだが、現在のシーンを取得できない |

出力がない場合や、前回のゲーム起動時のファイルが残っている場合は、起動から15秒以内なら `Starting`、それ以降は `ProbeUnavailable` です。

**`Ready` でも、すべての項目が取得できたとは限りません。** 必要な項目に値が入っているかも確認してください。`null` は未取得を表し、0・`false`・空配列とは区別されます。また、ProbeのJSONと公開モデルは構造が異なるため、アプリから取得結果を使う場合は公開APIを通してください。

## 取得データの意味

### 画面の種類・階層・見出し

**Presenter** は、ゲーム内で画面を管理するオブジェクトです。Probeでは現在のPresenterと、その親子関係や遷移履歴を記録していて、ゲームモードと組み合わせて画面の種類を分類しています。

たとえばカード詳細は、プロデュース準備と育成画面で共通の画面が使われています。用途を区別するために開き元を確認し、別機能へ移った後は古い開き元を分類に使わないようにしています。

| 項目 | 意味 |
| --- | --- |
| `Screen.Kind` | Stateが分類した画面の種類 |
| `Screen.Path` | 現在の画面までのPresenterの親子関係 |
| `Screen.NavigationStack` | 開き元の判定に使う遷移情報 |
| `Screen.Title` | ページの見出し |
| `Screen.TopsTitle` | TOPSの子画面にも引き継ぐ見出し |
| `Screen.TopsPageTitle` | 子画面にも引き継ぐTOPSの編成・ランキングページの見出し |
| `Screen.Overlay` | ページに重なっているモーダルなどの情報 |
| `Screen.ForegroundTitle` | モーダルがあればその見出し、なければページの見出し |

Presenterの階層と遷移履歴は、Unityの表示オブジェクトの階層とは別の情報です。画面分類は [ScreenCatalog.cs](../src/GakumasGameState/ScreenCatalog.cs)、Probeと共有するTOPSの画面定義は [TopsScreenCatalog.cs](../src/GakumasGameState/TopsScreenCatalog.cs)、遷移履歴を使う範囲の判定は [NavigationScope.cs](../src/GakumasGameState/NavigationScope.cs) にあります。

### プロデュースとリプレイ

プロデュース中に取得できるのは、シナリオ・難易度・担当アイドル・進行段階・次の試験までの残り期間などです。進行が週単位か日単位かは、シナリオに応じて扱っています。

通常のプロデュース進行と試験のリプレイは、取得データを分けて扱っています。試験用のPresenterはコンテストや研修でも共用されているので、型名だけでプロデュース中とは判定せず、リプレイにも自分の進行中のデータを流用しない構成です。

取得処理は [ProgressReader.cs](../src/GakumasIl2CppProbe/ProgressReader.cs) にあります。進行情報を取得できなくても、シーンや画面の情報は利用できる場合があります。

### 名前と再生情報

名前・曲名・クレジットは、画面に表示される文字列とマスターデータの登録名を区別しています。たとえば曲名の `DisplayedTitle` は画面の表記、`MasterTitle` はマスターデータの登録名です。表示文字列が取れない場合も、登録名を画面の表記と同じものとして扱わないでください。

イベントページの名前はゲーム内データから取得して子画面にも引き継ぎますが、別機能への移動で継承が終わり、特定できない場合は `null` となります。コミュ再生中に使うイベント名は、そのコミュが属するグループから取得しています。背後のイベントページ名で補うと別のイベント名になるため、ここでは補完しないようにしています。

再生位置・長さ・速度・進行の中断は、各プレイヤーから取得する情報です。ライブの中断状態にはスキップ確認なども含まれるため、通常の一時停止ボタンがあるという意味ではありません。

| 対象 | 取得処理 |
| --- | --- |
| ライブと再生待ち画面 | [LiveReader.cs](../src/GakumasIl2CppProbe/LiveReader.cs) |
| コミュ | [StoryProgressReader.cs](../src/GakumasIl2CppProbe/StoryProgressReader.cs) |
| ミュージック | [MusicPlayerReader.cs](../src/GakumasIl2CppProbe/MusicPlayerReader.cs) |
| メディア動画 | [MediaReader.cs](../src/GakumasIl2CppProbe/MediaReader.cs) |

## StateとRPCの共有インストール

StateとRPCはアプリの実行ファイルを別々に保存し、ゲーム内のProbeとローダーを共用する構成です。片方だけをアンインストールしても、もう片方が必要とする共有ファイルは残るようになっています。

```text
<ゲームのインストール先>/
  winhttp.dll
  doorstop_config.ini
  GakumasState/
    installation.json
    runtime/<runtimeId>/
    products/
      state/releases/<id>/
      rpc/releases/<id>/
```

`installation.json` には、使用中の共有ファイルとインストール済み製品が記録されています。ファイルを更新する前にはゲームと関連アプリの終了を確認し、同じゲームに対する複数のセットアップ操作が重ならないようにしています。途中で失敗した場合も、同じパッケージで操作を再開できます。

両製品のアンインストールが済むと、共有ファイルと `winhttp.dll`、`doorstop_config.ini` も削除されます。実装は [Installation.cs](../src/GakumasInstallation/Installation.cs)、配布時の互換性の扱いは [読み取りDLLの更新](maintenance.ja.md#読み取りdllの更新) を参照してください。

## 診断の仕組み

診断は通常の状態取得や画面分類から独立した機能で、ゲームを起動したまま開始・停止できます。内部オブジェクトの調査とUnity UIの取得には、共通の要求受付と主スレッドでの実行処理を使っています。具体的な [使い方](maintenance.ja.md#内部データを調べる) は開発・保守ガイドを参照してください。

診断を明示的に開始すると、Dobbyで `UnitySynchronizationContext.Exec` の通知が登録され、元のゲーム処理の実行後にUnityの主スレッドで読み取りが行われます。通常の読み取りと競合した場合は次のフレームへ回すことで、主スレッドをロック待ちで止めないようにしています。JSONへの変換と保存は主スレッドの外で行う構成です。

要求ID・起動セッション・有効化ごとのIDを照合し、古い要求や結果が混ざるのを防いでいます。停止時には待機中の要求が取り消され、再開時も通知が二重に登録されない仕組みです。ゲーム終了時の制御は、通常の状態取得と共通になっています。

要求処理は [DiagnosticsHost.cs](../src/GakumasIl2CppProbe/DiagnosticsHost.cs)、内部オブジェクトの読み取りは [ObjectInspector.cs](../src/GakumasIl2CppProbe/ObjectInspector.cs)、外部アプリからの操作は [DiagnosticsClient.cs](../src/GakumasGameState/DiagnosticsClient.cs) にあります。
