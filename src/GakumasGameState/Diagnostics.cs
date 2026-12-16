using System.Text.Json.Serialization;
using System.Text.Json;
using System.Text.Encodings.Web;
using System.Text.Unicode;

namespace GakumasGameState.Diagnostics;

public sealed record InspectionTypeName(string Assembly, string Namespace, string Name);

public sealed record InspectionStep
{
    public string? Field { get; init; }
    public string? Getter { get; init; }
    public int? Index { get; init; }
}

public sealed record InspectionQuery
{
    public string Root { get; init; } = "current";
    public int RootIndex { get; init; }
    public InspectionTypeName? Type { get; init; }
    public IReadOnlyList<InspectionStep> Path { get; init; } = [];
    public int Depth { get; init; } = 1;
    public int Offset { get; init; }
    public int Count { get; init; } = 32;
    public bool IncludeMetadata { get; init; } = true;

    public void Validate()
    {
        if (Root is not ("roots" or "scene" or "current" or "previous" or "parent" or "navigation" or "overlay" or "type") ||
            RootIndex is < 0 or > 127 || Depth is < 0 or > 8 || Offset < 0 || Count is < 1 or > 128 ||
            Path is null || Path.Count > 24 || Path.Any(step => step is null ||
                (step.Field is null ? 0 : 1) + (step.Getter is null ? 0 : 1) + (step.Index is null ? 0 : 1) != 1 ||
                step.Field is { Length: 0 or > 512 } || step.Getter is { Length: 0 or > 512 } || step.Index < 0) ||
            (Root == "type" && (Type is null || string.IsNullOrWhiteSpace(Type.Assembly) ||
                Type.Assembly.Length > 256 || Type.Namespace is null || Type.Namespace.Length > 512 ||
                string.IsNullOrWhiteSpace(Type.Name) || Type.Name.Length > 512)) ||
            (Root == "roots" && Path.Count != 0))
            throw new ArgumentException("diagnostics_invalid_query");
    }
}

public sealed record InspectionValue(string Name, string? DeclaredType, string? RuntimeType, string Status)
{
    public object? Value { get; init; }
    public int? ReferenceId { get; init; }
    public int? Count { get; init; }
    public IReadOnlyList<InspectionValue>? Children { get; init; }
}

public sealed record InspectionMember(string Kind, string Name, string? DeclaringType, string? Type,
    bool IsStatic, IReadOnlyList<string>? Parameters = null);

public sealed record InspectionLimits(int MaxNodes = 1024, int MaxDepth = 8, int MaxMembers = 1024,
    int MaxTextCharacters = 32768, int MaxTotalTextCharacters = 262144, int MaxCaptureMilliseconds = 50);

public sealed record InspectionResult(Guid RequestId, Guid SessionId, string Status,
    DateTimeOffset StartedAt, DateTimeOffset CompletedAt, double CaptureMilliseconds,
    uint ThreadId, uint WindowThreadId, UiDumpContext? Before, UiDumpContext? After,
    bool ContextChanged, InspectionValue? Value, IReadOnlyList<InspectionMember> Members,
    IReadOnlyList<UiDumpIssue> Issues, InspectionLimits Limits);

public sealed record DiagnosticStatus(Guid SessionId, int ProcessId, DateTimeOffset ProcessStartedAt,
    string Status, Guid ActivationId, Guid? ControlId = null, string? Error = null,
    uint ThreadId = 0, uint WindowThreadId = 0, Guid? PendingRequestId = null);

internal sealed record DiagnosticControl(Guid ControlId, Guid SessionId, DateTimeOffset ExpiresAt, bool Enabled);
internal sealed record DiagnosticRequest(Guid RequestId, Guid SessionId, Guid ActivationId,
    DateTimeOffset ExpiresAt, string Kind, InspectionQuery? Query = null, bool IncludeInactive = false);
internal sealed record DiagnosticReply(Guid RequestId, Guid SessionId, Guid ActivationId, string Status,
    InspectionResult? Inspection = null, UiDumpResult? Ui = null, string? Error = null);

internal static class DiagnosticProtocol
{
    internal const string StatusFile = "diagnostics-status.json";
    internal const string ControlFile = "diagnostics-control.json";
    internal const string RequestFile = "diagnostics-request.json";
    internal const string ResultFile = "diagnostics-result.json";
    internal const string LockFile = "diagnostics.lock";
    internal const string ControlLockFile = "diagnostics-control.lock";
    internal static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web)
    {
        Encoder = JavaScriptEncoder.Create(UnicodeRanges.All),
        UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow,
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
            throw new InvalidDataException("diagnostics_file_too_large");
        return JsonSerializer.Deserialize<T>(stream, Json);
    }
}
