# Gakumas State architecture

English | [日本語](architecture.ja.md)

Gakumas State reads the current screen, produce progress, and video or music playback state from Gakumas DMM. Applications can use the results through a C# library, and the included TUI can display them. Gakumas RPC DMM also uses this library.

This document explains how State reads game state and passes it to applications. See [Building and releasing](maintenance.md) for build and distribution instructions.

## Overview

The DLL that reads game state is called the Probe. It runs inside the game process and writes the results to a JSON file. Applications outside the game use `GameStateReader` to read this file.

```mermaid
flowchart LR
    subgraph Game[Game process]
        Doorstop[Unity Doorstop] --> Probe[GakumasIl2CppProbe]
        Objects[IL2CPP game objects] --> Probe
    end
    Probe --> Snapshot[probe-result.json]
    Snapshot --> Reader[GakumasGameState]
    Reader --> TUI[State CLI and TUI]
    Reader --> RPC[Gakumas RPC DMM]
```

| Project | Role |
| --- | --- |
| [`GakumasIl2CppProbe`](../src/GakumasIl2CppProbe/) | Calls IL2CPP APIs inside the game process and writes the state to JSON |
| [`GakumasGameState`](../src/GakumasGameState/) | Library for external applications: detects the game process, reads JSON, classifies screens, and watches state changes |
| [`GakumasState`](../src/GakumasState/) | CLI and TUI for displaying results and diagnostic information |
| [`GakumasInstallation`](../src/GakumasInstallation/) | Installs, verifies, and removes files; shared by the State and RPC setups |
| [`GakumasStateSetup`](../src/GakumasStateSetup/) | Displays the State setup UI and calls `GakumasInstallation` |
| [`GakumasStateLocalization`](../src/GakumasStateLocalization/) | Manages setup and TUI text and language settings |

RPC uses `GakumasGameState` to read JSON. Its distribution includes the Probe and loader, so the State CLI or TUI does not need to run for RPC to work.

## Loading the Probe when the game starts

Setup places `winhttp.dll` and `doorstop_config.ini` in the game directory. The configuration contains the paths to the Probe DLL and the CoreCLR used inside the game process. When the game starts, Unity Doorstop loads the Probe according to this configuration and calls `Doorstop.Entrypoint.Start()`.

The Probe targets `net10.0` and x64 and runs on the bundled official Microsoft .NET 10 runtime. The external reader library and CLI also use .NET 10. The Probe and external applications exchange data through a JSON file.

[`Entrypoint.cs`](../src/GakumasIl2CppProbe/Entrypoint.cs) initializes in this order:

1. Check the loaded `GameAssembly.dll` and the IL2CPP domain.
2. Find the `Assembly-CSharp.dll` image in the IL2CPP assembly list.
3. Find fields and getters for scenes, screen layers, loading state, produce progress, and master data.
4. Write the initialization result to JSON and start a task that reads state periodically.

Game types, fields, and methods are found by name. If a game update changes their names or structure, some information may become unavailable. The Probe uses APIs such as `il2cpp_field_get_value_object` to read values and `il2cpp_runtime_invoke` to call getters. For background reads, it attaches the thread to the IL2CPP domain as needed and detaches it afterward.

`Start()` runs only once. If the module or domain is unavailable during initialization, it writes the result to JSON and exits. It does not retry initialization within `Start()`.

## What the Probe reads

### Scenes and screens

[`SceneReader.cs`](../src/GakumasIl2CppProbe/SceneReader.cs) identifies the current scene through the ScenePresenter held by `AndroidBackKey`. If that is unavailable, it also checks photography scene instances.

For ordinary screens, [`OutGameScreenReader.cs`](../src/GakumasIl2CppProbe/OutGameScreenReader.cs) follows the scene's `_children` to find the foreground screen's Presenter and its parent screens. Searches are limited to a depth of 12 and navigation stacks to 128 entries.

Identifying a screen also requires knowing where it was opened from. The same card details screen serves different purposes when opened from produce preparation or idol training. State therefore records both the current screen and the navigation path leading to it.

