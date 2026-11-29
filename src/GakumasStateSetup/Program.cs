using System.Diagnostics;
using System.Text;
using GakumasInstallation;
using GakumasStateLocalization;

Console.InputEncoding = Encoding.UTF8;
Console.OutputEncoding = Encoding.UTF8;
try
{
    if (args is not ["--verify-package"])
        StateLanguage.Current.Read();
    var root = AppContext.BaseDirectory;
    var package = ReleasePackage.Read(root, "state");
    if (args is ["--verify-package"])
    {
        package.Verify(Path.Combine(root, "payload"));
        return 0;
    }
    SetupActions Create(string gameRoot)
    {
        var installation = new Installation(gameRoot, root, package);
        return new(installation.Inspect, () => { installation.Install(); return null; }, () =>
        {
            installation.Uninstall();
            StateLanguage.Current.Delete();
        }, () => installation.Launch(executable =>
        {
            var start = new ProcessStartInfo(executable) { UseShellExecute = true, WorkingDirectory = gameRoot };
            start.ArgumentList.Add("tui");
            start.ArgumentList.Add(installation.GameRoot);
            Process.Start(start);
        }));
    }
    if (args is ["--install" or "--uninstall", _])
    {
        var actions = Create(args[1]);
        if (args[0] == "--install")
            actions.Install();
        else
            actions.Uninstall();
        return 0;
    }
    if (args.Length != 0 || Console.IsInputRedirected || Console.IsOutputRedirected)
        return 2;
    SetupMenu.Run(package, Create, StateLanguage.Current);
    return 0;
}
catch (Exception error) when (SetupMenu.IsError(error))
{
    Console.Error.WriteLine(SetupMenu.ErrorMessage(error, StateLanguage.Current));
    if (args.Length == 0 && !Console.IsInputRedirected)
        Console.ReadKey(intercept: true);
    return 1;
}
