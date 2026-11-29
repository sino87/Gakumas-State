# Gakumas State

English | [日本語](README.ja.md)

A C# library for reading the current screen and gameplay state of Gakumas DMM.

## Requirements

- Windows (x64)
- Gakumas DMM
- [.NET 10 Runtime (Windows x64)](https://dotnet.microsoft.com/en-us/download/dotnet/10.0)

## Installation

Close the game, download and extract the ZIP from [Releases](https://github.com/sino87/Gakumas-State/releases), and run `GakumasStateSetup.exe`.
After installation, launch the game and select "Open TUI" in the setup to view your gameplay state.

You can also use `GakumasStateSetup.exe` to update, repair, or uninstall.

## Using the C# library

Add a reference to [`src/GakumasGameState`](src/GakumasGameState).

```csharp
using GakumasGameState;

var reader = new GameStateReader(gamePath);
var result = reader.Read();
Console.WriteLine(result.State?.Screen?.Title);
```

Run `GakumasState.exe --help` for CLI usage.

See [Architecture](docs/architecture.md) for how it works and [Building and releasing](docs/maintenance.md) for build instructions.

## License

[MIT](LICENSE)

This is an unofficial project and is not affiliated with Bandai Namco Entertainment or QualiArts. Copyrights to game data and in-game assets belong to their respective owners.

The maintainers and contributors accept no liability for any damages arising from the use of this software or its source code.