| Data | Meaning |
| --- | --- |
| `ScenePresenter` / `InGameMode` | Current scene and game mode, such as produce or contest |
| `Screen.Presenter` / `Path` | Foreground screen Presenter and the screen hierarchy from parent to child |
| `NavigationStack` | Navigation information used to determine the screen's purpose |
| `NavigationHomePage` / `NavigationCharacterId` | Home tab or character from which navigation started |
| `Title` / `Overlay` | Screen heading and information about content overlaid on it |

[`NavigationScope.cs`](../src/GakumasGameState/NavigationScope.cs) determines which part of the navigation history applies to the current screen. Screens such as Home and Commu form boundaries; classification uses the history after that boundary. This file and [`ScreenIds.cs`](../src/GakumasGameState/ScreenIds.cs) are compiled from the same source in both the Probe and the external library.

### Produce progress

[`ProgressReader.cs`](../src/GakumasIl2CppProbe/ProgressReader.cs) reads progress data from `UserDataManager`, including the scenario, difficulty, character, current stage, week or day, audition name, and time remaining until the next audition.

Progress is read only in produce mode and when an audition replay is not playing. Since `ProduceScenePresenter` is also used for contest, training, and Idol Road, the reader checks the game mode as well as the Presenter name.

`GameStateReader` can return `Ready` when it has a scene even if progress data is unavailable. In that case, `Progress` is `null`. Applications must check that the fields they need have values, as well as checking for `Ready`.

### Playback state and names

Playback position, duration, stopped state, and related information for lives, commu, music, and media videos are read from their respective models or players.

| Target | Main implementation |
| --- | --- |
| Lives and screens waiting for a live to start | [`LiveReader.cs`](../src/GakumasIl2CppProbe/LiveReader.cs) |
| Commu timelines | [`StoryProgressReader.cs`](../src/GakumasIl2CppProbe/StoryProgressReader.cs) |
| Music player | [`MusicPlayerReader.cs`](../src/GakumasIl2CppProbe/MusicPlayerReader.cs) |
| Media screens and videos | [`MediaReader.cs`](../src/GakumasIl2CppProbe/MediaReader.cs) |

[`MasterReader.cs`](../src/GakumasIl2CppProbe/MasterReader.cs) reads character and song names from in-game master data. Song titles read from the screen are stored separately: `MasterTitle` is the master-data title, while `DisplayedTitle` is the title displayed on screen.

The event name for an event commu is read from the model of the commu list it was played from. Ordinary lists and unit-event lists use different models, so the reader handles their commu groups separately. It checks that the playing commu ID belongs to the group. If membership cannot be confirmed, it does not substitute the name from the parent event page.

Unavailable fields may contain `null`. Applications must distinguish unknown values from `false` or 0. For example, a `null` playback position means it was not obtained, which differs from a position of zero seconds.

## JSON output and update intervals

[`StateReader.cs`](../src/GakumasIl2CppProbe/StateReader.cs) waits four seconds after its task starts, then normally reads state once per second. `Publish()` in [`Entrypoint.cs`](../src/GakumasIl2CppProbe/Entrypoint.cs) writes the results under these conditions:

- Write new JSON when the content changes.
- Even if the content is unchanged, write again when at least five seconds have passed since the last write.
- Finish writing `probe-result.json.tmp` before replacing `probe-result.json`.

Periodic writes allow the file's modification time to indicate whether the Probe is still running, even when the screen does not change. The JSON file contains only the latest snapshot.

The JSON file is saved beside the Probe DLL specified by the `DOORSTOP_INVOKE_DLL_PATH` environment variable. `GameStateReader` reads the DLL path from `target_assembly` in `doorstop_config.ini` and opens the JSON file in that directory.

The Probe's JSON includes fields such as `probe`, `sceneProbe`, `scenePresenter`, `screen`, `progress`, `live`, and `loading`. `GameStateReader` converts this into the public API's `GameStateReadResult`, so the two data structures differ. When the CLI outputs a read result as JSON, enum values are converted to camelCase strings.

## Reading state and watching updates

[`GameProcess.cs`](../src/GakumasGameState/GameProcess.cs) searches running `gakumas` processes for an executable path matching the specified game directory. [`GameStateReader.cs`](../src/GakumasGameState/GameStateReader.cs) determines the read status using the matching process's start time and the JSON file's modification time.

