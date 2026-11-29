using System.ComponentModel;
using System.Diagnostics;
using System.Text;
using System.Text.Json;
using GakumasProcesses;

namespace GakumasInstallation;

public sealed record PendingInstallation(string Product, string Id, string Version);
public sealed record InstallationStatus(string? Version, PendingInstallation? Pending, string? Removing, string? EntryPoint);
public sealed record Activation(string EntryPoint, string[] PreviousEntryPoints, bool FirstInstall);

public sealed class Installation(string gameRoot, string packageRoot, ReleasePackage package)
{
    private sealed record Product(ReleasePackage Package);
    private sealed record Change(ReleasePackage Package, ReleasePackage Runtime);
    private sealed record Receipt(ReleasePackage? Runtime, Product[] Products, Change? Pending, string? Removing);

    public string GameRoot { get; } = Path.GetFullPath(gameRoot);
    private string Managed => Path.Combine(GameRoot, "GakumasState");
    private string ReceiptPath => Path.Combine(Managed, "installation.json");
    private string ConfigPath => Path.Combine(GameRoot, "doorstop_config.ini");
    private string ProxyPath => Path.Combine(GameRoot, "winhttp.dll");
    private string ProductRoot => Path.Combine(Managed, "products", package.Product);

    public InstallationStatus Inspect()
    {
        VerifyLocation();
        using var installLock = AcquireLock();
        var receipt = ReadReceipt();
        var installed = receipt?.Products.SingleOrDefault(product => product.Package.Product == package.Product)?.Package;
        var pending = receipt?.Pending?.Package;
        return new(installed?.Version, pending is null ? null : new(pending.Product, pending.Id, pending.Version), receipt?.Removing,
            installed is not null && receipt?.Pending is null && receipt?.Removing is null && File.Exists(ProductFile(installed, installed.EntryPoint))
                ? ProductFile(installed, installed.EntryPoint) : null);
    }

    public void Install(Action<Activation>? activate = null)
    {
        package.Verify(Path.Combine(packageRoot, "payload"));
        using var installLock = AcquireLock();
        EnsureStopped();
        var receipt = ReadReceipt();
        if (receipt?.Removing is not null)
            throw new InstallationException("setup.finishUninstall");
        if (receipt is null)
        {
            var existing = new[] { ConfigPath, ProxyPath, Managed }.FirstOrDefault(path => File.Exists(path) || Directory.Exists(path));
            if (existing is not null)
                throw new InstallationException("setup.existingFiles", new { path = existing });
            receipt = new(null, [], null, null);
        }
        var previous = receipt.Products.SingleOrDefault(product => product.Package.Product == package.Product)?.Package;
        if (previous is not null && Version.Parse(package.Version) < Version.Parse(previous.Version))
            throw new InstallationException("setup.downgrade");
        if (receipt.Pending is { } pending && (pending.Package.Product != package.Product || pending.Package.Id != package.Id))
            throw new InstallationException("setup.resumeVersion", new { version = pending.Package.Version });

        var runtime = receipt.Pending?.Runtime ?? SelectRuntime(receipt);
        receipt = receipt with { Pending = new(package, runtime) };
        WriteReceipt(receipt);
        CopyFiles(package.ProductFiles, file => ProductFile(package, file.Path));
        if (runtime.RuntimeId == package.RuntimeId)
            CopyFiles(package.RuntimeFiles, file => RuntimeFile(runtime, file.Path));
        else
            VerifyRuntime(runtime);

        EnsureStopped();
        ActivateRuntime(runtime);
        activate?.Invoke(new(ProductFile(package, package.EntryPoint), previous is null ? [] : [ProductFile(previous, ReleasePackage.Launcher)], previous is null));
        receipt = receipt with
        {
            Runtime = runtime,
            Products = [.. receipt.Products.Where(product => product.Package.Product != package.Product), new(package)],
            Pending = null,
        };
        WriteReceipt(receipt);
        CleanReleases(receipt);
    }

