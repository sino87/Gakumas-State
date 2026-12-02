# Gakumas Stateの仕組み

[English](architecture.md) | 日本語

Gakumas Stateは、ゲーム内で状態を取得する読み取りDLLと、その結果をゲーム外で使うC#ライブラリで構成されています。CLI・TUIとGakumas RPC DMMは、このライブラリを使います。

導入方法は [README](../README.ja.md)、ビルドや調査の手順は [開発・保守ガイド](maintenance.ja.md) を参照してください。

## データの流れ

読み取りDLLを **Probe** と呼びます。Probeはゲーム内のオブジェクトから情報を取得し、最新の状態を `probe-result.json` に保存します。ゲーム外のアプリは `GameStateReader` でこのファイルを読みます。

```mermaid
flowchart TB
    Game["ゲーム内のオブジェクト"] --> Probe["読み取りDLL (Probe)"]
    Probe --> JSON["probe-result.json"]
    JSON --> Reader["C#ライブラリ (GameStateReader)"]
    Reader --> CLI["StateのCLI・TUI"]
    Reader --> RPC["Gakumas RPC DMM"]
```

ゲームから情報を取得する処理と、取得後の画面分類やデータ変換は分かれています。Discordに何を表示するかはRPCが決めます。RPCには読み取りに必要なファイルを同梱しているため、StateのCLI・TUIを動かす必要はありません。

| プロジェクト | 役割 |
| --- | --- |
| [GakumasIl2CppProbe](../src/GakumasIl2CppProbe/) | ゲーム内の情報取得とJSONの保存 |
| [GakumasGameState](../src/GakumasGameState/) | ゲームの起動確認、JSONの読み取り、画面分類、更新の監視 |
| [GakumasState](../src/GakumasState/) | 取得結果を表示するCLI・TUI |
| [GakumasInstallation](../src/GakumasInstallation/) | StateとRPCで共用するインストール処理 |
| [GakumasStateSetup](../src/GakumasStateSetup/) | Stateのセットアップ |
| [GakumasStateLocalization](../src/GakumasStateLocalization/) | セットアップとTUIの翻訳・言語設定 |

## ゲーム内での読み取り

ゲーム起動時に **Unity Doorstop** がProbeを読み込みます。Doorstopは、ゲームフォルダーの `doorstop_config.ini` に書かれたDLLと.NETランタイムのパスを使います。Probeは同梱の.NET 10ランタイムで動作し、ゲーム外のアプリは別途インストールした.NET 10を使います。

Probeは、ゲームが使うIL2CPPのAPIを通じて、型・フィールド・プロパティを名前で探します。初期化の処理は [Entrypoint.cs](../src/GakumasIl2CppProbe/Entrypoint.cs)、定期読み取りは [StateReader.cs](../src/GakumasIl2CppProbe/StateReader.cs) にあります。

通常は初期化後に4秒待ち、1秒ごとに状態を取得します。内容が変わればJSONを保存し、変わらなくても5秒ごとに保存します。一時ファイルへの書き込みを終えてから置き換えるため、外部のアプリが書きかけのJSONを読むことを避けられます。

JSONの保存先はProbeのDLLと同じフォルダーです。`GameStateReader` は `doorstop_config.ini` の `target_assembly` から保存先を調べます。

ゲームの更新で型名や構造が変わると、取得できない項目が生じます。また、起動時に必要なモジュールやIL2CPPの実行環境を取得できなかった場合は、結果を記録して初期化を終了します。自動での初期化のやり直しは行いません。

## ライブラリから使う

`Read()` は最新の状態を1回読み、`WatchAsync()` は更新を継続して返します。`WatchAsync()` はファイル変更時に読み直し、通知がなくても1秒ごとにゲームの終了や更新停止を確認します。同じ内容を返すこともあるため、表示や送信を更新するかは呼び出し側で判断します。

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
| `ProduceProgress` | シナリオ、難易度、進行段階、行動、次の試験 |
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

**`Ready` でも、すべての項目が取得できたとは限りません。** 必要な項目の値も確認してください。`null` は未取得を表し、0・`false`・空配列とは区別します。Probeが保存するJSONと公開モデルは構造が異なるため、アプリからは公開APIを使います。

## 取得データの意味

### 画面の種類・階層・見出し

ゲーム内で画面を管理するオブジェクトを **Presenter** と呼びます。Probeは現在のPresenterと、その親子関係や遷移履歴を記録します。画面の種類は、それらとゲームモードを組み合わせて分類します。

たとえば同じカード詳細でも、プロデュース準備から開く場合と育成画面から開く場合では用途が違います。開き元を確認することで、共通の画面を区別できます。別機能へ移ったあとは、古い開き元を分類に使わないようにします。