Executable paths are read through `QueryFullProcessImageName` in [`ProcessExecutable.cs`](../src/Shared/ProcessExecutable.cs). Setup uses the same code when checking which applications must close. This also allows it to identify the game when `Process.MainModule` is unavailable.

| `GameStateReadStatus` | Meaning |
| --- | --- |
| `NotRunning` | The target game was not found, and no process-information read errors occurred |
| `ProcessUnavailable` | Some process information could not be read, so the reader could not confirm whether the target game is running |
| `ProbeUnavailable` | There is a problem with the Probe configuration, DLL, or output, or the Probe has not returned a usable result |
| `Starting` | Waiting for output just after game startup, or the Probe is initializing |
| `Stale` | JSON written after game startup has not been updated for more than 15 seconds |
| `ReadFailed` | Configuration or JSON could not be read, or JSON could not be parsed |
| `SceneUnavailable` | The Probe initialized, but the current ScenePresenter is unavailable |
| `Ready` | A ScenePresenter was obtained and a `GameState` could be created |

If the JSON file is missing or belongs to a previous game session, the reader returns `Starting` during the first 15 seconds after game startup and `ProbeUnavailable` afterward. A file belongs to a previous session if its modification time precedes the current game's start time.

`Read()` reads state once at the time of the call. `WatchAsync()` uses `FileSystemWatcher` to reread whenever the file is created, changed, or renamed. It also rereads once per second without a notification, allowing it to detect game exit or stopped Probe updates. The notification Channel has a capacity of one, so bursts of notifications do not accumulate reread requests.

`WatchAsync()` may return the same content as before. Applications decide whether to skip display or transmission updates.

## Public models, CLI, and TUI

The main types representing game state are defined in [`GameState.cs`](../src/GakumasGameState/GameState.cs).

| Type | Information |
| --- | --- |
| `GameStateReadResult` | Read status, game start time, loading state, and the resulting `GameState` |
| `GameState` | Scene, screen, produce progress, and live playback state |
| `GameScreen` | Screen name, navigation path, heading, and screen-specific details |
| `ProduceProgress` | Progress stage, current action, scenario, next audition, and related information |
| `StoryPlayback` / `LivePlayback`, etc. | Playback target, title, position, duration, playback state, and related information |

`SceneKind`, `Screen.Kind`, and `MenuSection` are determined from Presenter names, game modes, and navigation information. Screen classification is implemented in [`ScreenCatalog.cs`](../src/GakumasGameState/ScreenCatalog.cs) and [`GameMenu.cs`](../src/GakumasGameState/GameMenu.cs). For example, Home tabs are classified separately even when they use the same Presenter. Audition screens also check replay and Idol Road information to determine their type.

The CLI is implemented in [`Program.cs`](../src/GakumasState/Program.cs). Run these commands from the directory containing `GakumasState.exe`:

```powershell
.\GakumasState.exe state '<game-install-directory>'
.\GakumasState.exe doctor '<game-install-directory>'
.\GakumasState.exe watch '<game-install-directory>'
.\GakumasState.exe tui '<game-install-directory>'
```

`state` outputs one read result. `doctor` outputs the Probe configuration, DLL and JSON paths, JSON modification time, and related diagnostic information.

`watch` outputs changes to screens, navigation information, loading state, and other selected fields. These fields are selected in [`ScreenObservation`](../src/GakumasState/ScreenObservation.cs); it does not record all data, such as playback position. The TUI display is implemented in [`TerminalView.cs`](../src/GakumasState/TerminalView.cs).

## Files shared by State and RPC

[`Installation.cs`](../src/GakumasInstallation/Installation.cs) handles file placement and updates; [`ReleasePackage.cs`](../src/GakumasInstallation/ReleasePackage.cs) verifies distribution packages. After installation, the game directory has this structure:

```text
<game-install-directory>/
  gakumas.exe
  winhttp.dll
  doorstop_config.ini
  GakumasState/
    installation.json
    runtime/<runtimeId>/
      probe/GakumasIl2CppProbe.dll
      probe/probe-result.json
      loader/...
    products/
      state/releases/<id>/cli/...
      rpc/releases/<id>/bridge/...
```