    public void Uninstall(Action<string[]>? deactivate = null)
    {
        using var installLock = AcquireLock();
        EnsureStopped();
        var receipt = ReadReceipt() ?? throw new InstallationException("setup.nothingToUninstall");
        var installed = receipt.Products.SingleOrDefault(product => product.Package.Product == package.Product)?.Package;
        if (receipt.Pending is not null && receipt.Pending.Package.Product != package.Product ||
            receipt.Removing is not null && receipt.Removing != package.Product)
            throw new InstallationException("setup.busy");
        if (installed is null && receipt.Pending?.Package.Product != package.Product)
            throw new InstallationException("setup.nothingToUninstall");
        receipt = receipt with { Removing = package.Product };
        WriteReceipt(receipt);
        deactivate?.Invoke(new[] { installed, receipt.Pending?.Package }.OfType<ReleasePackage>()
            .Select(release => ProductFile(release, ReleasePackage.Launcher)).Distinct(StringComparer.OrdinalIgnoreCase).ToArray());
        InstallFiles.DeleteDirectory(GameRoot, ProductRoot);
        var remaining = receipt.Products.Where(product => product.Package.Product != package.Product).ToArray();
        if (remaining.Length == 0)
        {
            InstallFiles.DeleteFile(GameRoot, ConfigPath);
            InstallFiles.DeleteFile(GameRoot, ProxyPath);
            InstallFiles.DeleteDirectory(GameRoot, Managed);
            return;
        }
        if (receipt.Pending is not null)
            ActivateRuntime(receipt.Runtime!);
        receipt = receipt with { Products = remaining, Pending = null, Removing = null };
        WriteReceipt(receipt);
        CleanReleases(receipt);
    }

    public void Launch(Action<string> launch)
    {
        using var installLock = AcquireLock();
        var receipt = ReadReceipt();
        var installed = receipt?.Products.SingleOrDefault(product => product.Package.Product == package.Product)?.Package;
        if (installed is null || receipt?.Pending is not null || receipt?.Removing is not null)
            throw new InstallationException("setup.noInstallation");
        var executable = ProductFile(installed, installed.EntryPoint);
        InstallFiles.CheckPath(GameRoot, executable);
        launch(executable);
    }

    private ReleasePackage SelectRuntime(Receipt receipt)
    {
        if (receipt.Runtime is not { } current)
            return package;
        var comparison = Version.Parse(package.RuntimeVersion).CompareTo(Version.Parse(current.RuntimeVersion));
        if (current.ReaderContract != package.ReaderContract)
        {
            if (comparison <= 0 || receipt.Products.Any(product => product.Package.Product != package.Product))
                throw new InstallationException("setup.readerConflict");
            return package;
        }
        if (comparison < 0)
            return current;
        if (comparison == 0 && current.RuntimeId != package.RuntimeId && receipt.Products.Any(product => product.Package.Product != package.Product))
            throw new InstallationException("setup.readerConflict");
        return package;
    }

    private void VerifyRuntime(ReleasePackage runtime)
    {
        foreach (var file in runtime.RuntimeFiles)
            if (!File.Exists(RuntimeFile(runtime, file.Path)) || InstallFiles.Hash(RuntimeFile(runtime, file.Path)) != file.Sha256)
                throw new InstallationException("setup.readerConflict");
    }

    private void ActivateRuntime(ReleasePackage runtime)
    {
        VerifyRuntime(runtime);
        var proxy = runtime.Files.Single(file => file.Path == ReleasePackage.Proxy);
        InstallFiles.CheckPath(GameRoot, ProxyPath);
        InstallFiles.Copy(RuntimeFile(runtime, proxy.Path), ProxyPath, proxy.Sha256);
        var enabled = ReadEnabled();
        var config = Encoding.UTF8.GetBytes(string.Join("\r\n", "[General]", $"enabled = {enabled}",
            $"target_assembly = {Path.GetRelativePath(GameRoot, RuntimeFile(runtime, ReleasePackage.Probe))}", "", "[Il2Cpp]",
            $"coreclr_path = {Path.GetRelativePath(GameRoot, RuntimeFile(runtime, ReleasePackage.CoreClr))}",
            $"corlib_dir = {Path.GetRelativePath(GameRoot, RuntimeFile(runtime, ReleasePackage.Corlib))}", ""));
        InstallFiles.CheckPath(GameRoot, ConfigPath);
        InstallFiles.CheckPath(GameRoot, ProxyPath);
        InstallFiles.Write(ConfigPath, config);
    }

    private void CopyFiles(IEnumerable<PackageFile> files, Func<PackageFile, string> destination)
    {
        foreach (var file in files)
        {
            var target = destination(file);
            InstallFiles.CheckPath(GameRoot, target);
            InstallFiles.Copy(Path.Combine(packageRoot, "payload", file.Path), target, file.Sha256);
        }
    }

    private string ReadEnabled()
    {
        if (!File.Exists(ConfigPath))
            return "true";
        var section = false;
        foreach (var raw in File.ReadLines(ConfigPath))
        {
            var line = raw.Trim();
            if (line.StartsWith('['))
                section = line.Equals("[General]", StringComparison.OrdinalIgnoreCase);
            else if (section && line.Split('=', 2) is [var key, var value] && key.Trim().Equals("enabled", StringComparison.OrdinalIgnoreCase))
                return value.Trim();
        }
        return "true";
    }

