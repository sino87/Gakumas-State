using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.Unicode;
using GakumasGameState;
using GakumasInstallation;
using GakumasStateLocalization;

Console.OutputEncoding = Encoding.UTF8;
try { StateLanguage.Current.Read(); }
catch (Exception error) when (SetupMenu.IsError(error))
{
    Console.Error.WriteLine(SetupMenu.ErrorMessage(error, StateLanguage.Current));
    return 1;
}
var usage = StateLanguage.Text("cli.usage");
if (args is ["-h" or "--help"])
{
    Console.WriteLine(usage);
    return 0;
}

var command = args.Length > 0 ? args[0] : "tui";
if (command is "ui-dump" or "inspect" or "diagnostics")
    return await DiagnosticCommand.RunAsync(command, args[1..], FindGameRoot());
if (args.Length > 2 || command is not ("tui" or "state" or "doctor" or "watch"))
{
    Console.Error.WriteLine(usage);
    return 2;
}

if (command == "tui" && (Console.IsInputRedirected || Console.IsOutputRedirected))
{
    Console.Error.WriteLine(StateLanguage.Text("cli.interactive"));
    return 2;
}

string installRoot;
try
{
    installRoot = args.Length == 2 ? Path.GetFullPath(args[1]) :
        FindGameRoot();
}
catch (Exception error) when (error is ArgumentException or NotSupportedException or PathTooLongException)
{
    Console.Error.WriteLine(StateLanguage.Text("cli.invalidPath"));
    return 2;
}

if (!File.Exists(Path.Combine(installRoot, "gakumas.exe")))
{
    Console.Error.WriteLine(StateLanguage.Text("ui.gameMissing"));
    return 2;
}

var source = new GameStateReader(installRoot);
var json = new JsonSerializerOptions(JsonSerializerDefaults.Web)
{
    Encoder = JavaScriptEncoder.Create(UnicodeRanges.All),
};
json.Converters.Add(new JsonStringEnumConverter(JsonNamingPolicy.CamelCase));

switch (command)
{
    case "state":
        Console.WriteLine(JsonSerializer.Serialize(source.Read(), json));
        break;
    case "doctor":
        Console.WriteLine(JsonSerializer.Serialize(source.Diagnose(), json));
        break;
    case "watch":
    case "tui":
        using (var cancellation = new CancellationTokenSource())
        {
            ConsoleCancelEventHandler onCancel = (_, eventArgs) =>
            {
                eventArgs.Cancel = true;
                cancellation.Cancel();
            };
            Console.CancelKeyPress += onCancel;
            try
            {
                if (command == "tui")
                    await TerminalView.RunAsync(source, installRoot, json, cancellation.Token);
                else
                    await WatchAsync(source, json, cancellation.Token);
            }
            catch (OperationCanceledException) when (cancellation.IsCancellationRequested) { }
            catch (IOException error) when (command == "tui")
            {
                Console.Error.WriteLine(error.Message);
                return 1;
            }
            finally { Console.CancelKeyPress -= onCancel; }
        }
        break;
}

return 0;

static string FindGameRoot()
{
    var directory = new DirectoryInfo(AppContext.BaseDirectory);
    while (directory is not null)
    {
        if (File.Exists(Path.Combine(directory.FullName, "gakumas.exe")))
            return directory.FullName;
        directory = directory.Parent;
    }
    return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "gakumas");
}

static async Task WatchAsync(GameStateReader source, JsonSerializerOptions json, CancellationToken cancellationToken)
{
    string? previous = null;
    await foreach (var result in source.WatchAsync(cancellationToken))
    {
        var change = ScreenObservation.Capture(result);
        var snapshot = JsonSerializer.Serialize(change, json);
        if (snapshot == previous)
            continue;

        Console.WriteLine(JsonSerializer.Serialize(new { ObservedAt = DateTimeOffset.UtcNow, Change = change }, json));
        previous = snapshot;
    }
}
