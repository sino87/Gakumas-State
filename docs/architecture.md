# Gakumas State architecture

English | [日本語](architecture.ja.md)

Gakumas State consists of a reader DLL inside the game and a C# library for applications outside it. The CLI, TUI, and Gakumas RPC DMM use this library.

See the [README](../README.md) for installation and the [development and maintenance guide](maintenance.md) for building and diagnostics.

## Data flow

The **Probe** is the in-game reader DLL. It saves the latest state from game objects to `probe-result.json`, which external applications read through `GameStateReader`.

```mermaid
flowchart TB
    Game["Game objects"] --> Probe["In-game reader (Probe)"]
    Probe --> JSON["probe-result.json"]
    JSON --> Reader["C# library (GameStateReader)"]
    Reader --> CLI["State CLI and TUI"]
    Reader --> RPC["Gakumas RPC DMM"]
```

Data acquisition inside the game is separate from screen classification and data conversion. RPC uses the results to decide what to display in Discord and bundles the required reader files, so the State CLI and TUI do not need to run alongside it.

| Project | Role |
| --- | --- |
| [GakumasIl2CppProbe](../src/GakumasIl2CppProbe/) | Reads game data and saves JSON |
| [GakumasGameState](../src/GakumasGameState/) | Detects the game, reads JSON, classifies screens, and watches updates |
| [GakumasState](../src/GakumasState/) | CLI and TUI for viewing results |
| [GakumasInstallation](../src/GakumasInstallation/) | Installation code shared by State and RPC |
| [GakumasStateSetup](../src/GakumasStateSetup/) | State setup application |
| [GakumasStateLocalization](../src/GakumasStateLocalization/) | Setup and TUI translations and language settings |

## Reading inside the game

When the game starts, **Unity Doorstop** loads the Probe using the DLL and .NET runtime paths from `doorstop_config.ini` in the game directory. The Probe runs on the bundled .NET 10 runtime, while external applications require a separate .NET 10 installation.

The Probe uses the game's IL2CPP APIs to find types, fields, and properties by name. Initialization is in [Entrypoint.cs](../src/GakumasIl2CppProbe/Entrypoint.cs); periodic reads are in [StateReader.cs](../src/GakumasIl2CppProbe/StateReader.cs).

The Probe normally waits four seconds after initialization, then reads state once per second. It saves JSON whenever the data changes and every five seconds even when unchanged. Each write finishes in a temporary file before replacing the snapshot, preventing external applications from reading a partly written file.

Before reading game data, the Probe uses the bundled Dobby library to hook `il2cpp_shutdown`. On shutdown it cancels scheduled reads, prevents new reads, and waits for active reads to finish before calling the game's original shutdown function. If this hook cannot be initialized, acquisition does not start. See [RuntimeHooks.cs](../src/GakumasIl2CppProbe/RuntimeHooks.cs) and [ReaderLifetime.cs](../src/GakumasIl2CppProbe/ReaderLifetime.cs).

The JSON is saved beside the Probe DLL. `GameStateReader` locates it through `target_assembly` in `doorstop_config.ini`.

Game updates can change type names or structures and make fields unavailable. If required modules or the IL2CPP runtime are unavailable at startup, the Probe records the result and stops initialization without retrying automatically.

## Using the library

Use `Read()` for a single read of the latest state, or `WatchAsync()` to receive updates continuously. The latter rereads on file changes and checks once per second even without a notification, allowing it to detect game exit or stopped updates. Since successive results may contain identical data, callers are responsible for deciding when to update their display or send anything.

```csharp
using GakumasGameState;

var reader = new GameStateReader(gamePath);
var result = reader.Read();

if (result.Status == GameStateReadStatus.Ready)
{
    Console.WriteLine(result.State?.Screen?.Title);
}
```

The main models are defined in [GameState.cs](../src/GakumasGameState/GameState.cs).

| Type | Contents |
| --- | --- |
| `GameStateReadResult` | Read status, game start time, loading state, and acquired data |
| `GameState` | Scene, screen, produce progress, and live information |
| `GameScreen` | Screen type, heading, hierarchy, and feature-specific data |
| `ProduceProgress` | Scenario, difficulty, progress stage, action, audition round, and next audition |
| `TopsProgress` | TOPS title, idol, current section, and displayed section phase |
| `StoryPlayback` / `LivePlayback`, etc. | Playback target, position, duration, and playback state |

### Read status

`GameStateReadResult.Status` depends on the game process and the Probe's output. The checks are implemented in [GameStateReader.cs](../src/GakumasGameState/GameStateReader.cs).

| Status | Meaning |
| --- | --- |
| `Ready` | The current scene was obtained |
| `Starting` | Waiting for initial output, or the Probe is initializing |
| `NotRunning` | The game at the specified installation path is not running |
| `ProcessUnavailable` | Process information could not be read, so the running state is unknown |
| `ProbeUnavailable` | The Probe configuration, DLL, or output is unavailable |
| `Stale` | Output from this game session has not been updated for more than 15 seconds |
| `ReadFailed` | Configuration or JSON could not be read, or JSON could not be parsed |
| `SceneUnavailable` | The Probe initialized, but the current scene is unavailable |

