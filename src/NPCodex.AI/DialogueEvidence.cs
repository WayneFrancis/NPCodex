using System.Text;
using NPCodex.Data;

namespace NPCodex.AI;

/// <summary>DM-only, transient diagnostic attached to a completed generation.</summary>
public sealed record DialogueEvidence(string SelectionReport, IReadOnlyList<DialogueModelRequest> Requests);

public sealed record DialogueModelMessage(string Role, string Content);

public sealed record DialogueModelRequest(string Candidate, string ModelName,
    IReadOnlyList<DialogueModelMessage> Messages, string Outcome);

/// <summary>Shared Ollama message formatting, including the actual history caps.</summary>
internal static class DialogueModelMessages
{
    internal static IReadOnlyList<DialogueModelMessage> Build(string system, string question,
        IReadOnlyList<ConversationTurn>? history)
    {
        var messages = new List<DialogueModelMessage> { new("system", system) };
        if (history is not null)
        {
            foreach (var turn in history.TakeLast(12))
            {
                var label = turn.WorldDay is int day
                    ? $"[Prior exchange on campaign Day {day}" +
                      (turn.WorldTime is TimeOnly time ? $" at {time:HH:mm}" : "") +
                      "]\n" : "";
                messages.Add(new("user", label + LimitTurn(turn.PlayerLine)));
                messages.Add(new("assistant", LimitTurn(turn.NpcReply)));
            }
        }
        messages.Add(new("user", question));
        return messages.ToArray();
    }

    private static string LimitTurn(string content) =>
        content.Length <= 650 ? content : content[..650] + "…";
}

/// <summary>Records model-boundary requests, not model internals or database writes.</summary>
internal sealed class RecordingChatModel(IChatModel inner) : IChatModel
{
    private readonly List<DialogueModelRequest> _requests = [];
    internal IReadOnlyList<DialogueModelRequest> Requests => _requests;
    internal string Candidate { get; set; } = "";
    public string ModelName => inner.ModelName;

    public async Task<string> GenerateAsync(string systemPrompt, string userMessage,
        CancellationToken cancellationToken = default,
        IReadOnlyList<ConversationTurn>? approvedHistory = null)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var request = new DialogueModelRequest(Candidate, ModelName,
            DialogueModelMessages.Build(systemPrompt, userMessage, approvedHistory), "Completed");
        try
        {
            var result = await inner.GenerateAsync(systemPrompt, userMessage,
                cancellationToken, approvedHistory);
            _requests.Add(request with
            {
                Outcome = string.IsNullOrWhiteSpace(result) ? "Empty reply" : "Completed"
            });
            return result;
        }
        catch
        {
            _requests.Add(request with { Outcome = "Failed or cancelled" });
            throw;
        }
    }
}

