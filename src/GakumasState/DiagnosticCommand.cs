using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.Unicode;
using GakumasGameState.Diagnostics;
using GakumasStateLocalization;

internal static class DiagnosticCommand
{
    internal static async Task<int> RunAsync(string command, string[] args, string defaultRoot)
    {
        var helpKey = command == "inspect" ? "cli.inspectUsage" : command == "ui-dump" ? "cli.uiDumpUsage" : "cli.diagnosticsUsage";
        if (args is ["--help" or "-h"])
        {
            Console.WriteLine(StateLanguage.Text(helpKey));
            return 0;
        }
        var action = "";
        if (command == "diagnostics" && args is ["start" or "stop" or "status", ..])
        {
            action = args[0];
            args = args[1..];
        }
        string? root = null;
        string? output = null;
        string? request = null;
        var inactive = false;
        for (var index = 0; index < args.Length; index++)
        {
            if (command == "ui-dump" && args[index] == "--include-inactive" && !inactive)
                inactive = true;
            else if (args[index] == "--output" && output is null && index + 1 < args.Length && !args[index + 1].StartsWith("--", StringComparison.Ordinal))
                output = args[++index];
            else if (command == "inspect" && args[index] == "--request" && request is null && index + 1 < args.Length && !args[index + 1].StartsWith("--", StringComparison.Ordinal))
                request = args[++index];
            else if (!args[index].StartsWith("--", StringComparison.Ordinal) && root is null)
                root = args[index];
            else
                return Usage();
        }
        if ((command == "inspect" && request is null) || (command == "diagnostics" && action.Length == 0))
            return Usage();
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
            var options = new JsonSerializerOptions(JsonSerializerDefaults.Web)
            {
                WriteIndented = true,
                Encoder = JavaScriptEncoder.Create(UnicodeRanges.All),
                UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow,
            };
            var client = new DiagnosticsClient(root);
            object result;
            if (command == "inspect")
            {
                using var stream = File.OpenRead(request!);
                if (stream.Length > 65536)
                    throw new InvalidDataException("diagnostics_request_too_large");
                var query = await JsonSerializer.DeserializeAsync<InspectionQuery>(stream, options, cancellation.Token)
                    ?? throw new ArgumentException("diagnostics_invalid_query");
                result = await client.InspectAsync(query, cancellation.Token);
            }
            else if (command == "ui-dump")
                result = await new UiDumpClient(root).CaptureAsync(inactive, cancellation.Token);
            else
                result = action switch
                {
                    "start" => await client.StartAsync(cancellation.Token),
                    "stop" => await client.StopAsync(cancellation.Token),
                    _ => client.Status(),
                };
            var json = JsonSerializer.Serialize(result, options);
            if (destination is null)
                Console.WriteLine(json);
            else
                await File.WriteAllTextAsync(destination, json + "\n", cancellation.Token);
            var status = result switch { InspectionResult inspection => inspection.Status, UiDumpResult ui => ui.Status, _ => "complete" };
            return status is "complete" or "partial" ? 0 : 1;
        }
        catch (OperationCanceledException) when (cancellation.IsCancellationRequested) { return 130; }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or InvalidOperationException or
            TimeoutException or JsonException or ArgumentException or NotSupportedException)
        {
            Console.Error.WriteLine(StateLanguage.Text("cli.diagnosticsFailed", new { reason = error.Message }));
            return 1;
        }
        finally { Console.CancelKeyPress -= onCancel; }

        int Usage()
        {
            Console.Error.WriteLine(StateLanguage.Text(helpKey));
            return 2;
        }
    }
}