If output is missing or predates the current game session, the status is `Starting` for the first 15 seconds after game startup and `ProbeUnavailable` afterward.

**`Ready` does not mean every field was acquired.** Check the fields your application needs. `null` means unavailable and differs from 0, `false`, or an empty array. The Probe's JSON and the public models have different structures; applications should use the public API.

## Interpreting the data

### Screen types, hierarchy, and headings

A **Presenter** is an object the game uses to manage a screen. The Probe records the current Presenter, its parent screens, and navigation history. Screen classification combines those values with the game mode.

For example, produce preparation and idol training share a card details screen. State distinguishes those uses by checking where the screen was opened from, and stops using that origin once the player moves to a different feature.

| Field | Meaning |
| --- | --- |
| `Screen.Kind` | Screen type classified by State |
| `Screen.Path` | Parent-child Presenter hierarchy leading to the current screen |
| `Screen.NavigationStack` | Navigation information used to identify the origin |
| `Screen.Title` | Page heading |
| `Screen.TopsTitle` | TOPS heading shared by its child screens |
| `Screen.TopsPageTitle` | TOPS lineup or ranking page heading retained in its child screens |
| `Screen.Overlay` | Modal or other content over the page |
| `Screen.ForegroundTitle` | Overlay heading when an overlay exists; otherwise, the page heading |

Presenter hierarchy and navigation history are separate from Unity's visual-object hierarchy. See [ScreenCatalog.cs](../src/GakumasGameState/ScreenCatalog.cs) for classification, [TopsScreenCatalog.cs](../src/GakumasGameState/TopsScreenCatalog.cs) for TOPS screen definitions shared with the Probe, and [NavigationScope.cs](../src/GakumasGameState/NavigationScope.cs) for the applicable navigation history.

### Produce and replays

Produce data includes the scenario, difficulty, idol, progress stage, and time remaining until the next audition. The scenario determines whether progress uses weeks or days.

Normal produce progress and audition replays use separate data, so a replay does not use the player's active produce run. The same audition Presenters are also used by contest and training; classification therefore takes more than the type name into account.

Acquisition is implemented in [ProgressReader.cs](../src/GakumasIl2CppProbe/ProgressReader.cs). Scene and screen data may still be available when produce progress is not.

### Names and playback

The library keeps displayed names, song titles, and credits separate from master-data names. For example, a song's `DisplayedTitle` is its on-screen text, while `MasterTitle` is the name in master data. A master-data name should not be treated as on-screen text when the latter is unavailable.

Event page names come from in-game data and carry over to child screens until the player enters another feature; an unidentified name is returned as `null`. During commu playback, the event name comes from the group containing that commu. The background page's name is not used to fill a missing value, since it could belong to a different event.

Each player supplies position, duration, speed, and suspension state. For live playback, this includes interruptions such as skip-confirmation dialogs; suspension does not imply that a normal pause button is available.

| Target | Reader |
| --- | --- |
| Live playback and ready screens | [LiveReader.cs](../src/GakumasIl2CppProbe/LiveReader.cs) |
| Commu | [StoryProgressReader.cs](../src/GakumasIl2CppProbe/StoryProgressReader.cs) |
| Music | [MusicPlayerReader.cs](../src/GakumasIl2CppProbe/MusicPlayerReader.cs) |
| Media videos | [MediaReader.cs](../src/GakumasIl2CppProbe/MediaReader.cs) |

## Shared installation with RPC

State and RPC keep their application files separate but share the in-game Probe and loader. If one product is uninstalled, the shared files remain available to the other.

```text
<game-install-directory>/
  winhttp.dll
  doorstop_config.ini
  GakumasState/
    installation.json
    runtime/<runtimeId>/
    products/
      state/releases/<id>/
      rpc/releases/<id>/
```

`installation.json` records the active shared files and installed products. Setup prevents overlapping operations on the same game and checks that the game and related applications have closed before updating files. Interrupted operations can resume with the same package.

Once both products are uninstalled, the shared files, `winhttp.dll`, and `doorstop_config.ini` are removed. See [Installation.cs](../src/GakumasInstallation/Installation.cs) for the implementation and [Updating the reader DLL](maintenance.md#updating-the-reader-dll) for distribution compatibility rules.

## How diagnostics work

Diagnostics work independently of normal acquisition and screen classification, so they can be started and stopped while the game runs. Internal-object inspection and Unity UI capture share the same request handling and main-thread dispatch. See the maintenance guide for [usage](maintenance.md#inspecting-internal-data).

On explicit activation, Dobby hooks `UnitySynchronizationContext.Exec`. Reads run on Unity's main thread after the original method. If a normal read holds the shared lock, diagnostics wait for another frame without blocking the main thread. JSON conversion and file writes run outside it.

Requests and results are checked against request, game-session, and activation IDs to reject stale data. Stopping diagnostics cancels pending work, while restarting reuses the existing hook. Game shutdown uses the same lifetime guard as normal acquisition.

Request handling is in [DiagnosticsHost.cs](../src/GakumasIl2CppProbe/DiagnosticsHost.cs), object inspection in [ObjectInspector.cs](../src/GakumasIl2CppProbe/ObjectInspector.cs), and the external interface in [DiagnosticsClient.cs](../src/GakumasGameState/DiagnosticsClient.cs).
