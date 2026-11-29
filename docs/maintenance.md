# ビルドとリリース

## ビルド

PowerShell 7.6以降、`global.json` で指定した.NET 10 SDK、Visual Studio C++ Build Tools (x64とWindows SDK)を使います。ゲーム外のアプリには.NET 10ランタイムの別途導入が必要です。

```powershell
.\scripts\Build-GakumasState.ps1 -Version v0.1.0
```

`dist/Gakumas-State-v<version>.zip` を生成します。

Doorstop、ゲーム内で使う.NETランタイム、Doorstopの対応ソースは、[`build/runtime.json`](../build/runtime.json) に記録した公式配布物を取得し、SHA-256を検証します。取得済みのZIPを使う場合は、`doorstop.zip`・`dotnet.zip`・`doorstop-source.zip` を同じフォルダーに置き、`-DependencyDirectory '<フォルダー>'` を指定します。

ビルドではゲームを起動せず、同梱CoreCLRの初期化、マネージドDLLの呼び出し、JSONとファイル入出力を検証します。ZIP展開後のファイルは `GakumasStateSetup.exe --verify-package` でも検証できます。

## リリース

Actionsの「Build release draft」でバージョン番号を入力します。生成されたドラフトと添付ZIPを確認してから公開してください。

RPCと同時に配布する場合は、両方を同じStateコミットからビルドします。

## 読み取りDLLの更新

- DLLを変更して配布するときは、`GakumasIl2CppProbe` のアセンブリバージョンを更新します。同じバージョンで内容が異なると、StateとRPCを併用できません。
- 返すデータの互換性を壊す変更では、`ReleasePackage.SupportedReaderContract` も更新し、両製品で値を揃えてビルドします。

## 同梱ランタイムとライセンスの更新

`build/runtime.json` の版・取得URL・ハッシュを更新し、Doorstopのバイナリと対応ソースのコミットを揃えます。CoreCLRと標準ライブラリは、同じ版のMicrosoft公式ランタイムZIPからまとめて取得します。変更後は両製品をビルドし、マニフェストの `runtimeId` が一致することを確認してください。

第三者ライブラリの資料は [`licenses/`](../licenses/) にあります。`packages.json` には依存パッケージの版、対応ソース、ライセンス資料とそのハッシュを記録します。公開時の依存一覧と照合し、未登録の依存や資料の欠落・改変があればビルドを中止します。単一EXEに含める依存も、バンドル前に記録した一覧で確認します。

ZIPには製品の `LICENSE`、`THIRD-PARTY-NOTICES.txt`、`licenses/` を同梱します。インストール後も製品フォルダーと共有の `loader/` に資料が残ります。DoorstopはLGPL 2.1で、ライセンス本文と対応ソースを含みます。利用者は互換性のある `winhttp.dll` に置き換えられますが、セットアップで修復すると配布版へ戻ります。

## 翻訳

セットアップとTUIの文言は [`locales/app/`](../locales/app/) にあります。キーと `{version}` などの引数を変えず、値だけ翻訳してください。ゲームから取得した文字列は翻訳しません。
