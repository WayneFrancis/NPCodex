using NPCodex.Data;

namespace NPCodex.AI;

/// <summary>
/// Immutable snapshot of the UI context against which a set of drafts was
/// generated. This is not a database revision or an authorization token.
/// It prevents accidental reuse after changing the dialogue scene.
/// </summary>
public sealed class DialogueDraftContext
{
    public long CampaignId { get; }
    public long RespondingId { get; }
    public long InitiatingId { get; }
    public long? ConversationId { get; }
    public string InitiatingLine { get; }
    public WorldMoment Moment { get; }
    public bool AllowPreparedLies { get; }
    public bool IsPrivate { get; }
    public IReadOnlyList<long> PresentCharacters { get; }
    public IReadOnlyList<ConversationTurn> History { get; }

    public DialogueDraftContext(long campaignId, long respondingId, long initiatingId,
        long? conversationId, string initiatingLine, WorldMoment moment,
        bool allowPreparedLies, bool isPrivate, IEnumerable<long> presentCharacters,
        IEnumerable<ConversationTurn> history)
    {
        CampaignId = campaignId;
        RespondingId = respondingId;
        InitiatingId = initiatingId;
        ConversationId = conversationId;
        InitiatingLine = initiatingLine.Trim();
        Moment = moment;
        AllowPreparedLies = allowPreparedLies;
        IsPrivate = isPrivate;
        PresentCharacters = Array.AsReadOnly(presentCharacters.Distinct().Order().ToArray());
        History = Array.AsReadOnly(history.ToArray());
    }

    public bool Matches(DialogueDraftContext? other) =>
        other is not null &&
        CampaignId == other.CampaignId &&
        RespondingId == other.RespondingId &&
        InitiatingId == other.InitiatingId &&
        ConversationId == other.ConversationId &&
        string.Equals(InitiatingLine, other.InitiatingLine, StringComparison.Ordinal) &&
        Moment == other.Moment &&
        AllowPreparedLies == other.AllowPreparedLies &&
        IsPrivate == other.IsPrivate &&
        PresentCharacters.SequenceEqual(other.PresentCharacters) &&
        History.SequenceEqual(other.History);
}
