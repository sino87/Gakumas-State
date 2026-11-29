using System.Globalization;
using System.Text;
using Spectre.Console;
using Spectre.Console.Rendering;

namespace GakumasInstallation;

internal sealed class SetupTerminal(IAnsiConsole console, ISetupLanguage language, string appName, string? version = null)
{
    private enum View { Menu, MainMenu, Path, Message }
    private static readonly Color Accent = new(243, 152, 0);
    private static readonly Style Selected = new(Color.Black, Accent, Decoration.Bold);
    private readonly string[] logo = SetupLogo.Render(appName, console);
    private int LogoWidth => logo.Max(line => line.Length);
    private int Width => Math.Max(1, Math.Min(Math.Max(72, LogoWidth), console.Profile.Width - 5));
    private bool ShowLogo => Width >= LogoWidth && console.Profile.Height >= 28;
    private int LogoRows => ShowLogo ? logo.Length + 1 : 0;

    public int Select(IReadOnlyList<string> choices, int selected = 0, string? caption = null,
        string? path = null, string? message = null, int sectionBreak = -1, bool exitOnEscape = false)
    {
        selected = Math.Clamp(selected, 0, choices.Count - 1);
        return ReadInput(() => Frame(choices, selected, caption, path, message, sectionBreak,
            view: exitOnEscape ? View.MainMenu : View.Menu), key =>
        {
            switch (key?.Key)
            {
                case null:
                case ConsoleKey.Escape: return (true, -1);
                case ConsoleKey.Enter: return (true, selected);
                case ConsoleKey.UpArrow: selected = (selected + choices.Count - 1) % choices.Count; break;
                case ConsoleKey.DownArrow: selected = (selected + 1) % choices.Count; break;
                case ConsoleKey.Home: selected = 0; break;
                case ConsoleKey.End: selected = choices.Count - 1; break;
            }
            return (false, 0);
        });
    }

    public string? ReadPath(string value)
    {
        var cursor = value.Length;
        var selectAll = false;
        return ReadInput<string?>(Render, key =>
        {
            if (key is { Key: ConsoleKey.A, Modifiers: ConsoleModifiers.Control })
            {
                selectAll = true;
                return (false, null);
            }
            if (selectAll && key is { } pressed &&
                (pressed.Key is ConsoleKey.Backspace or ConsoleKey.Delete || !char.IsControl(pressed.KeyChar)))
            {
                value = "";
                cursor = 0;
            }
            selectAll = false;
            switch (key?.Key)
            {
                case null:
                case ConsoleKey.Escape: return (true, null);
                case ConsoleKey.Enter: return (true, value);
                case ConsoleKey.Home: cursor = 0; break;
                case ConsoleKey.End: cursor = value.Length; break;
                case ConsoleKey.LeftArrow: cursor = Previous(cursor); break;
                case ConsoleKey.RightArrow: cursor = Next(cursor); break;
                case ConsoleKey.Backspace when cursor > 0:
                    var previous = Previous(cursor);
                    value = value.Remove(previous, cursor - previous);
                    cursor = previous;
                    break;
                case ConsoleKey.Delete when cursor < value.Length:
                    value = value.Remove(cursor, Next(cursor) - cursor);
                    break;
                default:
                    if (key is { KeyChar: >= ' ' } character && character.KeyChar != '\u007f')
                    {
                        value = value.Insert(cursor, character.KeyChar.ToString());
                        cursor++;
                    }
                    break;
            }
            return (false, null);
        });

        int Previous(int index) => Math.Max(0, index - (index >= 2 && char.IsSurrogatePair(value, index - 2) ? 2 : 1));
        int Next(int index) => Math.Min(value.Length, index + (index < value.Length - 1 && char.IsSurrogatePair(value, index) ? 2 : 1));
        IRenderable Render()
        {
            var length = cursor < value.Length ? Next(cursor) - cursor : 0;
            var prefix = value[..cursor];
            while (prefix.GetCellWidth() >= Width)
                prefix = prefix[(char.IsSurrogatePair(prefix, 0) ? 2 : 1)..];
            var caret = length == 0 ? " " : value.Substring(cursor, length);
            var suffix = Clip(value[(cursor + length)..], Width - prefix.GetCellWidth() - caret.GetCellWidth());
            var input = new Markup(selectAll ? $"[black on #f39800]{Markup.Escape(Clip(value, Width))}[/]" :
                $"{Markup.Escape(prefix)}[black on #f39800]{Markup.Escape(caret)}[/]{Markup.Escape(suffix)}")
                .Overflow(Overflow.Ellipsis);
            return Frame([], 0, message: language.Get("setup.enterGame"), input: input, view: View.Path);
        }
    }

    public void ShowMessage(string message)
    {
        var scroll = 0;
        var visible = 1;
        var lines = Array.Empty<string>();
        ReadInput(Render, key =>
        {
            switch (key?.Key)
            {
                case null:
                case ConsoleKey.Enter:
                case ConsoleKey.Escape: return (true, 0);
                case ConsoleKey.UpArrow: scroll--; break;
                case ConsoleKey.DownArrow: scroll++; break;
                case ConsoleKey.PageUp: scroll -= visible; break;
                case ConsoleKey.PageDown: scroll += visible; break;
                case ConsoleKey.Home: scroll = 0; break;
                case ConsoleKey.End: scroll = lines.Length; break;
            }
            return (false, 0);
        });

        IRenderable Render()
        {
            var text = ((IRenderable)new Text(message, new Style(Accent))).Render(RenderOptions.Create(console), Width);
            lines = Segment.SplitLines(text).Select(line => string.Concat(line.Select(segment => segment.Text))).ToArray();
            visible = Math.Max(1, console.Profile.Height - 9 - LogoRows);
            scroll = Math.Clamp(scroll, 0, Math.Max(0, lines.Length - visible));
            var body = lines.Skip(scroll).Take(visible).Select(line => (IRenderable)new Text(line, new Style(Accent))).ToList();
            if (lines.Length > visible)
                body.Add(new Text($"{scroll + 1}–{Math.Min(lines.Length, scroll + visible)} / {lines.Length}", new Style(decoration: Decoration.Dim)));
            return Frame([], 0, input: new Rows(body), view: View.Message);
        }
    }

