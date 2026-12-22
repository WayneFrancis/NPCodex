using NPCodex.Data;

namespace NPCodex.AI;

internal sealed record NpcDialogueContextInput(long CampaignId, NpcChatProfile Npc,
    string Question, IReadOnlyList<ConversationTurn>? ApprovedHistory, long? PlayerCharacterId,
    WorldMoment? Moment, bool AllowPreparedLies, IReadOnlyList<MemoryMatch> CandidateMemories,
    NpcPersonality Personality, CampaignCharacterNames CampaignNames, string? SpeakerName,
    NpcAttitude? Attitude, IReadOnlyList<NpcRelationship> Relationships);

/// <summary>Only selected reference data is used by the prompt builder.</summary>
internal sealed record NpcDialogueContext(NpcChatProfile Npc, string Question,
    WorldMoment? Moment, bool AllowPreparedLies, NpcPersonality Personality,
    CampaignCharacterNames CampaignNames, string? SpeakerName, IReadOnlyList<string> SpeakerAliases,
    NpcAttitude? Attitude, IReadOnlyList<NpcRelationship> Relationships,
    IReadOnlyList<MemoryMatch> Memories, ConversationContinuity.Selection Continuity,
    string RelationshipStatus, string RelationshipDirective, bool UseFallback,
    string SelectionReport);

/// <summary>Deterministic evidence selection, independent of database and model transport.</summary>
internal static class NpcDialogueContextSelector
{
    internal static NpcDialogueContext Select(NpcDialogueContextInput input)
    {
        var (campaignId, npc, playerSays, approvedHistory, playerCharacterId, currentMoment,
            allowPreparedLies, candidateMemories, personality, campaignNames, speakerName,
            attitude, _) = input;
        // The database applies the same eligibility filters before ranking.
        // Keep them at this boundary too so an alternative source cannot leak private data.
        var eligibleMemories = candidateMemories.Where(m => !m.IsSecret &&
            (allowPreparedLies || m.KnowledgeStatus != MemoryKnowledgeStatus.CoverStory) &&
            (currentMoment is not { } now || m.WorldDay is not int day ||
                day < now.Day || (day == now.Day &&
                    (m.WorldTime is not TimeOnly time || time <= now.Time)))).ToArray();
        var namedSubjects = NpcEvidenceScope.NamedSubjects(playerSays);
        var topicEligible = NpcEvidenceScope.FilterNamedSubject(
            eligibleMemories, namedSubjects, playerSays);
        var memories = topicEligible.Take(5).ToArray();
        var relevantHistory = NpcEvidenceScope.ExcludeFutureTurns(approvedHistory, currentMoment);
        var continuity = ConversationContinuity.Select(relevantHistory, playerSays);
        var speakerAliases = playerCharacterId is long speakerId
            ? CampaignNameMatcher.NamesOf(campaignNames, speakerId).ToArray()
            : Array.Empty<string>();

        // The difference between "no player selected", "no relationship",
        // and "relationship deliberately private" matters when debugging.
        // None of those cases sends an attitude score or private note to Qwen.
        string relationshipStatus;
        string relationshipDirective;
        if (playerCharacterId is null)
        {
            attitude = null;
            relationshipStatus = "No initiating speaker selected — no disposition applied.";
            relationshipDirective = "No directed opinion about the current speaker is provided.";
        }
        else if (attitude is null)
        {
            relationshipStatus = $"No saved attitude for initiating character #{playerCharacterId}.";
            relationshipDirective = "No directed opinion about the current speaker is provided.";
        }
        else if (attitude.IsSecret)
        {
            relationshipStatus = $"Opinion of {attitude.TargetCharacterName} is PRIVATE — not sent to Qwen.";
            relationshipDirective = "No directed opinion about the current speaker is provided.";
            attitude = null;
        }
        else
        {
            relationshipStatus =
                $"Applied {npc.Name} → {attitude.TargetCharacterName}: " +
                $"{attitude.Disposition:+0;-0;0} ({DispositionBand(attitude.Disposition)}).";
            relationshipDirective =
                $"This NPC's current attitude toward the speaker " +
                $"({attitude.TargetCharacterName}) is {attitude.Disposition:+0;-0;0} out of -100 to +100. " +
                DispositionBehavior(attitude.Disposition);
        }

        if (speakerName is not null)
            relationshipStatus = $"Speaking to {speakerName}. " + relationshipStatus;
        if (relevantHistory is { Count: > 0 })
            relationshipStatus +=
                $" Conversation context: {continuity.RecentCount} recent + " +
                $"{continuity.EarlierRelevant.Count} relevant older approved exchanges " +
                $"({relevantHistory.Count} chronologically eligible total).";

        // The NPC's "opinion / history" of Red can describe their usual
        // scout, even when Rowan asks "which scout?" instead of saying
        // "Red". Exact name matches win; other non-secret directed histories
        // need specific topical overlap. No unrelated social graph, secrets,
        // or relationship toward the listener are included as contacts.
        var referencedNpcRelationships = NpcRelationshipScope.Select(
            input.Relationships,
            campaignNames, playerSays);
        if (referencedNpcRelationships.Count > 0)
            relationshipStatus += " Relevant NPC contacts: " +
                string.Join(", ", referencedNpcRelationships.Select(r=>
                    r.TargetName +
                    (CampaignNameMatcher.Mentions(playerSays,campaignNames,r.TargetId)
                        ? " (named)" : " (history/role match)"))) + ".";

        var excludedAsOffTopic = eligibleMemories.Length - topicEligible.Count;
        if (namedSubjects.Count > 0)
            relationshipStatus +=
                $" Named subject(s): {string.Join(", ", namedSubjects)}. " +
                $"Topic evidence: {memories.Length} relevant memory/memories; " +
                $"{excludedAsOffTopic} other candidate(s) excluded.";


        var priorStatement = NpcEvidenceScope.HasPriorNpcStatementAbout(
            relevantHistory, namedSubjects, playerSays);
        var useFallback = namedSubjects.Count > 0 && memories.Length == 0 &&
            referencedNpcRelationships.Count == 0 && !priorStatement;

        var report = DialogueEvidenceReport.Build(input, eligibleMemories, topicEligible,
            memories, relevantHistory, continuity, referencedNpcRelationships,
            namedSubjects, relationshipStatus, priorStatement, useFallback);
        return new(npc, playerSays.Trim(), currentMoment, allowPreparedLies,
            personality with { PrivateDmNotes = "" }, campaignNames, speakerName, speakerAliases,
            attitude, referencedNpcRelationships, memories, continuity,
            relationshipStatus, relationshipDirective, useFallback, report);
    }

