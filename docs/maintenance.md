# Development and maintenance

English | [日本語](maintenance.ja.md)

This guide covers building State and investigating acquired data. See [Architecture](architecture.md) for data flow and the public API.

## Building

Install the following, then run the command from the State repository root:

- PowerShell 7.6 or later
- The .NET 10 SDK specified in `global.json`
- Visual Studio C++ Build Tools with x64 tools and the Windows SDK

```powershell
.\scripts\Build-GakumasState.ps1 -Version v0.1.0
```

The ZIP is written to `dist/`. Running setup, the CLI, or the TUI also requires the .NET 10 runtime.

Verify the distribution files from the extracted ZIP directory:

```powershell
.\GakumasStateSetup.exe --verify-package
```

## Releasing

Run GitHub Actions' "Build release draft" workflow with a version number to create a draft with the ZIP attached. Review the draft and ZIP before publishing.

### Updating the reader DLL

State and RPC share the reader DLL, so both DLL contents and data compatibility need versioning.

| Value | When to change it |
| --- | --- |
| `GakumasIl2CppProbe` assembly version | When distributing a changed DLL |
| `ReaderContract` | When a data-format change prevents older reader libraries from reading the data |
| `RuntimeId` | Calculated from the shared file set; do not edit manually |

When changing `ReaderContract`, update `ReleasePackage.SupportedReaderContract` and the compatibility number in [ReleaseTools.ps1](../scripts/ReleaseTools.ps1) to match, then rebuild State and RPC.

Setup switches shared files under these conditions:

- If compatibility numbers match and the package's shared files are older, it verifies and uses the installed files.
- If assembly versions match but contents differ, and the other product is installed, it stops with a conflict.
- If compatibility numbers differ, it switches only when the other product is not installed and the package's shared files are newer.

### Updating runtimes and licenses

Set runtime versions, URLs, and SHA-256 hashes in [build/runtime.json](../build/runtime.json). Keep the Doorstop binary and its corresponding source on the same version. Obtain .NET's CoreCLR and standard libraries from the same official runtime ZIP.

When updating a dependency, also update its version, source URL, and license-document SHA-256 hashes in [licenses/packages.json](../licenses/packages.json). Line-ending changes affect hashes, so `.gitattributes` disables Git's line-ending conversion for these license documents.

The build stops on unregistered dependencies, missing license documents, or hash mismatches. The ZIP includes `LICENSE`, `THIRD-PARTY-NOTICES.txt`, `licenses/`, and Doorstop's LGPL 2.1 text and corresponding source. These materials remain in the product or shared-loader directory after installation.

After updates, build State and RPC and confirm that `runtimeId` in both packages' `manifest.json` files matches.

## Checking acquired data

Run these commands from the directory containing `GakumasState.exe`:

```powershell
.\GakumasState.exe state '<game-install-directory>'
.\GakumasState.exe doctor '<game-install-directory>'
.\GakumasState.exe watch '<game-install-directory>'
.\GakumasState.exe tui '<game-install-directory>'
```

| Command | Purpose |
| --- | --- |
| `state` | Print one current read result as JSON |
| `doctor` | Check read status, Probe configuration, DLL and JSON paths, and last update time |
| `watch` | Record changes to screens, navigation, loading state, and selected related fields |
| `tui` | View current state interactively |

`watch` does not record every field, such as playback position. See [ScreenObservation.cs](../src/GakumasState/ScreenObservation.cs) for the selected fields.

If acquisition fails after a game update, first use `doctor` to check configuration and output updates. Then compare `state` with the game screen. If the value exists in the Probe's `probe-result.json`, check conversion to public models and screen classification.

To add a feature, update the relevant Probe `*Reader.cs`, JSON output, and the models and reader in `GakumasGameState`. Update `ScreenIds`, `ScreenCatalog`, and `GameMenu` if classification is needed, then verify the results in the CLI and TUI. Add any Discord display logic in RPC.

## Inspecting UI structure

`ui-dump` captures screen text, components, and parent-child relationships as JSON. It is a development feature and is disabled in ordinary distribution packages. Use a test installation without RPC to avoid conflicts over shared files.

1. Build with `-IncludeUiDiagnostics` and install the diagnostic package. This bundles the Dobby hooking library.
2. With the game closed, create an empty `enable-ui-dump` file beside the Probe DLL. Use `doctor` to find its path.
3. Start the game, open the screen to inspect, and run this command from the CLI directory:

```powershell
.\GakumasState.exe ui-dump '<game-install-directory>' --output '<output-directory>\ui-dump.json'
```

Omit `--output` to print to standard output. Add `--include-inactive` to include inactive objects under the discovered root canvases. Ctrl+C cancels the request. Requests expire after 10 seconds; running captures check cancellation between reads.

### Reading the result

| Field | Contents |
| --- | --- |
| `nodes` | Names, parent IDs, indexed paths, active states, component types, enabled states, text, and related properties |
| `before` / `after` | Screen, overlay, and navigation information before and after capture |
| `status` | `complete`, `partial`, `cancelled`, or `failed` |
| `issues` / `limits` | Capture problems and applied limits |

Text is saved without normalization or deduplication. `Selectable.interactable` and `CanvasGroup.alpha` are also recorded, but these values alone do not establish actual visibility or clickability.

Limits are 6,000 nodes, depth 24, 128 components per node, 32,768 characters per string, and 1,000,000 combined text/name characters. Traversal stops after exceeding 50 milliseconds, but an active native call cannot be forcibly interrupted. Reaching a limit or detecting a screen change during capture produces `partial`.

If diagnostics are unavailable, check availability and thread information in `ui-dump-status.json` beside the Probe. Missing types, methods, or Dobby stop UI diagnostics while normal state acquisition continues.

### Finishing diagnostics

Close the game and remove `enable-ui-dump`. UI diagnostics will not be enabled on the next launch. Diagnostic status, request, result, and lock files, as well as saved dumps, can then be removed.

Dumps may contain player names and other displayed text. Review them before sharing.

## Recording screen transitions

With the game closed, create the required empty files beside the Probe DLL, then launch the game.

| File | Behavior |
| --- | --- |
| `trace-screen-transitions` | Check every 125 milliseconds and record screen/loading changes in `screen-transitions.jsonl` |
| `refresh-on-transition` | Read again on notifications such as loading completion, in addition to normal once-per-second reads; requires Dobby |

RPC diagnostic builds include Dobby when built with `-IncludeTransitionDiagnostics`. If both `trace-screen-transitions` and Dobby are present, calls to the selected methods are also logged. Hooked methods run their original logic before logging or requesting another read.

See [ScreenTransitionTrace.cs](../src/GakumasIl2CppProbe/ScreenTransitionTrace.cs) and [TransitionCallbackTrace.cs](../src/GakumasIl2CppProbe/TransitionCallbackTrace.cs).

