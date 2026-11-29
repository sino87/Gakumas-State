using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace GakumasInstallation;

public sealed record PackageFile(string Path, string Sha256);

public sealed record ReleasePackage(string Product, string Id, string Version, string RuntimeId,
    string RuntimeVersion, int ReaderContract, PackageFile[] Files)
{
    public const int SupportedReaderContract = 1;
    public const string Bridge = "bridge/GakumasDiscordPresence.exe";
    public const string Launcher = "bridge/GakumasRpcStartup.exe";
    public const string Cli = "cli/GakumasState.exe";
    public const string Probe = "probe/GakumasIl2CppProbe.dll";
    public const string Proxy = "loader/winhttp.dll";
    public const string CoreClr = "loader/dotnet/coreclr.dll";
    public const string Corlib = "loader/dotnet";

    public string EntryPoint => Product == "rpc" ? Bridge : Cli;
    public IEnumerable<PackageFile> RuntimeFiles => Files.Where(IsRuntimeFile);
    public IEnumerable<PackageFile> ProductFiles => Files.Where(file => !IsRuntimeFile(file));
    public static bool IsRuntimeFile(PackageFile file) => file.Path.StartsWith("probe/") || file.Path.StartsWith("loader/");

    public static ReleasePackage Read(string root, string product)
    {
        try
        {
            var package = InstallFiles.ReadJson<ReleasePackage>(Path.Combine(root, "manifest.json"));
            package.Validate();
            if (package.Product != product)
                throw new InvalidDataException();
            if (package.ReaderContract != SupportedReaderContract)
                throw new InstallationException("setup.readerConflict");
            return package;
        }
        catch (Exception error) when (error is JsonException or FileNotFoundException or DirectoryNotFoundException or InvalidDataException)
        {
            throw new InstallationException("package.invalid");
        }
    }

    public void Validate()
    {
        if (Product is not ("rpc" or "state") || !IsId(Id) || !IsId(RuntimeId) || !IsVersion(Version) ||
            !IsVersion(RuntimeVersion) || ReaderContract <= 0 || Files is null)
            throw new InstallationException("package.invalid");
        var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var prefix = Product == "rpc" ? "bridge" : "cli";
        foreach (var file in Files)
        {
            if (file?.Path is null || !Regex.IsMatch(file.Path, $@"\A({prefix}|probe|loader)(/[a-zA-Z0-9_.-]+)+\z") ||
                file.Path.Split('/').Any(segment => segment.EndsWith('.') ||
                    Regex.IsMatch(segment.Split('.')[0], @"\A(CON|PRN|AUX|NUL|COM[0-9]|LPT[0-9])\z", RegexOptions.IgnoreCase)) ||
                file.Sha256 is null || !Regex.IsMatch(file.Sha256, @"\A[A-F0-9]{64}\z") || !names.Add(file.Path))
                throw new InstallationException("package.invalid");
        }
        var required = new[] { EntryPoint, Probe, Proxy, CoreClr, Corlib + "/System.Private.CoreLib.dll",
            "loader/runtime.json", "loader/THIRD-PARTY-NOTICES.txt", "loader/licenses/UnityDoorstop.txt",
            "loader/licenses/UnityDoorstop-source.zip", "loader/licenses/dotnet.txt", "loader/licenses/dotnet-ThirdPartyNotices.txt",
            prefix + "/LICENSE", prefix + "/THIRD-PARTY-NOTICES.txt", prefix + "/licenses/Spectre.Console.txt",
            prefix + "/licenses/UnityDoorstop.txt", prefix + "/licenses/UnityDoorstop-source.zip",
            prefix + "/licenses/dotnet.txt", prefix + "/licenses/dotnet-ThirdPartyNotices.txt",
            prefix + "/GakumasGameState.dll", prefix + "/GakumasInstallation.dll" }.Concat(Product == "rpc"
            ? [Launcher, "bridge/GakumasRpcStartup.dll", "bridge/GakumasRpcStartup.deps.json", "bridge/GakumasRpcStartup.runtimeconfig.json",
                "bridge/GakumasRpcLocalization.dll", "bridge/SmartFormat.dll", "bridge/ZString.dll", "bridge/DiscordRPC.dll",
                "bridge/licenses/SmartFormat.txt", "bridge/licenses/ZString.txt", "bridge/licenses/DiscordRichPresence.txt", "bridge/licenses/Newtonsoft.Json.txt",
                "bridge/GakumasDiscordPresence.dll", "bridge/GakumasDiscordPresence.deps.json", "bridge/GakumasDiscordPresence.runtimeconfig.json"]
            : new[] { "cli/GakumasState.dll", "cli/GakumasState.deps.json", "cli/GakumasState.runtimeconfig.json", "cli/GakumasStateLocalization.dll" });
        if (required.Any(path => !names.Contains(path)) ||
            names.Contains("probe/dobby.dll") && (!names.Contains("loader/licenses/Dobby.txt") || !names.Contains(prefix + "/licenses/Dobby.txt")) ||
            ComputeRuntimeId(RuntimeVersion, ReaderContract, RuntimeFiles) != RuntimeId)
            throw new InstallationException("package.invalid");
    }

    public void Verify(string payload)
    {
        Validate();
        if (ReaderContract != SupportedReaderContract)
            throw new InstallationException("setup.readerConflict");
        foreach (var file in Files)
        {
            var path = Path.Combine(payload, file.Path);
            InstallFiles.CheckPath(payload, path);
            if (!File.Exists(path) || InstallFiles.Hash(path) != file.Sha256)
                throw new InstallationException("package.invalid");
        }
        var prefix = Product == "rpc" ? "bridge/" : "cli/";
        var root = Path.GetDirectoryName(Path.GetFullPath(payload))!;
        foreach (var file in ProductFiles.Where(file => file.Path.StartsWith(prefix + "licenses/") ||
            file.Path == prefix + "LICENSE" || file.Path == prefix + "THIRD-PARTY-NOTICES.txt"))
        {
            var path = Path.Combine(root, file.Path[prefix.Length..]);
            InstallFiles.CheckPath(root, path);
            if (!File.Exists(path) || InstallFiles.Hash(path) != file.Sha256)
                throw new InstallationException("package.invalid");
        }
    }

    public static string ComputeRuntimeId(string version, int contract, IEnumerable<PackageFile> files)
    {
        var lines = new[] { $"version {version}", $"contract {contract}" }.Concat(
            files.OrderBy(file => file.Path, StringComparer.Ordinal).Select(file => $"{file.Path} {file.Sha256}"));
        return Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(string.Join('\n', lines))))[..16].ToLowerInvariant();
    }

    private static bool IsId(string? value) => value is not null && Regex.IsMatch(value, @"\A[a-f0-9]{16}\z");
    private static bool IsVersion(string? value) => value is not null &&
        Regex.IsMatch(value, @"\A(0|[1-9][0-9]*)\.(0|[1-9][0-9]*)\.(0|[1-9][0-9]*)\z") && System.Version.TryParse(value, out _);
}
