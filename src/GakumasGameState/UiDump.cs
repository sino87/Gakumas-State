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
