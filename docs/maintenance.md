# Building and releasing

English | [日本語](maintenance.ja.md)

## Building

Use PowerShell 7.6 or later, the .NET 10 SDK specified in `global.json`, and Visual Studio C++ Build Tools with x64 tools and the Windows SDK. Applications outside the game require a separately installed .NET 10 runtime.

```powershell
.\scripts\Build-GakumasState.ps1 -Version v0.1.0
```

This produces `dist/Gakumas-State-v<version>.zip`.

Doorstop, the .NET runtime used inside the game, and the corresponding Doorstop source are downloaded from the official distributions recorded in [`build/runtime.json`](../build/runtime.json) and verified with SHA-256. To use ZIPs already downloaded, place `doorstop.zip`, `dotnet.zip`, and `doorstop-source.zip` in one directory and pass `-DependencyDirectory '<directory>'`.

The build verifies bundled CoreCLR initialization, managed DLL calls, JSON, and file I/O without starting the game. After extracting the ZIP, you can also verify the files with `GakumasStateSetup.exe --verify-package`.

## Releasing

Run the "Build release draft" workflow in Actions and enter the version. Check the generated draft and attached ZIP before publishing.

When distributing RPC alongside State, build both from the same State commit.

## Updating the reader DLL

- When changing and distributing the DLL, update the `GakumasIl2CppProbe` assembly version. Different contents with the same version prevent State and RPC from being used together.
- For changes that break reader-data compatibility, also update `ReleasePackage.SupportedReaderContract` and build both products with the same value.

## Updating bundled runtimes and licenses

Update the versions, download URLs, and hashes in `build/runtime.json`, keeping the Doorstop binary and corresponding source commit aligned. Obtain CoreCLR and the standard libraries together from the same version of Microsoft's official runtime ZIP. After changes, build both products and confirm that their manifest `runtimeId` values match.

Third-party library materials are in [`licenses/`](../licenses/). `packages.json` records dependency versions, corresponding source, license materials, and their hashes. The build compares these with the dependencies being published and stops if a dependency is unregistered or materials are missing or modified. Dependencies included in a single EXE are checked against an inventory recorded before bundling.

Both repositories disable Git text conversion for `licenses/*.txt` in `.gitattributes` to preserve the exact bytes used for hash verification.

The ZIP includes the product's `LICENSE`, `THIRD-PARTY-NOTICES.txt`, and `licenses/`. After installation, these materials remain in the product directory and shared `loader/` directory. Doorstop is licensed under LGPL 2.1, and its license text and corresponding source are included. Users can replace `winhttp.dll` with a compatible version; running setup's repair operation restores the distributed version.

