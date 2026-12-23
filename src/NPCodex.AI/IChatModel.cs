using NPCodex.Data;

namespace NPCodex.AI;

/// <summary>Transport-independent chat contract. The caller owns the model lifetime.</summary>
public interface IChatModel
{
    string ModelName { get; }

    Task<string> GenerateAsync(string systemPrompt, string userMessage,
        CancellationToken cancellationToken = default,
        IReadOnlyList<ConversationTurn>? approvedHistory = null);
}
