using NPCodex.Data;

namespace NPCodex.AI;

/// <summary>Read-only data access; selection and prompt construction have no database dependency.</summary>
internal sealed class NpcDialogueContextLoader(NPCodexDatabase database, NpcMemoryService memoryService)
{
    internal async Task<NpcDialogueContextInput> LoadAsync(long campaignId, long npcId,
        string question, IReadOnlyList<ConversationTurn>? history, long? playerCharacterId,
        WorldMoment? moment, bool allowPreparedLies, CancellationToken cancellationToken)
    {
        var npc = await database.GetNpcChatProfileAsync(campaignId, npcId, cancellationToken)
            ?? throw new InvalidOperationException(
                $"NPC {npcId} was not found in campaign {campaignId}.");
        var memories = await memoryService.SearchAsync(campaignId, npcId, question,
            maxResults: 25, cancellationToken: cancellationToken, includeSecretMemories: false,
            currentWorldDay: moment?.Day, currentWorldTime: moment?.Time,
            includeCoverStories: allowPreparedLies);
        var personality = await database.GetNpcPersonalityAsync(campaignId, npcId, cancellationToken);
        var names = await database.GetCampaignCharacterNamesAsync(campaignId, cancellationToken);
        var speakerName = playerCharacterId is long speakerId
            ? await database.GetDialogueSpeakerNameAsync(campaignId, speakerId, cancellationToken)
            : null;
        var attitude = playerCharacterId is long pcId
            ? await database.GetNpcAttitudeAsync(campaignId, npcId, pcId, cancellationToken)
            : null;
        var relationships = await database.GetNpcRelationshipsAsync(campaignId, npcId, cancellationToken);
        return new(campaignId, npc, question, history, playerCharacterId, moment,
            allowPreparedLies, memories, personality, names, speakerName, attitude, relationships);
    }
}