| 項目 | 意味 |
| --- | --- |
| `Screen.Kind` | Stateが分類した画面の種類 |
| `Screen.Path` | 現在の画面までのPresenterの親子関係 |
| `Screen.NavigationStack` | 開き元の判定に使う遷移情報 |
| `Screen.Title` | ページの見出し |
| `Screen.Overlay` | ページに重なっているモーダルなどの情報 |
| `Screen.ForegroundTitle` | モーダルがあればその見出し、なければページの見出し |

Presenterの階層と遷移履歴は、Unityの表示オブジェクトの階層とは別の情報です。画面分類の実装は [ScreenCatalog.cs](../src/GakumasGameState/ScreenCatalog.cs)、遷移履歴を使う範囲の判定は [NavigationScope.cs](../src/GakumasGameState/NavigationScope.cs) にあります。

### プロデュースとリプレイ

プロデュースでは、シナリオ・難易度・担当アイドル・進行段階・次の試験までの残り期間などを取得します。週単位か日単位かはシナリオに従います。

通常のプロデュース進行と、試験のリプレイは別に扱います。同じ試験用のPresenterがコンテストや研修でも使われるため、型名だけでプロデュース中と判断しません。リプレイに自分の進行中のプロデュース情報を使うことも避けています。

取得処理は [ProgressReader.cs](../src/GakumasIl2CppProbe/ProgressReader.cs) にあります。進行情報を取得できなくても、シーンや画面の情報は利用できる場合があります。

### 名前と再生情報

名前・曲名・クレジットは、ゲームの表示文字列とマスターデータの登録名を区別します。曲名の `DisplayedTitle` は画面の表記、`MasterTitle` はマスターデータの登録名です。表示文字列が取れない場合に、登録名を同じ意味として扱わないでください。

イベントコミュのイベント名は、再生中のコミュが属するグループから取得します。背後のイベントページ名で補うと別のイベント名になるため、そのような補完は行いません。

再生位置・長さ・速度・進行の中断は、各プレイヤーから読み取ります。ライブの中断状態にはスキップ確認なども含まれ、通常の一時停止ボタンがあることを意味しません。

| 対象 | 取得処理 |
| --- | --- |
| ライブと再生待ち画面 | [LiveReader.cs](../src/GakumasIl2CppProbe/LiveReader.cs) |
| コミュ | [StoryProgressReader.cs](../src/GakumasIl2CppProbe/StoryProgressReader.cs) |
| ミュージック | [MusicPlayerReader.cs](../src/GakumasIl2CppProbe/MusicPlayerReader.cs) |
| メディア動画 | [MediaReader.cs](../src/GakumasIl2CppProbe/MediaReader.cs) |

## StateとRPCの共有インストール

StateとRPCは、ゲーム内のProbeとローダーを共用します。各アプリの実行ファイルは分けて保存し、片方だけをアンインストールしても、もう片方に必要な共有ファイルは残します。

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

`installation.json` は、使用中の共有ファイルとインストール済み製品の記録です。セットアップは同じゲームへの操作が重ならないようにし、ゲームと関連アプリの終了を確認してからファイルを更新します。途中で失敗した操作は、同じパッケージで再開できます。

両製品をアンインストールすると、共有ファイルと `winhttp.dll`、`doorstop_config.ini` も削除します。実装は [Installation.cs](../src/GakumasInstallation/Installation.cs)、配布時の互換性の扱いは [読み取りDLLの更新](maintenance.ja.md#読み取りdllの更新) を参照してください。

## UI診断の仕組み

`ui-dump` は、調査のためにUnityのUIを1回取得する機能です。通常の状態取得や画面分類とは独立しており、明示的に有効にした場合だけ動きます。[有効化と使い方](maintenance.ja.md#uiの構造を調べる) は開発・保守ガイドにあります。

UIの取得はUnityの主スレッドで行い、JSONへの変換と保存はその外で行います。主スレッドを確認するため、Dobbyというフック用ライブラリで `UnitySynchronizationContext.Exec` の呼び出しを検知します。元のゲーム処理を実行してから、取得要求を確認します。

CLIとProbeは要求・結果のJSONファイルでやり取りします。要求ID、ProbeのセッションID、ゲームの起動時刻を確認し、別の起動時の結果が混ざることを防ぎます。

UI診断モードではゲーム終了も検知し、実行中の読み取りが終わってからIL2CPPを終了させます。**この終了時の制御はUI診断モードに限ります。** 実装は [UiDumpService.cs](../src/GakumasIl2CppProbe/UiDumpService.cs) と [ReaderLifetime.cs](../src/GakumasIl2CppProbe/ReaderLifetime.cs) にあります。
