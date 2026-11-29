namespace GakumasInstallation;

internal sealed record ApplicationNames(string[] Keys);

public sealed class InstallationException(string key, object? values = null) : IOException(key)
{
    public string Key { get; } = key;
    public object Values { get; } = values ?? new { };
}
