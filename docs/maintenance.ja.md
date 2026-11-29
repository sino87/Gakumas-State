# ビルドとリリース

[English](maintenance.md) | 日本語

## ビルド

PowerShell 7.6以降、`global.json` で指定した.NET 10 SDK、Visual Studio C++ Build Toolsが必要です。C++ Build Toolsにはx64のビルドツールとWindows SDKを含めてください。セットアップとCLI・TUIの実行には.NET 10ランタイムも必要です。

Stateのルートで実行します。

```powershell
.\scripts\Build-GakumasState.ps1 -Version v0.1.0
```

ZIPファイルは `dist/` に出力されます。

## リリース

GitHub Actionsの「Build release draft」でバージョン番号を指定します。作成されたリリースのドラフトと添付のZIPファイルを確認してから公開してください。

## 読み取りDLLの更新

StateとRPCはゲーム内の読み取りDLLを共有します。

- DLLを変更して配布する場合は、`GakumasIl2CppProbe` のアセンブリバージョンを更新します。バージョンが同じでもDLLの内容が異なると、StateとRPCの併用時にセットアップが競合と判定します。
- データ形式の変更によって古いバージョンで読めなくなる場合は、`ReleasePackage.SupportedReaderContract` と [`ReleaseTools.ps1`](../scripts/ReleaseTools.ps1) 内の互換性番号を揃えて更新します。そのうえで、StateとRPCをビルドし直します。

## ランタイムの更新

`build/runtime.json` のバージョン・URL・SHA-256を更新します。

Doorstopの本体とソースコードは、対応するバージョンを揃えて更新してください。.NETのCoreCLRと標準ライブラリは、同じバージョンの公式ランタイムZIPからまとめて取得します。

更新後はStateとRPCをビルドし、それぞれの `manifest.json` にある `runtimeId` が一致することを確認します。

## ライセンス

ライセンス文書は [`licenses/`](../licenses/) にあります。依存パッケージを更新したら、同じフォルダーの `packages.json` に記録したバージョン・ソースコードのURL・ライセンス文書のSHA-256も更新します。

ビルド時には、単一EXEに組み込むライブラリも含めてライセンスを確認します。未登録の依存パッケージ、ライセンス文書の欠落、ハッシュの不一致が見つかると、ビルドが停止します。

ライセンス文書の改行が変わるとSHA-256も変わるため、`.gitattributes` で `licenses/*.txt` に対するGitの改行変換を無効にしています。

ZIPには `LICENSE`、`THIRD-PARTY-NOTICES.txt`、`licenses/` を同梱します。DoorstopのLGPL 2.1のライセンス本文とソースコードも含みます。