    private static string DispositionBand(short score) => score switch
    {
        <= -75 => "deeply hostile",
        <= -40 => "strongly unfriendly",
        <= -10 => "wary",
        < 10 => "neutral",
        < 40 => "cautiously friendly",
        < 75 => "friendly",
        _ => "strongly affectionate or loyal"
    };

    /// <summary>
    /// Concrete, observable behavioural guidance matters more to small local
    /// models than a lone numerical disposition inside JSON.
    /// Keep the guidance about presentation and willingness, not invented facts.
    /// </summary>
    private static string DispositionBehavior(short score) => score switch
    {
        <= -75 =>
            "VERY STRONG NEGATIVE ATTITUDE. You distrust and dislike this person intensely. " +
            "Be visibly cold, terse and openly unwelcoming. You have little patience for them. " +
            "Do not volunteer help or friendly reassurance; decline optional requests, " +
            "and consider asking them to leave. Do not make threats, invent wrongdoings, " +
            "or break established promises solely because of this attitude.",
        <= -40 =>
            "STRONG NEGATIVE ATTITUDE. Be distinctly unfriendly, skeptical and impatient. " +
            "Offer only necessary or routine assistance, no unsolicited favours. " +
            "Do not invent a reason for the distrust.",
        <= -10 =>
            "MILD NEGATIVE ATTITUDE. Be reserved and suspicious, with guarded or curt answers. " +
            "Avoid unnecessary confidences while still handling reasonable requests.",
        < 10 =>
            "NEUTRAL ATTITUDE. Be businesslike and even-handed; neither personal warmth " +
            "nor special hostility is justified solely by this relationship.",
        < 40 =>
            "MILD POSITIVE ATTITUDE. Be recognisably welcoming and reasonably patient. " +
            "Show familiarity and a willingness to help, while keeping practical boundaries.",
        < 75 =>
            "CLEARLY POSITIVE ATTITUDE. Be genuinely friendly, trusting and helpful, " +
            "and willing to take a little extra time for this person.",
        _ =>
            "VERY STRONG POSITIVE ATTITUDE. Be notably warm, trusting, loyal and supportive. " +
            "You value the person deeply, while still respecting established facts and boundaries."
    };

}
