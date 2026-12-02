using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Unicode;

namespace GakumasGameState.Diagnostics;

public sealed record UiDumpComponent(string? Type, bool? Enabled, string? Text, bool? Interactable, float? Alpha);

public sealed record UiDumpNode(int Id, int? ParentId, int SiblingIndex, string? Name, string Path,
    bool? ActiveSelf, bool? ActiveInHierarchy, IReadOnlyList<UiDumpComponent> Components);

public sealed record UiDumpContext(string? ScenePresenter, string? ScreenPresenter, string? Title,
    IReadOnlyList<string> Path, IReadOnlyList<string>? NavigationStack,
    string? OverlayPresenter, string? OverlayTitle, bool? IsLoading);

public sealed record UiDumpIssue(string Scope, string Code);

public sealed record UiDumpLimits(int MaxNodes, int MaxDepth, int MaxComponentsPerNode,
    int MaxTextCharacters, int MaxTotalTextCharacters, int MaxCaptureMilliseconds);

public sealed record UiDumpResult(Guid RequestId, Guid SessionId, string Status,
    DateTimeOffset StartedAt, DateTimeOffset CompletedAt, double CaptureMilliseconds,
    uint ThreadId, uint WindowThreadId, UiDumpContext? Before, UiDumpContext? After,
    bool ContextChanged, IReadOnlyList<UiDumpNode> Nodes, IReadOnlyList<UiDumpIssue> Issues)
{
    public UiDumpLimits? Limits { get; init; }
}

internal sealed record UiDumpAvailability(Guid SessionId, int ProcessId, DateTimeOffset ProcessStartedAt,
    string Status, string? Error = null, uint? ThreadId = null, uint? WindowThreadId = null,
    DateTimeOffset? LastCallbackAt = null, long CallbackCount = 0, Guid? PendingRequestId = null);

internal sealed record UiDumpRequest(Guid RequestId, Guid SessionId, DateTimeOffset ExpiresAt, bool IncludeInactive);

internal static class UiDumpProtocol
{
    internal const string EnableFile = "enable-ui-dump";
    internal const string AvailabilityFile = "ui-dump-status.json";
    internal const string RequestFile = "ui-dump-request.json";
    internal const string ResultFile = "ui-dump-result.json";
    internal const string LockFile = "ui-dump.lock";
    internal static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web)
    {
        Encoder = JavaScriptEncoder.Create(UnicodeRanges.All),
    };

    internal static void Write<T>(string path, T value)
    {
        var temporary = path + ".tmp";
        try
        {
            File.WriteAllBytes(temporary, JsonSerializer.SerializeToUtf8Bytes(value, Json));
            File.Move(temporary, path, overwrite: true);
        }
        finally { File.Delete(temporary); }
    }

    internal static T? Read<T>(string path, int maxBytes)
    {
        using var stream = File.Open(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
        if (stream.Length > maxBytes)
            throw new InvalidDataException("ui_dump_file_too_large");
        return JsonSerializer.Deserialize<T>(stream, Json);
    }

    internal static UiDumpRequest? ReadRequest(string path)
    {
        try { return Read<UiDumpRequest>(path, 4096); }
        catch (FileNotFoundException) { return null; }
    }
}
