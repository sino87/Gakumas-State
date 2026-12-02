using System.Text.Json;
using System.Text.Encodings.Web;
using System.Text.Unicode;
using GakumasGameState.Diagnostics;
using GakumasStateLocalization;

internal static class UiDumpCommand
{
    internal static async Task<int> RunAsync(string[] args, string defaultRoot)
    {
        if (args is ["--help" or "-h"])
        {
            Console.WriteLine(StateLanguage.Text("cli.uiDumpUsage"));
            return 0;
        }
        string? root = null;
        string? output = null;
        var includeInactive = false;
        for (var index = 0; index < args.Length; index++)
        {
            if (args[index] == "--include-inactive" && !includeInactive)
                includeInactive = true;
            else if (args[index] == "--output" && output is null && index + 1 < args.Length && !args[index + 1].StartsWith("--", StringComparison.Ordinal))
                output = args[++index];
            else if (!args[index].StartsWith("--", StringComparison.Ordinal) && root is null)
                root = args[index];
            else
            {
                Console.Error.WriteLine(StateLanguage.Text("cli.uiDumpUsage"));
                return 2;
            }
        }

        using var cancellation = new CancellationTokenSource();
        ConsoleCancelEventHandler onCancel = (_, eventArgs) =>
        {
            eventArgs.Cancel = true;
            cancellation.Cancel();
        };
        Console.CancelKeyPress += onCancel;
        try
        {
            root = Path.GetFullPath(root ?? defaultRoot);
            if (!File.Exists(Path.Combine(root, "gakumas.exe")))
            {
                Console.Error.WriteLine(StateLanguage.Text("ui.gameMissing"));
                return 2;
            }
            var destination = output is null ? null : Path.GetFullPath(output);
            var result = await new UiDumpClient(root).CaptureAsync(includeInactive, cancellation.Token);
            var json = JsonSerializer.Serialize(result, new JsonSerializerOptions(JsonSerializerDefaults.Web)
            {
                WriteIndented = true,
                Encoder = JavaScriptEncoder.Create(UnicodeRanges.All),
            });
            if (destination is null)
                Console.WriteLine(json);
            else
                await File.WriteAllTextAsync(destination, json + "\n", cancellation.Token);
            return result.Status is "complete" or "partial" ? 0 : 1;
        }
        catch (OperationCanceledException) when (cancellation.IsCancellationRequested) { return 130; }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or InvalidOperationException or
            TimeoutException or JsonException or ArgumentException or NotSupportedException)
        {
            Console.Error.WriteLine(StateLanguage.Text("cli.uiDumpFailed", new { reason = error.Message }));
            return 1;
        }
        finally { Console.CancelKeyPress -= onCancel; }
    }
}
