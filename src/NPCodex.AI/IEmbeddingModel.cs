namespace NPCodex.AI;

/// <summary>Transport-independent embedding contract; storage currently requires 768 dimensions.</summary>
public interface IEmbeddingModel
{
    string ModelName { get; }
    Task<float[]> EmbedDocumentAsync(string content, CancellationToken cancellationToken = default);
    Task<float[]> EmbedQueryAsync(string question, CancellationToken cancellationToken = default);
}