internal static class DialogueEvidenceReport
{
    internal static string Build(NpcDialogueContextInput input,
        IReadOnlyList<MemoryMatch> eligibleMemories, IReadOnlyList<MemoryMatch> topicEligible,
        IReadOnlyList<MemoryMatch> selectedMemories, IReadOnlyList<ConversationTurn>? eligibleHistory,
        ConversationContinuity.Selection continuity, IReadOnlyList<NpcRelationship> contacts,
        IReadOnlyList<string> subjects, string relationshipStatus, bool priorStatement, bool fallback)
    {
        var report = new StringBuilder();
        report.AppendLine($"Campaign #{input.CampaignId} | {input.Npc.Name} (#{input.Npc.CharacterId})");
        report.AppendLine($"Listener: {input.SpeakerName ?? "(unspecified)"}");
        report.AppendLine($"Campaign moment: {input.Moment?.ToString() ?? "(not specified)"}");
        report.AppendLine($"Question: {input.Question.Trim()}");
        report.AppendLine($"Prepared lies: {(input.AllowPreparedLies ? "permitted" : "not permitted")}");
        report.AppendLine(fallback
            ? "Outcome: cautious local fallback; NO reply-generation chat request."
            : "Outcome: selected context used for reply generation.");
        report.AppendLine(relationshipStatus);
        report.AppendLine();

        report.AppendLine("MEMORIES — rank by cosine distance, then topic filter, up to five selected");
        report.AppendLine("Database search: current campaign and NPC, matching embedding model, embedded only,");
        report.AppendLine("non-secret, chronologically eligible, prepared lies only when permitted; top 25.");
        report.AppendLine("Records removed by the database or outside the top 25 are not enumerated here.");
        report.AppendLine($"Named subject(s): {(subjects.Count == 0 ? "(none)" : string.Join(", ", subjects))}");
        report.AppendLine($"Returned {input.CandidateMemories.Count}; selected {selectedMemories.Count}.");
        var eligibleIds = eligibleMemories.Select(m => m.Id).ToHashSet();
        var topicIds = topicEligible.Select(m => m.Id).ToHashSet();
        var selectedIds = selectedMemories.Select(m => m.Id).ToHashSet();
        foreach (var memory in input.CandidateMemories)
        {
            if (!eligibleIds.Contains(memory.Id))
            {
                report.AppendLine($"  #{memory.Id}: excluded by privacy/time/cover-story boundary (content omitted).");
                continue;
            }
            var selected = selectedIds.Contains(memory.Id);
            var reason = selected ? "Selected" : topicIds.Contains(memory.Id)
                ? "Excluded — beyond five-memory limit" : "Excluded — named-subject/topic mismatch";
            report.AppendLine($"  #{memory.Id} | {reason} | distance {memory.CosineDistance:F3} | " +
                $"{memory.KnowledgeStatus} | {Moment(memory.WorldDay, memory.WorldTime)}");
            if (selected) report.AppendLine($"    {memory.Content}");
        }
        report.AppendLine();

        report.AppendLine("DIRECTED NPC RELATIONSHIPS — explicit name or specific history/role overlap, up to five");
        var selectedContacts = contacts.Select(r => r.TargetId).ToHashSet();
        var matchingContacts = NpcRelationshipScope.Select(input.Relationships,
            input.CampaignNames, input.Question, int.MaxValue).Select(r => r.TargetId).ToHashSet();
        foreach (var relationship in input.Relationships)
        {
            if (relationship.IsSecret)
            {
                report.AppendLine($"  Target #{relationship.TargetId}: excluded — private relationship (content omitted).");
                continue;
            }
            var selected = selectedContacts.Contains(relationship.TargetId);
            var reason = selected
                ? CampaignNameMatcher.Mentions(input.Question, input.CampaignNames, relationship.TargetId)
                    ? "Selected — named/alias match" : "Selected — history/role match"
                : relationship.TargetType != "npc" ? "Excluded — not an NPC contact"
                : matchingContacts.Contains(relationship.TargetId) ? "Excluded — beyond five-contact limit"
                : "Excluded — no name or topical match";
            report.AppendLine($"  {relationship.TargetName} (#{relationship.TargetId}): {reason}");
            if (selected) report.AppendLine($"    {relationship.Description}");
        }
        report.AppendLine();

        report.AppendLine("APPROVED CONVERSATION HISTORY — six recent + up to five relevant older exchanges");
        report.AppendLine($"Prior NPC statement passes named-subject fallback gate: {(priorStatement ? "yes" : "no")}");
        report.AppendLine("The fallback gate checks all chronologically eligible turns, not just selected turns.");
        var eligibleTurns = (eligibleHistory ?? []).Select(t => t.Id).ToHashSet();
        var selectedTurns = continuity.Turns.Select(t => t.Id).ToHashSet();
        var earlierTurns = continuity.EarlierRelevant.Select(t => t.Id).ToHashSet();
        foreach (var turn in input.ApprovedHistory ?? [])
        {
            var reason = !eligibleTurns.Contains(turn.Id) ? "Excluded — future campaign moment"
                : earlierTurns.Contains(turn.Id) ? "Selected — relevant older exchange (also excerpted in JSON)"
                : selectedTurns.Contains(turn.Id) ? "Selected — recent exchange"
                : "Excluded — older, not in top relevant exchanges";
            report.AppendLine($"  Exchange #{turn.Id} | {Moment(turn.WorldDay, turn.WorldTime)} | {reason}");
        }
        return report.ToString();
    }

    private static string Moment(int? day, TimeOnly? time) =>
        day is int value ? $"Day {value}" + (time is TimeOnly t ? $" {t:HH:mm}" : "") : "Undated";
}
