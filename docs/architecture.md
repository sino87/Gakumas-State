# Gakumas State architecture

English | [日本語](architecture.ja.md)

Gakumas State consists of a reader DLL inside the game and a C# library for applications outside it. The CLI, TUI, and Gakumas RPC DMM use this library.

See the [README](../README.md) for installation and the [development and maintenance guide](maintenance.md) for building and diagnostics.

## Data flow

The in-game reader DLL is called the **Probe**. It reads game objects and saves the latest state to `probe-result.json`. External applications read that file through `GameStateReader`.

```mermaid
flowchart TB
    Game["Game objects"] --> Probe["In-game reader (Probe)"]
    Probe --> JSON["probe-result.json"]
    JSON --> Reader["C# library (GameStateReader)"]
    Reader --> CLI["State CLI and TUI"]
    Reader --> RPC["Gakumas RPC DMM"]
```

Acquiring data inside the game is separate from classifying screens and converting the results. RPC decides what to display in Discord. It bundles the required reader files, so the State CLI and TUI do not need to run.

| Project | Role |
| --- | --- |
| [GakumasIl2CppProbe](../src/GakumasIl2CppProbe/) | Reads game data and saves JSON |
| [GakumasGameState](../src/GakumasGameState/) | Detects the game, reads JSON, classifies screens, and watches updates |
| [GakumasState](../src/GakumasState/) | CLI and TUI for viewing results |
| [GakumasInstallation](../src/GakumasInstallation/) | Installation code shared by State and RPC |
| [GakumasStateSetup](../src/GakumasStateSetup/) | State setup application |
| [GakumasStateLocalization](../src/GakumasStateLocalization/) | Setup and TUI translations and language settings |

## Reading inside the game

**Unity Doorstop** loads the Probe when the game starts. It uses the DLL and .NET runtime paths in `doorstop_config.ini` in the game directory. The Probe runs on the bundled .NET 10 runtime; external applications use a separately installed .NET 10 runtime.

The Probe uses the game's IL2CPP APIs to find types, fields, and properties by name. Initialization is in [Entrypoint.cs](../src/GakumasIl2CppProbe/Entrypoint.cs); periodic reads are in [StateReader.cs](../src/GakumasIl2CppProbe/StateReader.cs).

Normal acquisition waits four seconds after initialization, then reads once per second. It writes JSON when data changes, or every five seconds when unchanged. Writes finish in a temporary file before replacing the snapshot, preventing external applications from reading a partly written file.

The JSON is saved beside the Probe DLL. `GameStateReader` locates it through `target_assembly` in `doorstop_config.ini`.

Game updates can change type names or structures and make fields unavailable. If required modules or the IL2CPP runtime are unavailable at startup, the Probe records the result and stops initialization. It does not retry automatically.

## Using the library

`Read()` reads the latest state once; `WatchAsync()` returns updates continuously. `WatchAsync()` rereads on file changes and checks once per second even without a notification, so it can detect game exit or stopped updates. It may return identical data; callers decide whether to update their display or send anything.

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
| `ProduceProgress` | Scenario, difficulty, progress stage, action, and next audition |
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

For example, the same card details screen has different uses when opened from produce preparation or idol training. Its origin distinguishes those uses. Classification stops using an old origin after navigation to a different feature.

| Field | Meaning |
| --- | --- |
| `Screen.Kind` | Screen type classified by State |
| `Screen.Path` | Parent-child Presenter hierarchy leading to the current screen |
| `Screen.NavigationStack` | Navigation information used to identify the origin |
| `Screen.Title` | Page heading |
| `Screen.Overlay` | Modal or other content over the page |
| `Screen.ForegroundTitle` | Overlay heading when an overlay exists; otherwise, the page heading |

Presenter hierarchy and navigation history are separate from Unity's visual-object hierarchy. See [ScreenCatalog.cs](../src/GakumasGameState/ScreenCatalog.cs) for classification and [NavigationScope.cs](../src/GakumasGameState/NavigationScope.cs) for the applicable navigation history.

### Produce and replays

Produce data includes the scenario, difficulty, idol, progress stage, and time remaining until the next audition. The scenario determines whether progress uses weeks or days.

Normal produce progress and audition replays are handled separately. Contest and training also use the same audition Presenters, so a type name alone does not establish that produce is in progress. Replays do not reuse the player's active produce data.

Acquisition is implemented in [ProgressReader.cs](../src/GakumasIl2CppProbe/ProgressReader.cs). Scene and screen data may still be available when produce progress is not.

### Names and playback

Names, song titles, and credits distinguish displayed text from master-data names. For song titles, `DisplayedTitle` is the on-screen text; `MasterTitle` is the master-data name. Do not treat a master-data name as displayed text when the latter is unavailable.

An event commu's event name comes from the group containing the playing commu. Substituting the background event page's name could identify a different event, so the reader does not do that.

Position, duration, speed, and suspended playback are read from each player. A suspended live can mean that a skip-confirmation dialog is open; it does not imply the existence of a normal pause button.

| Target | Reader |
| --- | --- |
| Lives and waiting-to-start screens | [LiveReader.cs](../src/GakumasIl2CppProbe/LiveReader.cs) |
| Commu | [StoryProgressReader.cs](../src/GakumasIl2CppProbe/StoryProgressReader.cs) |
| Music | [MusicPlayerReader.cs](../src/GakumasIl2CppProbe/MusicPlayerReader.cs) |
| Media videos | [MediaReader.cs](../src/GakumasIl2CppProbe/MediaReader.cs) |

## Shared installation with RPC

State and RPC share the in-game Probe and loader. Their application files are stored separately. Uninstalling one product retains the shared files needed by the other.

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

## How UI diagnostics work

`ui-dump` captures Unity UI objects once for investigation. It is independent of normal acquisition and screen classification, and runs only when explicitly enabled. See [Inspecting UI structure](maintenance.md#inspecting-ui-structure) for setup and usage.

UI capture runs on Unity's main thread; JSON conversion and file writes run outside it. The Dobby hooking library detects calls to `UnitySynchronizationContext.Exec` to locate the main thread. The original game method runs before the Probe checks for capture requests.

The CLI and Probe exchange request and result JSON files. Request IDs, Probe session IDs, and game start times prevent results from different game sessions from being mixed.

UI diagnostic mode also detects game shutdown and waits for active reads before IL2CPP shuts down. **This shutdown handling applies only to UI diagnostic mode.** See [UiDumpService.cs](../src/GakumasIl2CppProbe/UiDumpService.cs) and [ReaderLifetime.cs](../src/GakumasIl2CppProbe/ReaderLifetime.cs).
