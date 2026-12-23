namespace NPCodex.Desktop;

/// <summary>Optional DM-authored responding-NPC memory; never synthesizes missing text.</summary>
internal readonly record struct ApprovalMemorySelection(string? Content, bool RequestedButEmpty)
{
    internal bool CreatesMemory => Content is not null;

    internal static ApprovalMemorySelection Resolve(bool responderIsNpc, bool requested, string? text)
    {
        if (!responderIsNpc || !requested) return new(null, false);
        return string.IsNullOrWhiteSpace(text)
            ? new(null, true)
            : new(text.Trim(), false);
    }
}
