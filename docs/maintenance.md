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

Because State and RPC share the reader DLL, updates need to account for both the DLL version and compatibility with its data format.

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

Every package includes Doorstop, the .NET runtime, and Dobby for shutdown handling, with versions, URLs, and SHA-256 hashes managed in [build/runtime.json](../build/runtime.json). When updating them, keep the Doorstop binary and its corresponding source on the same version, and obtain .NET's CoreCLR and standard libraries from the same official runtime ZIP.

To build from downloaded archives, pass `-DependencyDirectory` containing `doorstop.zip`, `doorstop-source.zip`, `dotnet.zip`, and `dobby.zip`.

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

`watch` records changes to screens, loading state, and related fields; it is not a full recording of all data, including playback position. See [ScreenObservation.cs](../src/GakumasState/ScreenObservation.cs) for the fields included.

If data becomes unavailable after a game update, use `doctor` to check the configuration and whether output is being updated, then compare the `state` result with the game screen. If the value is already present in the Probe's `probe-result.json`, check the conversion to public models and the screen classification.

When adding a field, update the relevant Probe `*Reader.cs`, its JSON output, and the models and reader in `GakumasGameState` together. If screen classification also changes, update `ScreenIds`, `ScreenCatalog`, and `GameMenu` as well. Verify the results in the CLI and TUI before adding any Discord display logic in RPC.

## Inspecting internal data

With a supported Probe installed, diagnostics can be started and stopped while the game is running, including alongside RPC. Updating the DLL requires a game restart, but changing which fields you inspect does not.

Run from the CLI directory:

```powershell
.\GakumasState.exe diagnostics start '<game-install-directory>'
.\GakumasState.exe inspect '<game-install-directory>' --request query.json --output result.json
.\GakumasState.exe diagnostics stop '<game-install-directory>'
```

Use `diagnostics status` to check availability, or Ctrl+C to cancel a request in progress. Diagnostics return to a disabled state on the next game launch.

### Inspection queries

For example, this `query.json` inspects the current screen's `_model`:

```json
{
  "root": "current",
  "path": [{ "field": "_model" }],
  "depth": 1,
  "includeMetadata": true
}
```

| Field | Values |
| --- | --- |
| `root` | `roots` (list starting points), `scene`, `current`, `previous`, `parent`, `navigation`, `overlay`, or `type` |
| `rootIndex` | Zero-based index. Parents start nearest the current screen; navigation follows the recorded list |
| `type` | For `root: "type"`, specify `assembly`, `namespace`, and `name` to read static fields |
| `path` | Follow `{"field":"name"}`, `{"index":0}`, or `{"getter":"PropertyName"}` in sequence |
| `depth` | Expansion depth from the selected value, 0–8; default 1 |
| `offset` / `count` | Array or list range, zero-based; default first 32 items, maximum 128 |
| `includeMetadata` | Include field, property, and method definitions of the selected type; default `true` |

For a static-field starting point:

```json
{
  "root": "type",
  "type": {
    "assembly": "Assembly-CSharp.dll",
    "namespace": "Campus.Common.User",
    "name": "UserDataManager"
  },
  "path": [
    { "field": "_instance" },
    { "field": "_apiResponseCacheData" }
  ],
  "depth": 1
}
```

Use exact internal field names. Arrays, `List<T>`, and `RepeatedField<T>` support element inspection. For other collection types, inspect their fields and metadata.

Listing properties does not call their getters; only an explicit `getter` step invokes a parameterless property getter. Such a call may have side effects. Diagnostics do not support setting values or running arbitrary methods.

C# callers can use `GakumasGameState.Diagnostics.DiagnosticsClient.StartAsync()`, `InspectAsync(query)`, and `StopAsync()`.

### Results and limits

`value` contains the selected value and expanded fields, `members` contains type definitions, and `before` / `after` contain screen context. Null values, missing fields, unsupported types, and getter exceptions have distinct statuses. Zero, false, and empty strings are preserved.

Each request resolves its starting point again, so object references are not carried over from previous requests. If the screen changes or a limit is reached during inspection, the result reports it in `issues` with a `partial` status.

Limits are 1,024 nodes, 1,024 metadata members, 32,768 characters per string, 262,144 total text characters, and 50 milliseconds of traversal. Native calls already in progress cannot be forcibly interrupted, so 50 milliseconds is not a strict execution-time guarantee. Requests expire after 10 seconds.

Availability and thread information are also saved in `diagnostics-status.json` beside the Probe. Review diagnostic files before sharing: they may contain player information.

## Inspecting UI structure

Start diagnostics, then capture screen text and Unity object relationships once:

```powershell
.\GakumasState.exe ui-dump '<game-install-directory>' --output ui-dump.json
```

Omit `--output` to print to standard output. Add `--include-inactive` to include inactive objects.

The `nodes` result contains names, parent IDs, paths, active states, components, and text, with text preserved without normalization or deduplication. However, the values of `Selectable.interactable` and `CanvasGroup.alpha` alone are not enough to determine actual visibility or clickability.

Limits are 6,000 nodes, depth 24, 128 components per node, 32,768 characters per string, 1,000,000 total text characters, and 50 milliseconds of traversal. Limits and screen changes appear in `issues`; captured data is returned. Missing UI types do not prevent internal-object inspection or normal state acquisition.

## Recording screen transitions

With the game closed, create the required empty files beside the Probe DLL, then launch the game.

| File | Behavior |
| --- | --- |
| `trace-screen-transitions` | Check every 125 milliseconds and record screen/loading changes in `screen-transitions.jsonl` |
| `refresh-on-transition` | Read again on notifications such as loading completion, in addition to normal once-per-second reads |

`trace-screen-transitions` also logs calls to selected methods. These diagnostic hooks are enabled only by the marker files. Hooked methods run their original logic before logging or requesting another read.

See [ScreenTransitionTrace.cs](../src/GakumasIl2CppProbe/ScreenTransitionTrace.cs) and [TransitionCallbackTrace.cs](../src/GakumasIl2CppProbe/TransitionCallbackTrace.cs).

