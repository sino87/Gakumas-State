# Gakumas State

English | [日本語](README.ja.md)

A C# library for reading the current screen and gameplay state of Gakumas DMM. Includes a CLI and TUI for viewing the results.

## Requirements

- Windows (x64)
- Gakumas DMM
- [.NET 10 Runtime (Windows x64)](https://dotnet.microsoft.com/en-us/download/dotnet/10.0)

## Installation

1. Close the game.
2. Download the ZIP from [Releases](https://github.com/sino87/Gakumas-State/releases) and extract it.
3. Run `GakumasStateSetup.exe` to install.
4. Launch the game and select "Open TUI" in setup to view your gameplay state.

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

For developers: [Architecture](docs/architecture.md) / [Development and maintenance](docs/maintenance.md)

## License

[MIT](LICENSE)

This is an unofficial project and is not affiliated with Bandai Namco Entertainment or QualiArts. Copyrights to game data and in-game assets belong to their respective owners.

The maintainers and contributors accept no liability for any damages arising from the use of this software or its source code.
