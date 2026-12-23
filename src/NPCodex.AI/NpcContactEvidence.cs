using NPCodex.Data;

namespace NPCodex.AI;

/// <summary>
/// Builds the textual contact check inputs from the context already selected
/// for this NPC, never the entire campaign roster or the other speaker's
/// claims. A supported name is still not proof of any claim about the person.
/// </summary>
internal static class NpcContactEvidence
{
    internal static string[] Build(
        IReadOnlyList<MemoryMatch> memories, IReadOnlyList<NpcRelationship> relationships,
        IReadOnlyList<ConversationTurn> history, CampaignCharacterNames names,
        NpcChatProfile npc, string? speakerName, IReadOnlyList<string> speakerAliases,
        bool allowPreparedLies)
    {
        return memories.Where(m => !m.IsSecret &&
                (allowPreparedLies || m.KnowledgeStatus != MemoryKnowledgeStatus.CoverStory))
            .Select(m => m.Content)
            .Concat(relationships.Where(r => !r.IsSecret).SelectMany(r =>
                CampaignNameMatcher.NamesOf(names, r.TargetId)
                    .Append(r.TargetName).Append(r.Description)))
            .Concat(history.Select(t => t.NpcReply))
            .Concat(speakerAliases)
            .Concat(new[] { npc.Name, speakerName ?? "", npc.Occupation ?? "",
                npc.CurrentLocation ?? "", npc.LocationRoles ?? "" })
            .ToArray();
    }
}
