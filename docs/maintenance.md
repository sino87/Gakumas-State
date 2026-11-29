# Building and releasing

English | [日本語](maintenance.ja.md)

## Building

You need PowerShell 7.6 or later, the .NET 10 SDK specified in `global.json`, and Visual Studio C++ Build Tools. Include the x64 build tools and Windows SDK when installing C++ Build Tools. Running the setup, CLI, and TUI also requires the .NET 10 runtime.

Run this command from the State repository root:

```powershell
.\scripts\Build-GakumasState.ps1 -Version v0.1.0
```

The ZIP file is written to `dist/`.

## Releasing

Run the "Build release draft" workflow in GitHub Actions and enter the version number. Review the release draft and attached ZIP file before publishing.

## Updating the reader DLL

State and RPC share the in-game reader DLL.

- When changing and distributing the DLL, update the `GakumasIl2CppProbe` assembly version. If State and RPC use DLLs with the same version but different contents, setup reports a conflict when they are installed together.
- If a data format change makes the data unreadable by older versions, update the compatibility numbers in both `ReleasePackage.SupportedReaderContract` and [`ReleaseTools.ps1`](../scripts/ReleaseTools.ps1) to the same value. Then rebuild State and RPC.

## Updating runtimes

Update the versions, URLs, and SHA-256 hashes in `build/runtime.json`.

Update the Doorstop binary and its corresponding source together, keeping their versions aligned. Obtain .NET's CoreCLR and standard libraries together from the same version of the official runtime ZIP.

After updating, build State and RPC and confirm that the `runtimeId` values in their `manifest.json` files match.

## Licenses

License documents are in [`licenses/`](../licenses/). When updating a dependency, also update its version, source code URL, and license document SHA-256 hashes in `packages.json` in that folder.

The build checks licenses for all included libraries, including those bundled in a single EXE. It stops if a dependency is unregistered, a license document is missing, or a hash does not match.

Changing line endings in license documents also changes their SHA-256 hashes, so `.gitattributes` disables Git line-ending conversion for `licenses/*.txt`.

The ZIP includes `LICENSE`, `THIRD-PARTY-NOTICES.txt`, and `licenses/`, including Doorstop's LGPL 2.1 license text and source code.

