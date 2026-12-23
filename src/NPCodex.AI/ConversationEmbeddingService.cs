using NPCodex.Data;

namespace NPCodex.AI;

/// <summary>Explicit, local-only batch embedding of approved conversation statements.</summary>
public sealed class ConversationEmbeddingService
{
    private readonly NPCodexDatabase _database;
    private readonly IEmbeddingModel _client;

    public ConversationEmbeddingService(
        NPCodexDatabase database, IEmbeddingModel client)
    {
        _database = database;
        _client = client;
    }

    public async Task<EmbeddingSyncResult> EmbedPendingAsync(
        long campaignId, int limit = 100,
        CancellationToken cancellationToken = default)
    {
        var pending = await _database.GetStatementsToEmbedAsync(
            campaignId, _client.ModelName, limit, cancellationToken);
        var stored = 0;
        var skipped = 0;
        foreach (var statement in pending)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var embedding = await _client.EmbedDocumentAsync(
                statement.Content, cancellationToken);
            if (await _database.SaveStatementEmbeddingAsync(
                campaignId, statement.Id, statement.Content,
                _client.ModelName, embedding, cancellationToken))
                stored++;
            else
                skipped++;
        }
        return new EmbeddingSyncResult(pending.Count, stored, skipped);
    }
}
