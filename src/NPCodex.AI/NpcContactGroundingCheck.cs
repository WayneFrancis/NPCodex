using System.Text.RegularExpressions;
using NPCodex.Data;

namespace NPCodex.AI;

/// <summary>
/// Cheap post-generation guard for the very common small-model failure of
/// inventing a NEW named contact in answer to "which scout should I hire?".
/// This flags candidates for one bounded retry; it never adds world facts.
/// </summary>
internal static class NpcContactGroundingCheck
{
    private static readonly Regex Capitalized = new(
        @"\b[\p{Lu}][\p{Ll}\p{M}]{1,}\b", RegexOptions.CultureInvariant);

    // A sentence-opening word is not automatically a proper name. Only
    // treat one as a candidate when the following words suggest a claim
    // about a person, or the candidate is a known campaign name.
    private static readonly Regex PersonPredicate = new(
        @"^\s+(?:would|could|can|is|has|knows|will|might|should|works|was|offers)\b",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    private static readonly Regex ReferralPrefix = new(
        @"\b(?:recommend|hire|recruit|choose|contact|ask|try|send for|start with|go with|speak (?:to|with)|talk to|look for|seek out)\s*$",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    private static readonly HashSet<string> ProseWords = new(
        StringComparer.OrdinalIgnoreCase)
    {
        "The","This","That","But","And","For","With","When","Where",
        "While","Then","Well","Yes","No","Now","So","Though","If",
        "Because","Perhaps","Maybe","Certainly","Actually","However",
        "Besides","Just","Still","First","Next","Otherwise","Instead",
        "Very","Sure","What","Who","Which","Why","How","Let",
        "It","He","She","They","We","You","Someone","Anyone","Nobody",
        "Everyone","Nothing","Something","One","There","Here",
        "I'd","I've","You're","We're","I'll","He's","She's"
    };

    internal static string? UnsupportedName(
        string question,string reply,CampaignCharacterNames index,
        IEnumerable<string> evidence)
    {
        // Do not impose a proper-noun policy on ordinary philosophical or
        // geographical discussion. Only person/agent referral questions.
        if(!Regex.IsMatch(question,
            @"\b(scout|scouts|hire|hiring|contract|recruit|recommend|whom|who|which|contact|send|guide|messenger)\b",
            RegexOptions.IgnoreCase | RegexOptions.CultureInvariant))
            return null;

        // Campaign names are an identity index, not a list of names known
        // by this NPC. Only names supported by already selected NPC evidence
        // (or an eligible alias of such a name) can ground a recommendation.
        var sources = evidence.ToArray();
        var knownNames = index.Characters.Select(c => c.Name)
            .Concat(index.Aliases.Select(a => a.Alias)).ToArray();
        var supportedNames = index.Characters
            .Select(c => CampaignNameMatcher.NamesOf(index, c.CharacterId))
            .Where(variants => variants.Any(name =>
                sources.Any(source => ContainsWord(source, name))))
            .SelectMany(variants => variants).ToArray();

        foreach (Match m in Capitalized.Matches(reply))
        {
            if (ProseWords.Contains(m.Value)) continue;
            var isKnown = knownNames.Any(name => ContainsWord(name, m.Value));
            var startsSentence = IsStartOfSentence(reply, m.Index);
            var directReferral = ReferralPrefix.IsMatch(reply[..m.Index]);
            var personClaim = startsSentence &&
                PersonPredicate.IsMatch(reply[(m.Index + m.Length)..]);
            if (startsSentence && !isKnown && !personClaim) continue;
            if (supportedNames.Any(name => ContainsWord(name, m.Value))) continue;
            if (sources.Any(source => ContainsWord(source, m.Value))) continue;

            // The current question may introduce a name or location to
            // acknowledge. It is NOT sufficient to recommend that person.
            if (!directReferral && !personClaim && ContainsWord(question, m.Value))
                continue;
            return m.Value;
        }
        return null;
    }

    private static bool ContainsWord(string text,string word)=>
        Regex.IsMatch(text,
            $@"(?<![\p{{L}}\p{{N}}]){Regex.Escape(word)}(?![\p{{L}}\p{{N}}])",
            RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    private static bool IsStartOfSentence(string reply,int index)
    {
        for(int i=index-1;i>=0;i--)
        {
            if (reply[i] is '\n' or '\r') return true;
            if (char.IsWhiteSpace(reply[i]) || reply[i] is '"' or '“' or '”') continue;
            return reply[i] is '.' or '!' or '?';
        }
        return true;
    }

    internal static bool ContradictsBrokerResponsibility(string question,
        string reply,IReadOnlyList<NpcRelationship> relevant)
    {
        if(!Regex.IsMatch(question,
            @"\b(scout|scouts|hiring|hire|contract|map|mapmaker|cartographer)\b",
            RegexOptions.IgnoreCase | RegexOptions.CultureInvariant))
            return false;
        bool broker=relevant.Any(r=>!r.IsSecret && Regex.IsMatch(r.Description,
            @"\b(responsible for hiring|arranges? (?:the )?scouts?|middle[ -]?m[ae]n|intermediar(?:y|ies)|broker)\b",
            RegexOptions.IgnoreCase | RegexOptions.CultureInvariant));
        if(!broker) return false;

        // Only flag affirmative instructions that the listener, rather
        // than the speaker, must arrange another specialist directly.
        return Regex.IsMatch(reply,
            @"\b(?:you|your best bet)\s+(?:should|could|need to|have to|must|can|might|would)\s+(?:(?![.!?]).){0,55}\b(?:talk to|speak (?:to|with)|contact|visit|go to|ask)\b",
            RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)
            && Regex.IsMatch(reply,
            @"\b(directly|yourself|mapmaker|cartographer)\b",
            RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
    }

    internal static string CautiousBrokerReply(
        string style, string question, IReadOnlyList<NpcRelationship> relevant,
        CampaignCharacterNames index, short listenerDisposition = 0)
    {
        // The old repair template was written for the Mira/Red example.
        // Keep the supported scout referral only for an actual scout request;
        // do not infer a preferred contact for any other occupation.
        var scoutQuestion = Regex.IsMatch(question, @"\bscouts?\b",
            RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
        string? knownName = null;
        if (scoutQuestion)
        {
            foreach (var relationship in relevant.Where(r => !r.IsSecret))
            {
                // Only an explicit affirmative current preference about this
                // character is strong enough for the deterministic fallback.
                // Other wordings remain available to the model; if uncertain,
                // the fallback must not turn them into a new factual assertion.
                var names = CampaignNameMatcher.NamesOf(index, relationship.TargetId);
                knownName = names.FirstOrDefault(name => Regex.IsMatch(
                    relationship.Description,
                    $@"(?<![\p{{L}}\p{{N}}]){Regex.Escape(name)}\s+is\s+(?:my|his|her|their|the)\s+(?:first pick|first choice|preferred|go-to)\s+(?:as\s+(?:a|the)\s+)?scout\b",
                    RegexOptions.IgnoreCase | RegexOptions.CultureInvariant));
                if (knownName is not null) break;
            }
        }

        // When a role or contact cannot be established, a general expression
        // of uncertainty is safer than inventing terrain, services or plans.
        if (style == "Guarded" || listenerDisposition <= -10)
            return "I'd need to check before I could recommend anyone.";
        return knownName is null
            ? "I don't have a confirmed recommendation. I'd need to check who can do that work."
            : $"{knownName} is my first choice for that work. I'd need to ask whether they can help.";
    }
}
