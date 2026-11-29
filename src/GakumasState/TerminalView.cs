using System.Runtime.InteropServices;
using System.Text;
using System.Text.Json;
using GakumasGameState;
using GakumasInstallation;
using GakumasStateLocalization;
using static GakumasStateLocalization.StateLanguage;

internal static class TerminalView
{
    private const int MaxHistory = 100;
    private const int StandardOutput = -11;
    private const uint EnableVirtualTerminalProcessing = 0x0004;
    private enum Tab { Screen, Doctor, History }

    public static async Task RunAsync(
        GameStateReader source, string installRoot, JsonSerializerOptions json, CancellationToken cancellationToken)
    {
        using var session = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        await using var updates = source.WatchAsync(session.Token).GetAsyncEnumerator();
        var history = new List<string>();
        var current = new GameStateReadResult(GameStateReadStatus.Starting);
        var tab = Tab.Screen;
        var scroll = 0;
        string? previousUpdate = null;
        string? previousFrame = null;
        var previousSize = (Width: 0, Height: 0);
        var output = GetStdHandle(StandardOutput);
        if (!GetConsoleMode(output, out var mode) || !SetConsoleMode(output, mode | EnableVirtualTerminalProcessing))
            throw new IOException(Text("tui.unsupported"));

        var next = updates.MoveNextAsync().AsTask();

        try
        {
            Console.Write("\x1b[?1049h\x1b[?25l");
            while (!session.IsCancellationRequested)
            {
                var redraw = false;
                if (next.IsCompleted)
                {
                    if (!await next)
                        break;

                    current = updates.Current;
                    var signature = JsonSerializer.Serialize(ScreenObservation.Capture(current), json);
                    if (signature != previousUpdate)
                    {
                        if (scroll > 0)
                            scroll++;
                        history.Insert(0, DescribeTransition(current));
                        if (history.Count > MaxHistory)
                            history.RemoveAt(MaxHistory);
                        previousUpdate = signature;
                    }
                    next = updates.MoveNextAsync().AsTask();
                    redraw = true;
                }

                while (Console.KeyAvailable)
                {
                    var key = Console.ReadKey(intercept: true).Key;
                    if (key is ConsoleKey.Q or ConsoleKey.Escape)
                        return;
                    if (key == ConsoleKey.L)
                    {
                        Console.Write("\x1b[?25h");
                        try { SetupMenu.SelectLanguage(StateLanguage.Current, "Gakumas State"); }
                        finally { Console.Write("\x1b[?25l"); }
                        previousFrame = null;
                    }

                    var selected = key switch
                    {
                        ConsoleKey.D1 or ConsoleKey.NumPad1 => Tab.Screen,
                        ConsoleKey.D2 or ConsoleKey.NumPad2 => Tab.Doctor,
                        ConsoleKey.D3 or ConsoleKey.NumPad3 => Tab.History,
                        _ => tab,
                    };
                    if (selected != tab)
                        scroll = 0;
                    tab = selected;
                    if (tab == Tab.History)
                        scroll = key switch
                        {
                            ConsoleKey.UpArrow => scroll - 1,
                            ConsoleKey.DownArrow => scroll + 1,
                            ConsoleKey.Home => 0,
                            ConsoleKey.End => history.Count,
                            _ => scroll,
                        };
                    redraw = true;
                }

                var size = (Width: Math.Max(0, Console.WindowWidth - 1), Height: Math.Max(0, Console.WindowHeight - 1));
                if (redraw || size != previousSize)
                {
                    var lines = new List<string> { "Gakumas State", GetTabs(tab), "" };
                    if (tab == Tab.Doctor)
                        AddDiagnostics(lines, source.Diagnose(), installRoot);
                    else if (tab == Tab.History)
                    {
                        var visible = Math.Max(1, size.Height - lines.Count);
                        scroll = Math.Clamp(scroll, 0, Math.Max(0, history.Count - visible));
                        lines.AddRange(history.Skip(scroll).Take(visible));
                    }
                    else
                        AddScreen(lines, current);

                    var frame = BuildFrame(lines, size.Width, size.Height);
                    if (frame != previousFrame || size != previousSize)
                    {
                        Console.Write("\x1b[H");
                        Console.Write(frame);
                        previousFrame = frame;
                        previousSize = size;
                    }
                }

                await Task.WhenAny(next, Task.Delay(100, session.Token));
            }
        }
        finally
        {
            session.Cancel();
            try { await next; }
            catch (OperationCanceledException) when (session.IsCancellationRequested) { }
            finally
            {
                Console.Write("\x1b[?25h\x1b[?1049l");
                SetConsoleMode(output, mode);
            }
        }
    }