`runtime` holds the Probe and loader shared by both products. `products` keeps the State and RPC executables separate. `installation.json` records the active shared files, installed products, and incomplete installation or removal operations.

Product license materials are placed in `cli/` or `bridge/`, and shared license materials in `loader/`. The shared files also include the corresponding Doorstop source. All files, including license materials, are verified against SHA-256 hashes in the manifest. License materials at the distribution ZIP's root are checked against the same materials stored with the product.

Installation proceeds in this order:

1. Verify the package file list and SHA-256 hashes, then acquire a lock to prevent overlapping installations for the same game.
2. Check that the game and related applications have closed, and select the shared files to use.
3. Record the planned installation in `Pending`, then copy product files and any required shared files.
4. Switch the Doorstop configuration and perform product-specific registration.
5. Record completion and remove obsolete files.

If applications that must close are running, setup lists all their names. Applications with the same name in another installation directory are excluded. If an executable's location cannot be confirmed, setup lists the applications it could not verify and stops the operation.

The operation record remains after a failure, allowing installation to resume with the same package. There is no automatic rollback of the entire installation to its previous state. [`InstallFiles.cs`](../src/GakumasInstallation/InstallFiles.cs) handles path validation and writes through temporary files.

### Selecting the reader DLL

| Manifest value | Purpose |
| --- | --- |
| `Version` / `Id` | Product version and distribution package ID |
| `RuntimeVersion` | Shared-file version, taken from the Probe assembly version |
| `RuntimeId` | ID for the shared file set, calculated from the version, `ReaderContract`, file paths, and hashes |
| `ReaderContract` | Number used to track reader-data compatibility |

Setup compares the installed shared files with the package and selects them under these conditions:

- If `ReaderContract` matches and the package contains older shared files, verify and use the installed files.
- If `RuntimeVersion` matches but `RuntimeId` differs, stop with a conflict if the other product is also installed.
- If `ReaderContract` differs, switch only when the other product is not installed and the package's shared files are newer.

Uninstallation removes the selected product's directory. Shared files remain while either State or RPC is installed. Once both have been uninstalled, `winhttp.dll`, `doorstop_config.ini`, and the `GakumasState` directory are also removed.

## Screen-transition diagnostics

Place the following files in the Probe directory to enable transition logging or additional reads during transitions:

| File | Behavior |
| --- | --- |
| `trace-screen-transitions` | Check screen and loading state every 125 milliseconds and record changes in `screen-transitions.jsonl` |
| `refresh-on-transition` | When `dobby.dll` is present, hook selected methods and request a fresh state read on events such as loading completion |

The Probe checks for these files during initialization. If both `trace-screen-transitions` and `dobby.dll` are present, it also logs callbacks when the selected methods run. Hooked methods execute their original logic before logging or requesting a fresh read. See [`ScreenTransitionTrace.cs`](../src/GakumasIl2CppProbe/ScreenTransitionTrace.cs) and [`TransitionCallbackTrace.cs`](../src/GakumasIl2CppProbe/TransitionCallbackTrace.cs).

Ordinary distribution builds do not include Dobby. It is added when the RPC build uses `-IncludeTransitionDiagnostics`. Enabling these features does not stop the normal once-per-second reads.

## Adding or changing features

When adding a screen or field, implement and verify it in this order:

1. Check the in-game type, field, and getter names. Read the value in the relevant Probe `*Reader.cs` and write it to JSON.
2. Add the field to the `GakumasGameState` model and read it in `GameStateReader`.
3. Update `ScreenIds`, `ScreenCatalog`, and `GameMenu` if classification is needed.
4. Check the values in the CLI and TUI. If RPC will use them, add its display logic too.

After changes, use `state` to check values and screen classification, then use `watch` to check changes as you navigate. If a game update causes a problem, inspect `doctor` output and `probe-result.json`. Determine whether the Probe cannot obtain the data or whether reading and classification after acquisition are at fault.

For changes to the distributed reader DLL version or data compatibility, see [Updating the reader DLL](maintenance.md#updating-the-reader-dll).
