using System.Globalization;
using System.Text.Json;
using GakumasInstallation;

namespace GakumasStateLocalization;

public sealed class StateLanguage(string settingsPath) : ISetupLanguage
{
    private sealed record Dictionary(string NativeName, IReadOnlyDictionary<string, string> Strings);
    private sealed record Settings(string Language);
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web) { WriteIndented = true };
    private static readonly IReadOnlyDictionary<string, Dictionary> Dictionaries = LoadDictionaries();
    public static StateLanguage Current { get; } = new(Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Gakumas State", "settings.json"));
    public string Code { get; private set; } = ForCulture(CultureInfo.CurrentUICulture);
    public IReadOnlyList<SetupLanguage> Languages => Dictionaries.OrderBy(pair => pair.Key)
        .Select(pair => new SetupLanguage(pair.Key, pair.Value.NativeName)).ToArray();

    public static string Text(string key, object? values = null) => Current.Get(key, values);

    public string Get(string key, object? values = null)
    {
        var text = Dictionaries[Code].Strings[key];
        if (values is not null)
            foreach (var property in values.GetType().GetProperties())
                text = text.Replace("{" + property.Name + "}", Convert.ToString(property.GetValue(values), CultureInfo.GetCultureInfo(Code)), StringComparison.Ordinal);
        return text;
    }

    public void Read()
    {
        if (!File.Exists(settingsPath))
            return;
        try
        {
            var settings = JsonSerializer.Deserialize<Settings>(File.ReadAllBytes(settingsPath), Json);
            if (settings?.Language is not { } code || !Dictionaries.ContainsKey(code))
                throw new InvalidDataException();
            Code = code;
        }
        catch (Exception error) when (error is JsonException or InvalidDataException)
        {
            throw new InstallationException("ui.invalidSettings", new { path = settingsPath });
        }
    }

    public void Select(string code)
    {
        if (!Dictionaries.ContainsKey(code))
            throw new ArgumentOutOfRangeException(nameof(code));
        InstallFiles.Write(settingsPath, JsonSerializer.SerializeToUtf8Bytes(new Settings(code), Json));
        Code = code;
    }

    public void Delete()
    {
        File.Delete(settingsPath);
        var directory = Path.GetDirectoryName(Path.GetFullPath(settingsPath))!;
        if (Directory.Exists(directory) && !Directory.EnumerateFileSystemEntries(directory).Any())
            Directory.Delete(directory);
    }

    public static string ForCulture(CultureInfo culture)
    {
        for (var current = culture; current != CultureInfo.InvariantCulture; current = current.Parent)
        {
            if (Dictionaries.ContainsKey(current.Name))
                return current.Name;
            if (current.Name == "zh-Hans")
                return "zh-CN";
        }
        return "en";
    }

    private static IReadOnlyDictionary<string, Dictionary> LoadDictionaries()
    {
        var assembly = typeof(StateLanguage).Assembly;
        return assembly.GetManifestResourceNames().Where(name => name.StartsWith("locales.", StringComparison.Ordinal))
            .ToDictionary(name => name[8..^5], name =>
            {
                using var stream = assembly.GetManifestResourceStream(name)!;
                return JsonSerializer.Deserialize<Dictionary>(stream, Json)!;
            }, StringComparer.OrdinalIgnoreCase);
    }
}