    private T ReadInput<T>(Func<IRenderable> render, Func<ConsoleKeyInfo?, (bool Complete, T Value)> handle) =>
        console.Live(render()).AutoClear(true).StartAsync(async context =>
        {
            context.Refresh();
            var size = (console.Profile.Width, console.Profile.Height);
            var next = console.Input.ReadKeyAsync(true, CancellationToken.None);
            while (true)
            {
                await Task.WhenAny(next, Task.Delay(100));
                if (next.IsCompleted)
                {
                    var result = handle(await next);
                    if (result.Complete)
                        return result.Value;
                    context.UpdateTarget(render());
                    next = console.Input.ReadKeyAsync(true, CancellationToken.None);
                }
                if (size != (console.Profile.Width, console.Profile.Height))
                {
                    size = (console.Profile.Width, console.Profile.Height);
                    context.UpdateTarget(render());
                }
            }
        }).GetAwaiter().GetResult();

    public void Run(string label, Action action) => console.Live(Frame([], 0, message: label)).AutoClear(true)
        .StartAsync(async context =>
        {
            var operation = Task.Run(action);
            var frame = 0;
            while (!operation.IsCompleted)
            {
                context.UpdateTarget(Frame([], 0, message: $"{Spinner.Known.Dots.Frames[frame++ % Spinner.Known.Dots.Frames.Count]}  {label}"));
                await Task.WhenAny(operation, Task.Delay(80));
            }
            await operation;
        }).GetAwaiter().GetResult();

    private IRenderable Frame(IReadOnlyList<string> choices, int selected, string? caption = null,
        string? path = null, string? message = null, int sectionBreak = -1, IRenderable? input = null, View view = View.Menu)
    {
        var width = Width;
        var rows = new List<IRenderable>();
        if (ShowLogo)
        {
            rows.Add(new Text(string.Join("\n", logo), new Style(Accent)));
            rows.Add(Text.Empty);
        }
        var suffix = version is null ? "" : $"  v{version}";
        var title = new Paragraph().Append(Clip(language.Get("setup.title"), width - suffix.Length), new Style(Accent, decoration: Decoration.Bold));
        title.Append(suffix);
        rows.Add(title);
        rows.Add(Text.Empty);
        if (caption is not null)
            rows.Add(new Text(Clip(caption, width)));
        if (path is not null)
            rows.Add(new Text(Clip(path, width), new Style(decoration: Decoration.Dim)));
        rows.Add(new Rule().RuleStyle(new Style(Accent)));
        var notice = string.IsNullOrEmpty(message) ? [] : message.ReplaceLineEndings("\n").Split('\n');
        if (notice.Length > 0)
        {
            rows.AddRange(notice.Select(line => new Text(Clip(line, width), new Style(Accent))));
            rows.Add(Text.Empty);
        }
        if (input is not null)
            rows.Add(input);
        var visible = Math.Max(1, console.Profile.Height - 10 - LogoRows - (notice.Length == 0 ? 0 : notice.Length + 1));
        var start = Math.Clamp(selected - visible / 2, 0, Math.Max(0, choices.Count - visible));
        for (var index = start; index < Math.Min(choices.Count, start + visible); index++)
        {
            if (index == sectionBreak && index > start)
                rows.Add(Text.Empty);
            rows.Add(new Text(Clip($"{(index == selected ? " › " : "   ")}{choices[index]} ", width), index == selected ? Selected : Style.Plain));
        }
        rows.Add(Text.Empty);
        rows.Add(new Rule().RuleStyle(new Style(decoration: Decoration.Dim)));
        if (choices.Count > 0 || input is not null)
        {
            var key = view switch { View.MainMenu => "setup.mainKeys", View.Path => "setup.pathKeys", View.Message => "setup.messageKeys", _ => "setup.keys" };
            var keys = language.Get(key);
            if (keys.GetCellWidth() > width)
                keys = view == View.Path ? "←→  Enter  Esc" : "↑↓  Enter  Esc";
            rows.Add(new Text(Clip(keys, width), new Style(decoration: Decoration.Dim)));
        }
        return new Padder(new Panel(new Rows(rows)) { Width = width + 2 }.Border(BoxBorder.None).Padding(0, 0), new Padding(2, 1, 0, 0));
    }

    private static string Clip(string value, int width)
    {
        if (width <= 0)
            return "";
        if (value.GetCellWidth() <= width)
            return value;
        var result = new StringBuilder();
        var elements = StringInfo.GetTextElementEnumerator(value);
        var cells = 0;
        while (elements.MoveNext())
        {
            var element = elements.GetTextElement();
            cells += element.GetCellWidth();
            if (cells >= width)
                break;
            result.Append(element);
        }
        return result.Append('…').ToString();
    }
}
