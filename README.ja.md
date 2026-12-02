# Gakumas State

[English](README.md) | 日本語

DMM版『学園アイドルマスター』の画面やプレイ状況を取得するC#ライブラリです。取得結果を確認できるCLI・TUIを付属しています。

## 要件

- Windows (x64)
- DMM版 学園アイドルマスター
- [.NET 10 ランタイム (Windows x64)](https://dotnet.microsoft.com/ja-jp/download/dotnet/10.0)

## インストール

1. ゲームを終了する。
2. [Releases](https://github.com/sino87/Gakumas-State/releases)からZIPをダウンロードして展開する。
3. `GakumasStateSetup.exe` を実行してインストールする。
4. ゲームを起動し、セットアップの「TUIを開く」でプレイ状況を確認する。

アップデート・修復・アンインストールも `GakumasStateSetup.exe` から行えます。

## C#で使う

[`src/GakumasGameState`](src/GakumasGameState) をプロジェクトの参照に追加します。

```csharp
using GakumasGameState;

var reader = new GameStateReader(gamePath);
var result = reader.Read();
Console.WriteLine(result.State?.Screen?.Title);
```

CLIの使い方は `GakumasState.exe --help` で確認できます。

開発者向け: [技術解説](docs/architecture.ja.md) / [開発・保守ガイド](docs/maintenance.ja.md)

## ライセンス

[MIT](LICENSE)

本プロジェクトは非公式で、バンダイナムコエンターテインメントおよび QualiArts とは関係ありません。ゲームデータやゲーム内素材の著作権は、それぞれの権利者に帰属します。

本ソフトウェアおよびソースコードの使用により生じたいかなる損害についても、管理者およびコントリビューターは一切の責任を負いません。
