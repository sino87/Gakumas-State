# Gakumas State

[English](README.md) | 日本語

DMM版『学園アイドルマスター』の画面やプレイ状況を取得するC#ライブラリです。

## 要件

- Windows (x64)
- DMM版 学園アイドルマスター
- [.NET 10 ランタイム (Windows x64)](https://dotnet.microsoft.com/ja-jp/download/dotnet/10.0)

## インストール

ゲームを終了し、[Releases](https://github.com/sino87/Gakumas-State/releases)からダウンロードしたZIPを展開して `GakumasStateSetup.exe` を実行します。
インストール後は、ゲームを起動し、セットアップの「TUIを開く」を選ぶとプレイ状況を確認できます。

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

内部の仕組みは [技術解説](docs/architecture.ja.md)、ビルド手順は [ビルドとリリース](docs/maintenance.ja.md) を参照してください。

## ライセンス

[MIT](LICENSE)

本プロジェクトは非公式で、バンダイナムコエンターテインメントおよび QualiArts とは関係ありません。ゲームデータやゲーム内素材の著作権は、それぞれの権利者に帰属します。

本ソフトウェアおよびソースコードの使用により生じたいかなる損害についても、管理者およびコントリビューターは一切の責任を負いません。
