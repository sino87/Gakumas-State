using System.ComponentModel;
using System.Text.Json;
using Spectre.Console;

namespace GakumasInstallation;

public sealed record SetupLanguage(string Code, string NativeName);
public interface ISetupLanguage
{
    string Code { get; }
    IReadOnlyList<SetupLanguage> Languages { get; }
    string Get(string key, object? values = null);
    void Select(string code);
}

public sealed record SetupActions(Func<InstallationStatus> Inspect, Func<string?> Install, Action Uninstall, Action? Launch);

public static class SetupMenu
{
    public static void Run(ReleasePackage package, Func<string, SetupActions> create, ISetupLanguage language)
    {
        AnsiConsole.AlternateScreen(() =>
        {
            SetupWindow.Configure();
            RunMenu(package, create, language);
        });
    }

    private static void RunMenu(ReleasePackage package, Func<string, SetupActions> create, ISetupLanguage language)
    {
        var gameRoot = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "gakumas");
        var selected = 0;
        var message = "";
        var appName = package.Product == "rpc" ? "Gakumas RPC DMM" : "Gakumas State";
        var terminal = new SetupTerminal(AnsiConsole.Console, language, appName, package.Version);
        while (true)
        {
            var actions = create(gameRoot);
            InstallationStatus? status = null;
            string caption;
            try
            {
                status = actions.Inspect();
                var changingProduct = status.Pending?.Product ?? status.Removing;
                caption = changingProduct is not null && changingProduct != package.Product
                    ? language.Get("setup.otherOperation", new { product = changingProduct == "rpc" ? "Gakumas RPC DMM" : "Gakumas State" })
                    : status.Removing is not null ? language.Get("setup.removing")
                    : status.Pending is { } pending ? language.Get("setup.installingVersion", new { version = pending.Version }) :
                    status.Version is { } version ? language.Get("setup.installedVersion", new { caption = $"v{version}" }) : language.Get("setup.notInstalled");
            }
            catch (Exception error) when (IsError(error))
            {
                caption = ErrorMessage(error, language);
                terminal.ShowMessage(caption);
                message = "";
            }
            var menu = new List<(string Label, Action? Run)>();
            if (status?.EntryPoint is not null && actions.Launch is { } launch)
                menu.Add((language.Get("setup.launch"), launch));
            if (status is { Removing: null } &&
                (status.Pending is null || status.Pending.Product == package.Product && status.Pending.Id == package.Id) &&
                (status.Version is null || Version.Parse(package.Version) >= Version.Parse(status.Version)))
            {
                var key = status.Pending is not null ? "setup.resume" : status.Version is null ? "setup.install" :
                    Version.Parse(package.Version) > Version.Parse(status.Version) ? "setup.update" : "setup.repair";
                menu.Add((language.Get(key), () =>
                {
                    string? warning = null;
                    terminal.Run(language.Get(key), () => warning = actions.Install());
                    message = language.Get("setup.installed", new { version = package.Version });
                    if (warning is not null)
                        terminal.ShowMessage(warning);
                }));
            }
            if (status is not null &&
                (status.Pending is null || status.Pending.Product == package.Product) &&
                (status.Removing is null || status.Removing == package.Product) &&
                (status.Version is not null || status.Pending is not null || status.Removing is not null))
                menu.Add((language.Get("setup.uninstall"), () =>
                {
                    if (terminal.Select([language.Get("ui.cancel"), language.Get("setup.uninstall")],
                        message: language.Get("setup.confirmUninstall")) != 1)
                        return;
                    terminal.Run(language.Get("setup.uninstall"), actions.Uninstall);
                    message = language.Get("setup.uninstalled");
                    selected = 0;
                }));
            var sectionBreak = menu.Count;
            menu.Add((language.Get("setup.selectGame"), () =>
            {
                if (terminal.ReadPath(gameRoot) is { Length: > 0 } path)
                {
                    gameRoot = Path.GetFullPath(path.Trim().Trim('"'));
                    message = "";
                }
                selected = 0;
            }));
            var nativeName = language.Languages.Single(locale => locale.Code == language.Code).NativeName;
            menu.Add(($"{language.Get("ui.language")}   {nativeName}", () => { ChooseLanguage(language, terminal); message = ""; }));
            menu.Add((language.Get("ui.exit"), null));
            selected = terminal.Select(menu.Select(item => item.Label).ToArray(), selected, caption, gameRoot, message, sectionBreak, exitOnEscape: true);
            if (selected < 0 || menu[selected].Run is not { } action)
                return;
            try { action(); }
            catch (Exception error) when (IsError(error))
            {
                terminal.ShowMessage(ErrorMessage(error, language));
                message = "";
            }
        }
    }

    public static void SelectLanguage(ISetupLanguage language, string appName)
    {
        AnsiConsole.Clear();
        ChooseLanguage(language, new SetupTerminal(AnsiConsole.Console, language, appName));
    }

    private static void ChooseLanguage(ISetupLanguage language, SetupTerminal terminal)
    {
        var locales = language.Languages;
        var selected = Math.Max(0, locales.ToList().FindIndex(locale => locale.Code == language.Code));
        selected = terminal.Select(locales.Select(locale => locale.NativeName).ToArray(), selected, message: language.Get("ui.language"));
        if (selected >= 0)
            language.Select(locales[selected].Code);
    }

    public static bool IsError(Exception error) => error is IOException or InvalidDataException or UnauthorizedAccessException or
        ArgumentException or InvalidOperationException or Win32Exception or JsonException or NotSupportedException;

    public static string ErrorMessage(Exception error, ISetupLanguage language)
    {
        if (error is not InstallationException installation)
            return error.Message;

        var values = installation.Values is ApplicationNames names
            ? new { apps = string.Join("\n", names.Keys.Select(key => "• " + language.Get(key))) }
            : installation.Values;
        return language.Get(installation.Key, values);
    }
}
