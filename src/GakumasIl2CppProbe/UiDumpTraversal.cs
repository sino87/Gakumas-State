using System.Diagnostics;
using GakumasGameState.Diagnostics;

namespace Doorstop;

internal interface IUiDumpTree
{
    IReadOnlyList<nint> GetRoots(bool includeInactive);
    UiDumpNode ReadNode(nint transform, int id, int? parentId, int siblingIndex, string parentPath);
    int GetChildCount(nint transform);
    nint GetChild(nint transform, int index);
}

internal sealed class UiDumpTraversal
{
    internal const int MaxNodes = 6000;
    internal const int MaxDepth = 24;
    internal const int MaxComponents = 128;
    internal const int MaxTextCharacters = 32768;
    internal const int MaxTotalTextCharacters = 1_000_000;
    internal const int MaxCaptureMilliseconds = 50;
    internal readonly List<UiDumpNode> Nodes = [];
    internal readonly List<UiDumpIssue> Issues = [];
    private readonly Stopwatch elapsed = Stopwatch.StartNew();
    private readonly Func<bool> cancelled;
    private int textCharacters;

    internal UiDumpTraversal(Func<bool> cancelled) => this.cancelled = cancelled;
    internal bool IsCancelled => cancelled();

    internal bool CanContinue()
    {
        if (IsCancelled)
            return false;
        if (elapsed.ElapsedMilliseconds < MaxCaptureMilliseconds)
            return true;
        AddIssue("capture", "time_limit");
        return false;
    }

    internal void AddIssue(string scope, string code)
    {
        var issue = new UiDumpIssue(scope, code);
        if (!Issues.Contains(issue))
            Issues.Add(issue);
    }

    internal string? KeepText(string? text, string scope)
    {
        if (text is null)
            return null;
        if (text.Length > MaxTextCharacters || textCharacters > MaxTotalTextCharacters - text.Length)
        {
            AddIssue(scope, "text_limit");
            return null;
        }
        textCharacters += text.Length;
        return text;
    }

    internal void Capture(IUiDumpTree tree, bool includeInactive)
    {
        var seen = new HashSet<nint>();
        var roots = tree.GetRoots(includeInactive);
        for (var index = 0; index < roots.Count && CanContinue(); index++)
            Walk(roots[index], null, index, "", 0);

        void Walk(nint transform, int? parentId, int siblingIndex, string parentPath, int depth)
        {
            if (transform == 0 || !CanContinue())
                return;
            if (depth > MaxDepth || Nodes.Count >= MaxNodes)
            {
                AddIssue("capture", depth > MaxDepth ? "depth_limit" : "node_limit");
                return;
            }
            if (!seen.Add(transform))
                return;
            var node = tree.ReadNode(transform, Nodes.Count, parentId, siblingIndex, parentPath);
            if (!includeInactive && node.ActiveInHierarchy is false)
                return;
            Nodes.Add(node);
            var count = tree.GetChildCount(transform);
            for (var child = 0; child < count && CanContinue(); child++)
            {
                if (Nodes.Count >= MaxNodes)
                {
                    AddIssue("capture", "node_limit");
                    break;
                }
                Walk(tree.GetChild(transform, child), node.Id, child, node.Path, depth + 1);
            }
        }
    }
}

internal sealed class UiDumpWork(UiDumpRequest request)
{
    private int phase;
    private int cancelled;
    internal UiDumpRequest Request { get; } = request;
    internal UiDumpResult? Result;
    internal bool IsCancelled => Volatile.Read(ref cancelled) != 0 || DateTimeOffset.UtcNow >= Request.ExpiresAt;
    internal bool IsDone => Volatile.Read(ref phase) == 2;

    internal bool TryStart() => !IsCancelled && Interlocked.CompareExchange(ref phase, 1, 0) == 0;

    internal void Cancel()
    {
        Volatile.Write(ref cancelled, 1);
        Interlocked.CompareExchange(ref phase, 2, 0);
    }

    internal void Complete(UiDumpResult result)
    {
        Result = result;
        Volatile.Write(ref phase, 2);
    }
}