    private static string GetTabs(Tab tab) =>
        string.Join("  ", new[] { Text("tui.tabs.screen"), Text("tui.tabs.doctor"), Text("tui.tabs.history") }
            .Select((label, index) => index == (int)tab ? $"[{label}]" : label)) +
        (tab == Tab.History ? "  " + Text("tui.scroll") : "") + "  " + Text("tui.keys");

    private static void AddScreen(List<string> lines, GameStateReadResult result)
    {
        var state = result.State;
        var screen = state?.Screen;
        lines.Add(Label("tui.status", DescribeStatus(result.Status)));
        if (state is null)
            return;

        lines.Add(Label("tui.scene", state.SceneKind));
        if (screen is not null)
        {
            lines.Add(Label("tui.kind", screen.Kind));
            lines.Add(Label("tui.title", screen.Title ?? "—"));
            lines.Add(Label("tui.id", screen.Id ?? "—"));
            if (screen.Overlay is { } overlay)
                lines.Add(Label("tui.modal", overlay.Title ?? overlay.Id));
            if (screen.NavigationCharacterName is { } name)
                lines.Add(Label("tui.idol", name));
            if (screen.GetActiveNavigationStack() is { Count: > 0 } navigation)
            {
                lines.Add("");
                lines.Add(Text("tui.navigation"));
                foreach (var presenter in navigation)
                    lines.Add($"  {ShortName(presenter)}");
            }
            if (screen.Path.Count > 0)
            {
                lines.Add("");
                lines.Add(Text("tui.tree"));
                foreach (var presenter in screen.Path)
                    lines.Add($"  {ShortName(presenter)}");
            }
        }

        if (result.Loading is { IsActive: true } loading)
            lines.Add(Label("tui.loading", ShortName(loading.View) ?? Text("tui.processing")));
    }

    private static void AddDiagnostics(List<string> lines, GameStateDiagnostics diagnostic, string installRoot)
    {
        lines.Add(Label("tui.status", DescribeStatus(diagnostic.Status)));
        lines.Add(Label("tui.gameRoot", installRoot));
        lines.Add(Label("tui.started", DescribeTime(diagnostic.GameStartedAt)));
        lines.Add(Label("tui.config", Text("config." + diagnostic.ProbeConfiguration)));
        lines.Add(Label("tui.updated", DescribeTime(diagnostic.SnapshotUpdatedAt)));
        lines.Add("");
        lines.Add(Text("tui.probe"));
        lines.Add($"  {DescribePath(installRoot, diagnostic.ProbeAssembly)}");
        lines.Add(Text("tui.snapshot"));
        lines.Add($"  {DescribePath(installRoot, diagnostic.SnapshotPath)}");
    }

    private static string DescribeTransition(GameStateReadResult result)
    {
        var screen = result.State?.Screen;
        var title = screen?.Title ?? screen?.HomePage?.ToString() ?? ShortName(screen?.Presenter) ??
            result.State?.SceneKind.ToString() ?? DescribeStatus(result.Status);
        var overlay = screen?.Overlay is { } popup ? $"  /  {popup.Title ?? ShortName(popup.Id)}" : "";
        var loading = result.Loading is { IsActive: true } ? $"  [{Text("tui.loading")}]" : "";
        return $"{DateTime.Now:HH:mm:ss.fff}  {title}{overlay}{loading}";
    }

    private static string DescribeStatus(GameStateReadStatus status) => Text("status." + status);
    private static string Label(string key, object? value) => $"{Text(key)}  {value}";

    private static string DescribeTime(DateTime? time) => time?.ToLocalTime().ToString("yyyy-MM-dd HH:mm:ss") ?? "—";

    private static string DescribePath(string installRoot, string? path) =>
        path is null ? "—" : Path.GetRelativePath(installRoot, path);

    private static string? ShortName(string? name) => name is null ? null : name[(name.LastIndexOf('.') + 1)..];

    private static string BuildFrame(IReadOnlyList<string> lines, int width, int height)
    {
        var frame = new StringBuilder();
        for (var row = 0; row < height; row++)
        {
            if (row > 0)
                frame.AppendLine();
            frame.Append("\x1b[2K");

            var remaining = width;
            if (row < lines.Count)
            {
                foreach (var rune in lines[row].ReplaceLineEndings(" ").EnumerateRunes())
                {
                    if (Rune.IsControl(rune))
                        continue;
                    var columns = rune.IsAscii ? 1 : 2;
                    if (columns > remaining)
                        break;
                    frame.Append(rune.ToString());
                    remaining -= columns;
                }
            }
        }
        return frame.ToString();
    }

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern IntPtr GetStdHandle(int standardHandle);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool GetConsoleMode(IntPtr console, out uint mode);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool SetConsoleMode(IntPtr console, uint mode);
}