    private Receipt? ReadReceipt()
    {
        if (!File.Exists(ReceiptPath))
            return null;
        try
        {
            var receipt = InstallFiles.ReadJson<Receipt>(ReceiptPath);
            if (receipt.Products is null || receipt.Products.Select(product => product.Package.Product).Distinct().Count() != receipt.Products.Length ||
                receipt.Removing is not (null or "rpc" or "state") || receipt.Runtime is null && (receipt.Pending is null || receipt.Products.Length > 0) ||
                receipt.Pending is not null && (receipt.Pending.Package is null || receipt.Pending.Runtime is null))
                throw new InvalidDataException();
            foreach (var manifest in receipt.Products.Select(product => product.Package)
                .Concat(new[] { receipt.Runtime, receipt.Pending?.Package, receipt.Pending?.Runtime }.OfType<ReleasePackage>()))
                manifest.Validate();
            return receipt;
        }
        catch (Exception error) when (error is JsonException or InvalidDataException or InstallationException or NullReferenceException)
        {
            throw new InstallationException("setup.invalidReceipt");
        }
    }

    private void WriteReceipt(Receipt receipt)
    {
        InstallFiles.CheckPath(GameRoot, ReceiptPath);
        InstallFiles.WriteJson(ReceiptPath, receipt);
    }

    private void CleanReleases(Receipt receipt)
    {
        var runtimeRoot = Path.Combine(Managed, "runtime");
        if (Directory.Exists(runtimeRoot))
            foreach (var directory in Directory.EnumerateDirectories(runtimeRoot))
                if (Path.GetFileName(directory) != receipt.Runtime?.RuntimeId)
                    InstallFiles.DeleteDirectory(GameRoot, directory);
        var releases = Path.Combine(ProductRoot, "releases");
        if (Directory.Exists(releases))
        {
            var active = receipt.Products.SingleOrDefault(product => product.Package.Product == package.Product)?.Package.Id;
            foreach (var directory in Directory.EnumerateDirectories(releases))
                if (Path.GetFileName(directory) != active)
                    InstallFiles.DeleteDirectory(GameRoot, directory);
        }
    }

    private IDisposable AcquireLock()
    {
        VerifyLocation();
        return InstallationLock.TryAcquire(GameRoot) ?? throw new InstallationException("setup.busy");
    }

    private void VerifyLocation()
    {
        if (!File.Exists(Path.Combine(GameRoot, "gakumas.exe")))
            throw new InstallationException("ui.gameMissing");
        foreach (var path in new[] { Path.Combine(GameRoot, "gakumas.exe"), Managed, ReceiptPath, ConfigPath, ProxyPath })
            InstallFiles.CheckPath(GameRoot, path);
    }

    private void EnsureStopped()
    {
        var running = new List<string>();
        var unverified = new List<string>();
        foreach (var (name, key) in new[]
        {
            ("gakumas", "setup.gameApp"),
            ("GakumasDiscordPresence", "setup.rpcApp"),
            ("GakumasState", "setup.stateApp"),
        })
        {
            var isRunning = false;
            var isUnverified = false;
            foreach (var process in Process.GetProcessesByName(name))
                using (process)
                    try
                    {
                        var path = ProcessExecutable.ReadPath(process.Id);
                        if (path.StartsWith(Path.TrimEndingDirectorySeparator(GameRoot) + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase))
                            isRunning = true;
                    }
                    catch (InvalidOperationException) when (process.HasExited) { }
                    catch (Win32Exception error) when (error.NativeErrorCode == ProcessExecutable.ProcessNotFound || process.HasExited) { }
                    catch (Win32Exception) { isUnverified = true; }

            if (isRunning)
                running.Add(key);
            else if (isUnverified)
                unverified.Add(key);
        }
        if (running.Count > 0)
            throw new InstallationException("setup.closeApps", new ApplicationNames([.. running]));
        if (unverified.Count > 0)
            throw new InstallationException("setup.checkAppsFailed", new ApplicationNames([.. unverified]));
    }

    private string ProductFile(ReleasePackage product, string path) =>
        Path.Combine(Managed, "products", product.Product, "releases", product.Id, path.Replace('/', Path.DirectorySeparatorChar));
    private string RuntimeFile(ReleasePackage runtime, string path) =>
        Path.Combine(Managed, "runtime", runtime.RuntimeId, path.Replace('/', Path.DirectorySeparatorChar));
}
