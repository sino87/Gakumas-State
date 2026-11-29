using Spectre.Console;
using Spectre.Console.Rendering;

namespace GakumasInstallation;

internal static class SetupLogo
{
    public static string[] Render(string name, IAnsiConsole console)
    {
        var words = name.ToUpperInvariant().Split(' ', StringSplitOptions.RemoveEmptyEntries)
            .Select(word =>
            {
                IRenderable text = new FigletText(word)
                {
                    LayoutMode = FigletLayoutMode.Smushed,
                    Justification = Justify.Left,
                };
                var lines = Segment.SplitLines(text.Render(RenderOptions.Create(console), int.MaxValue))
                    .Select(line => string.Concat(line.Select(segment => segment.Text)).TrimEnd()).ToArray();
                return (Lines: lines, Width: lines.Max(line => line.Length));
            }).ToArray();
        return Enumerable.Range(0, words[0].Lines.Length)
            .Select(row => string.Join(" ", words.Select(word => word.Lines[row].PadRight(word.Width))).TrimEnd())
            .Where(line => line.Length > 0).ToArray();
    }
}
