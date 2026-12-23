using NPCodex.Desktop;
using System.Drawing;
using NPCodex.AI;
using NPCodex.Data;
using System.Data;

int passed=0,failed=0;
void Check(string name,Action test)
{
    try
    {
        test();
        passed++;
        Console.WriteLine("PASS "+name);
    }
    catch(Exception ex)
    {
        failed++;
        Console.WriteLine("FAIL "+name+": "+ex.Message);
    }
}
void Assert(bool condition,string message)
{
    if(!condition) throw new Exception(message);
}

// Representative fixtures model how the user's dialogue actually stores
// "NPC's opinion / history": directed character_relationships, NOT vectors.
const string redHistory =
    "Mira finds him crass but needs his skills when working to get maps made " +
    "by Millard. She is responsible for hiring scouts to gather intel for " +
    "when she needs Millard to make a map for her client. " +
    "Red is her first pick as a scout for hire.";
const string question =
    "Don't you act as the middle man between clients and Millard and scouts " +
    "and Millard? What scout would you contract with to gather intel about the swamps?";
var names=new CampaignCharacterNames(
    [new CharacterNameEntry(1,"Mira"),
     new CharacterNameEntry(2,"Rowan"),
     new CharacterNameEntry(3,"Darrin Reed"),
     new CharacterNameEntry(4,"Millard"),
     new CharacterNameEntry(5,"Davin")],
    [new CharacterAlias(6,3,"Red")]);
var red=new NpcRelationship(3,"Darrin Reed","npc",-25,redHistory,false);
var millard=new NpcRelationship(4,"Millard","npc",20,
    "Millard draws maps when commissioned. Mira is his intermediary.",false);
var irrelevant=new NpcRelationship(5,"Davin","npc",25,
    "Davin bakes honeycakes and keeps a bakery by the south gate.",false);
var secret=new NpcRelationship(6,"Secret Contact","npc",50,
    "A secret scout knows the swamps intimately.",true);

Check("Mira's unnamed first-pick scout Red is retrieved by role",()=>
{
    var result=NpcRelationshipScope.Select(
        [red,millard,irrelevant],names,question);
    Assert(result.Any(r=>r.TargetId==3),
        "The non-secret Red history must reach the dialogue prompt.");
    Assert(result.Any(r=>r.TargetId==4),
        "The question explicitly names Millard.");
    Assert(!result.Any(r=>r.TargetId==5),
        "The baker's unrelated history must stay out.");
});
Check("Role question about scouts finds a contact without naming Red",()=>
{
    var found=NpcRelationshipScope.Select(
        [red,millard,irrelevant],names,
        "Which scout would you recommend?");
    Assert(found.Count==1 && found[0].TargetId==red.TargetId,
        "A specific occupation alone should retrieve Red.");
});
Check("Case-insensitive canonical and alias name resolution",()=>
{
    var a=NpcRelationshipScope.Select([red,millard],names,
        "would you choose red for this work?");
    var b=NpcRelationshipScope.Select([red,millard],names,
        "What about Darrin Reed?");
    Assert(a.Count==1 && a[0].TargetId==3,
        "red should match the alias Red.");
    Assert(b.Count==1 && b[0].TargetId==3,
        "Darrin Reed should match the same contact.");
});
Check("A general question doesn't dump unrelated opinions",()=>
{
    Assert(NpcRelationshipScope.Select([red,millard,irrelevant],names,
        "How are you today?").Count==0,
        "Generic conversation should not reveal the social graph.");
});
Check("Non-secret relationship rule excludes confidential scouts",()=>
{
    var scoped=NpcRelationshipScope.Select(
        [red,secret],names,"Who are your scouts?");
    Assert(scoped.Count==1 && scoped[0].TargetId==3,
        "Secret NPC relationship must be excluded even when relevant.");
});
Check("A low-quality broad keyword isn't enough for relationship disclosure",()=>
{
    var selected=NpcRelationshipScope.Select(
        [red,millard],names,"I drew a map.");
    Assert(selected.Count==0,"Map alone must not dump all contacts.");
});
Check("A user can explicitly name an unrelated contact",()=>
{
    var selected=NpcRelationshipScope.Select(
        [red,irrelevant],names,"Where is Davin?");
    Assert(selected.Count==1 && selected[0].TargetId==5,
        "Unambiguous explicit target should be included.");
});
Check("Invented scout Kael is rejected when Red is the only known pick",()=>
{
    var unsupported=NpcContactGroundingCheck.UnsupportedName(
        question,"For the swamps, I'd recommend Kael of the Iron Path. " +
                 "He's reliable and knows the terrain.",names,[redHistory]);
    Assert(unsupported=="Kael",
        $"Kael must be flagged, actually got {unsupported ?? "null"}.");
});
Check("Correct grounded advice about Red is not flagged",()=>
{
    var unsupported=NpcContactGroundingCheck.UnsupportedName(
        question,"I would start with Red. He's my first choice, " +
                 "though I would need to ask about the swamps.",names,
        [redHistory]);
    Assert(unsupported is null,
        $"Don't reject Red: {unsupported}.");
});
Check("Normal words at starts of sentences aren't mistaken for contacts",()=>
{
    var unsupported=NpcContactGroundingCheck.UnsupportedName(
        question,"I'd speak with Red. Perhaps we can arrange that.",names,
        [redHistory]);
    Assert(unsupported is null,$"Unexpected contact: {unsupported}.");
});
Check("Delegating the scout contract to Millard is a continuity error",()=>
{
    Assert(NpcContactGroundingCheck.ContradictsBrokerResponsibility(
        question,"You should go talk to Millard directly about hiring a scout.",
        [red,millard]),
        "Mira has established that she handles hiring.");
});
Check("Mira may still personally speak to the mapmaker",()=>
{
    Assert(!NpcContactGroundingCheck.ContradictsBrokerResponsibility(
        question,"I'll speak with Millard myself after I arrange a scout.",
        [red,millard]),
        "The middleman speaking to Millard is not delegating to Rowan.");
});
Check("No broker knowledge means no false contradiction",()=>
{
    Assert(!NpcContactGroundingCheck.ContradictsBrokerResponsibility(
        question,"You should contact Millard directly.",[irrelevant]),
        "Do not claim an unstated intermediary role.");
});
Check("Fallback uses stored nickname and never invents swamp expertise",()=>
{
    var reply=NpcContactGroundingCheck.CautiousBrokerReply(
        "Natural",question,[red,millard],names);
    Assert(reply.Contains("Red") &&
        !reply.Contains("Kael") &&
        reply.Contains("ask whether",StringComparison.OrdinalIgnoreCase) &&
        !reply.Contains("swamp", StringComparison.OrdinalIgnoreCase),
        "Only the recorded preferred contact and an availability check, without invented geography.");
});
Check("Guarded fallback can withhold a contact without fabricating one",()=>
{
    var reply=NpcContactGroundingCheck.CautiousBrokerReply(
        "Guarded",question,[red,millard],names);
    Assert(!reply.Contains("Red") && !reply.Contains("Kael"),
        "A guarded NPC may withhold the scout's identity.");
});


Check("Negative world moments are ordinary signed dates",()=>
{
    var day=new WorldMoment(-240,new TimeOnly(9,30));
    Assert(day.Day==-240 &&
        day.ToString()=="Day -240 at 09:30",
        "Events centuries or months before the campaign stay negative.");
    Assert(new WorldMoment(0,new TimeOnly(0,0)).Day==0,
        "Campaign day zero is a valid prelude, not an unknown date.");
});

Check("Conversation chronology excludes future turns across negative days",()=>
{
    var turns=new[]
    {
        new ConversationTurn(1,1,"First","Earlier",DateTime.UtcNow)
            { WorldDay=-20, WorldTime=new TimeOnly(8,0) },
        new ConversationTurn(2,2,"Second","Today",DateTime.UtcNow)
            { WorldDay=-5, WorldTime=new TimeOnly(8,0) },
        new ConversationTurn(3,3,"Third","Later today",DateTime.UtcNow)
            { WorldDay=-5, WorldTime=new TimeOnly(16,0) },
        new ConversationTurn(4,4,"Fourth","Tomorrow",DateTime.UtcNow)
            { WorldDay=-4, WorldTime=new TimeOnly(8,0) }
    };
    var chosen=NpcEvidenceScope.ExcludeFutureTurns(
        turns,new WorldMoment(-5,new TimeOnly(9,0)));
    Assert(chosen is not null && chosen.Count==2 &&
        chosen.Select(t=>t.Id).SequenceEqual(new long[]{1,2}),
        "Negative dates must respect chronological ordering and time.");
});

Check("Column filters combine text, bool and numeric cells",()=>
{
    var data=new DataTable();
    data.Columns.Add("Character",typeof(string));
    data.Columns.Add("Secret",typeof(bool));
    data.Columns.Add("Score",typeof(double));
    data.Rows.Add("Mira",true,0.91);
    data.Rows.Add("Rowan",false,0.23);
    data.Rows.Add("Millard",false,0.19);
    data.DefaultView.RowFilter=GridTextFilter.Build(data.Columns,
        new Dictionary<int,string>{{0,"mi"},{1,"False"}});
    Assert(data.DefaultView.Count==1 &&
        (string)data.DefaultView[0]["Character"]=="Millard",
        "Both character-name and boolean column filters must work together.");
    data.DefaultView.RowFilter=GridTextFilter.Build(data.Columns,
        new Dictionary<int,string>{{2,"0.91"}});
    Assert(data.DefaultView.Count==1 &&
        (string)data.DefaultView[0]["Character"]=="Mira",
        "Numeric scores must also support typed text filters.");
});

Check("Statement and memory search literal filters escape punctuation",()=>
{
    var data=new DataTable();
    data.Columns.Add("What was said",typeof(string));
    data.Rows.Add("Red's [map] is 40% complete *");
    data.Rows.Add("Reds map is done");
    foreach(var literal in new[]{"Red's","[map]","40%","*"})
    {
        data.DefaultView.RowFilter=GridTextFilter.Build(data.Columns,
            new Dictionary<int,string>{{0,literal}});
        Assert(data.DefaultView.Count==1,
            $"Literal filter {literal} should not be interpreted as a wildcard.");
    }
    data.DefaultView.RowFilter=GridTextFilter.Build(data.Columns,
        new Dictionary<int,string>{{0,""}});
    Assert(data.DefaultView.Count==2,"Clearing the filter restores rows.");
});

// Phase 12A: contact grounding is limited to evidence actually supplied to
// the replying NPC, not all names in the campaign or the player's assertions.
Check("A sentence-opening invented referral is detected", () =>
{
    var unsupported = NpcContactGroundingCheck.UnsupportedName(
        question, "Kael would be a perfect scout.", names, [redHistory]);
    Assert(unsupported == "Kael", $"Expected Kael, got {unsupported ?? "null"}.");
});
Check("A name existing in the campaign is not sufficient to recommend them", () =>
{
    var unsupported = NpcContactGroundingCheck.UnsupportedName(
        question, "I'd recommend Davin.", names, [redHistory]);
    Assert(unsupported == "Davin", "The campaign index does not establish the NPC knows Davin.");
});
Check("A question naming a contact is not evidence for a recommendation", () =>
{
    var namedQuestion = "Would you recommend Davin?";
    Assert(NpcContactGroundingCheck.UnsupportedName(
        namedQuestion, "I'd recommend Davin.", names, [redHistory]) == "Davin",
        "Player's unsupported question must not introduce a known hire.");
    Assert(NpcContactGroundingCheck.UnsupportedName(
        namedQuestion, "I don't know Davin.", names, [redHistory]) is null,
        "Acknowledging the player's mentioned name is allowed.");
});
Check("An eligible alias grounds the same canonical character", () =>
{
    Assert(NpcContactGroundingCheck.UnsupportedName(
        question, "I'd recommend Darrin Reed.", names, [redHistory]) is null,
        "Red is a unique approved alias for Darrin Reed.");
});
Check("Non-scout referrals never receive scout/geography-specific fallbacks", () =>
{
    var fallback = NpcContactGroundingCheck.CautiousBrokerReply(
        "Natural", "Who would you hire to repair a ship?", [red,millard], names);
    Assert(!fallback.Contains("Red") && !fallback.Contains("scout", StringComparison.OrdinalIgnoreCase)
        && !fallback.Contains("swamp", StringComparison.OrdinalIgnoreCase),
        "The same evidence cannot establish a preferred ship repairer.");
});
Check("Fallback does not reveal a contact to a distrustful listener", () =>
{
    var fallback = NpcContactGroundingCheck.CautiousBrokerReply(
        "Warm", question, [red,millard], names, -55);
    Assert(!fallback.Contains("Red"), "A distrustful fallback should withhold the name.");
});
Check("Fallback does not select a secret relationship", () =>
{
    var privateRed = red with { IsSecret = true };
    var fallback = NpcContactGroundingCheck.CautiousBrokerReply(
        "Natural", question, [privateRed], names);
    Assert(!fallback.Contains("Red"), "Secret source must not supply the name.");
});

Check("A negated preferred contact is not promoted by the fallback", () =>
{
    var negated = red with { Description = "Red is not her first pick as a scout." };
    var fallback = NpcContactGroundingCheck.CautiousBrokerReply(
        "Natural", question, [negated], names);
    Assert(!fallback.Contains("Red"), "Only affirmative current preferences qualify.");
});
Check("Contact evidence excludes private and listener-only claims", () =>
{
    var hearsay = new ConversationTurn(10, 10, "Kael is an excellent scout.",
        "I can't confirm that.", DateTime.UnixEpoch);
    var protectedMemory = new MemoryMatch(100, "Davin is a secret scout.", 3, true, 0.1);
    var lie = new MemoryMatch(101, "My preferred scout is Voss.", 3, false, 0.2)
        { KnowledgeStatus = MemoryKnowledgeStatus.CoverStory };
    var npc = new NpcChatProfile(1, "Mira", "Broker", null, null);
    var evidence = NpcContactEvidence.Build(
        [protectedMemory, lie], [red, secret], [hearsay], names, npc, "Rowan",
        ["Rowan"], allowPreparedLies: false);
    foreach (var forbidden in new[] { "Kael", "Davin", "Secret Contact", "Voss" })
        Assert(!evidence.Any(t => t.Contains(forbidden)),
            $"'{forbidden}' is not eligible to ground a contact.");
    Assert(evidence.Contains(redHistory) && evidence.Contains("Red") &&
        evidence.Contains("I can't confirm that."),
        "Eligible relationships and the NPC's prior words remain available.");
    var permitted = NpcContactEvidence.Build(
        [protectedMemory, lie], [red, secret], [hearsay], names, npc, "Rowan",
        ["Rowan"], allowPreparedLies: true);
    Assert(permitted.Contains(lie.Content) && !permitted.Contains(protectedMemory.Content),
        "Explicitly permitted prepared speech can be used; secret data remains excluded.");
});
var fixtureTurn = new ConversationTurn(11, 12, "A question", "An approved reply", DateTime.UnixEpoch)
    { SpeakerCharacterId = 2, WorldDay = -5, WorldTime = new TimeOnly(9, 0) };
DialogueDraftContext Draft(long campaign = 1, long responder = 1, long listener = 2,
    long? session = 10, string line = "Question", int day = -5, int hour = 9,
    bool lies = false, bool whisper = false,
    IEnumerable<long>? roster = null, IEnumerable<ConversationTurn>? history = null)
    => new(campaign, responder, listener, session, line,
        new WorldMoment(day, new TimeOnly(hour, 0)), lies, whisper,
        roster ?? new long[] { 1, 2, 3 }, history ?? new[] { fixtureTurn });

Check("Draft context treats roster as a set and ignores outer whitespace", () =>
{
    Assert(Draft().Matches(Draft(line: " Question  ", roster: [3, 2, 1, 3])),
        "Equivalent scene contexts must match.");
});
Check("Draft cannot be approved at a different fictional day or time", () =>
{
    var original = Draft();
    Assert(!original.Matches(Draft(day: -6)) && !original.Matches(Draft(hour: 8)),
        "Changing fictional time invalidates the candidate.");
});
Check("Draft cannot be approved for another campaign, speaker or session", () =>
{
    var original = Draft();
    Assert(!original.Matches(Draft(campaign: 2)) &&
           !original.Matches(Draft(responder: 3)) &&
           !original.Matches(Draft(listener: 3)) &&
           !original.Matches(Draft(session: 20)) &&
           !original.Matches(Draft(session: null)), "All IDs must match.");
});
Check("Draft detects changed utterance, prepared-lie permission and audience", () =>
{
    var original = Draft();
    Assert(!original.Matches(Draft(line: "Different question")) &&
           !original.Matches(Draft(lies: true)) &&
           !original.Matches(Draft(whisper: true)) &&
           !original.Matches(Draft(roster: [1,2])),
        "Any change can require regeneration.");
});
Check("Draft detects corrected or removed conversation history", () =>
{
    var original = Draft();
    Assert(!original.Matches(Draft(history: [fixtureTurn with { WorldDay = 5 }])) &&
           !original.Matches(Draft(history: [])),
        "The history's actual content and dates must match, not merely the session ID.");
});
Check("Draft context owns a defensive snapshot of mutable inputs", () =>
{
    var roster = new List<long> { 1,2,3 };
    var history = new List<ConversationTurn> { fixtureTurn };
    var original = Draft(roster: roster, history: history);
    roster.Clear();
    history.Clear();
    Assert(original.Matches(Draft()) && !original.Matches(Draft(roster: roster, history: history)),
        "Changing original collections must not mutate the stored context.");
});

ReplyGenerationContext ReplyContext(string style = "Natural", string? prompt = null)
    => new("System", prompt ?? question, style, "Mira", ["Rowan"], names,
        [redHistory, millard.Description, "Millard", "Mira", "Rowan"], [red,millard], 0, []);

Check("Clean model draft needs only one call", () =>
{
    var model = new ScriptedChatModel("I'd speak with Red.");
    var option = new NpcReplyGenerator(model).GenerateAsync(ReplyContext(), [])
        .GetAwaiter().GetResult();
    Assert(model.Calls == 1 && option.Text == "I'd speak with Red." &&
        !option.GroundingAdjusted && !option.NeedsSpeakerReview,
        "A clean draft is not rewritten.");
});
Check("Failed grounding retries use bounded evidence-led fallback", () =>
{
    var model = new ScriptedChatModel("I'd recommend Kael.", "Davin would be ideal.");
    var option = new NpcReplyGenerator(model).GenerateAsync(ReplyContext(), [])
        .GetAwaiter().GetResult();
    Assert(model.Calls == 2 && option.GroundingAdjusted && option.Text.Contains("Red") &&
        !option.Text.Contains("Davin") && !option.Text.Contains("Kael"),
        "One additional grounding call; then an evidence-based fallback.");
});
Check("Final speaker review catches perspective regression introduced by grounding retry", () =>
{
    var model = new ScriptedChatModel(
        "I'd recommend Kael.", "Rowan promised to arrange this. I'd recommend Red.");
    var option = new NpcReplyGenerator(model).GenerateAsync(ReplyContext(), [])
        .GetAwaiter().GetResult();
    Assert(model.Calls == 2 && option.GroundingAdjusted && option.NeedsSpeakerReview,
        "The final draft, not an earlier candidate, controls the review flag.");
});
Check("Successful wording repair is checked again for invented contacts", () =>
{
    var model = new ScriptedChatModel(
        "Rowan asked about hiring a scout.",
        "You asked about hiring a scout. I'd recommend Kael.",
        "I'd recommend Red.");
    var option = new NpcReplyGenerator(model).GenerateAsync(ReplyContext(), [])
        .GetAwaiter().GetResult();
    Assert(model.Calls == 3 && option.SpeakerWordingAdjusted && option.GroundingAdjusted &&
        !option.NeedsSpeakerReview && option.Text.Contains("Red"),
        "A wording repair is not trusted to preserve names without rechecking.");
});
Check("An optional retry failure preserves the draft and marks its review issue", () =>
{
    var model = new ScriptedChatModel("Rowan promised to return.",
        new InvalidOperationException("Simulated transport failure"));
    var option = new NpcReplyGenerator(model).GenerateAsync(
        ReplyContext(prompt: "What did I promise?"), []).GetAwaiter().GetResult();
    Assert(model.Calls == 2 && option.NeedsSpeakerReview &&
        option.Text == "Rowan promised to return.",
        "Failed perspective retry must not silently clear the warning.");
});
Check("Duplicate alternatives remain marked after a failed variation retry", () =>
{
    const string text = "I'd recommend Red.";
    var model = new ScriptedChatModel(text, new InvalidOperationException("Offline"));
    var option = new NpcReplyGenerator(model).GenerateAsync(ReplyContext("Warm"),
        [new NpcReplyOption("Natural", text)]).GetAwaiter().GetResult();
    Assert(model.Calls == 2 && option.NeedsDisclosureReview && option.Text == text,
        "Optional retry failure must preserve the valid draft with a variation warning.");
});
Check("Cancellation before first generation makes no chat request", () =>
{
    var model = new ScriptedChatModel("Unused");
    using var cancellation = new CancellationTokenSource();
    cancellation.Cancel();
    try
    {
        _ = new NpcReplyGenerator(model).GenerateAsync(ReplyContext(), [],
            cancellation.Token).GetAwaiter().GetResult();
        throw new Exception("Expected cancellation.");
    }
    catch (OperationCanceledException) when (cancellation.IsCancellationRequested) { }
    Assert(model.Calls == 0, "No generation call should start after cancellation.");
});
Check("Cancellation from an optional retry is not swallowed", () =>
{
    using var cancellation = new CancellationTokenSource();
    var model = new ScriptedChatModel("I'd recommend Kael.",
        new Func<string>(() =>
        {
            cancellation.Cancel();
            throw new OperationCanceledException(cancellation.Token);
        }));
    try
    {
        _ = new NpcReplyGenerator(model).GenerateAsync(ReplyContext(), [],
            cancellation.Token).GetAwaiter().GetResult();
        throw new Exception("Expected cancellation.");
    }
    catch (OperationCanceledException) when (cancellation.IsCancellationRequested) { }
    Assert(model.Calls == 2, "Cancellation must terminate the retry pipeline.");
});


NpcDialogueContextInput ContextFixture(string line, IReadOnlyList<MemoryMatch>? memories = null,
    IReadOnlyList<ConversationTurn>? history = null, bool permitLies = false) =>
    new(1, new NpcChatProfile(1, "Mira", "Broker", "Town", null), line, history, 2,
        new WorldMoment(3, new TimeOnly(10, 0)), permitLies, memories ?? [],
        new NpcPersonality("Practical", "Direct", "", "", "PRIVATE-PROFILE-CANARY"),
        names, "Rowan", new NpcAttitude(2, "Rowan", 90, "PRIVATE-ATTITUDE-CANARY", true),
        [red, millard, irrelevant, secret]);

Check("Context selection and prompt exclude private and off-topic text", () =>
{
    var selected = NpcDialogueContextSelector.Select(ContextFixture(question,
        [new MemoryMatch(101, "Public scout evidence", 3, false, 0.1),
         new MemoryMatch(102, "PRIVATE-MEMORY-CANARY", 3, true, 0.01),
         new MemoryMatch(103, "FUTURE-MEMORY-CANARY", 3, false, 0.02) { WorldDay = 4 },
         new MemoryMatch(104, "COVER-STORY-CANARY", 3, false, 0.03)
             { KnowledgeStatus = MemoryKnowledgeStatus.CoverStory }]));
    var prompt = NpcDialoguePromptBuilder.Build(selected, 0, []);
    Assert(selected.Memories.Count == 1 && selected.Relationships.Any(r => r.TargetId == 3),
        "The public memory and Red's role history must survive selection.");
    Assert(prompt.Contains("Public scout evidence") && prompt.Contains("Red is her first pick"),
        "The selected public reference must be in the prompt.");
    foreach (var forbidden in new[] { "PRIVATE-PROFILE-CANARY", "PRIVATE-ATTITUDE-CANARY",
        "PRIVATE-MEMORY-CANARY", "FUTURE-MEMORY-CANARY", "COVER-STORY-CANARY",
        "honeycakes", "A secret scout knows the swamps" })
        Assert(!prompt.Contains(forbidden) && !selected.SelectionReport.Contains(forbidden),
            "Non-selected content must not leak: " + forbidden);
    Assert(selected.SelectionReport.Contains("history/role match") &&
        selected.SelectionReport.Contains("excluded by privacy/time/cover-story"),
        "Report must distinguish role and boundary decisions.");
});
Check("Context selector reports time, topic and memory budget exclusions", () =>
{
    var memories = Enumerable.Range(1, 6)
        .Select(i => new MemoryMatch(i, "Harbour Master smuggling map evidence", 3, false, i * .01))
        .Append(new MemoryMatch(7, "Completely unrelated wine", 3, false, .09)).ToArray();
    var history = new[] {
        new ConversationTurn(1, 1, "Hello", "FUTURE-REPLY-CANARY", DateTime.UnixEpoch)
            { WorldDay = 3, WorldTime = new TimeOnly(11, 0) },
        new ConversationTurn(2, 2, "Hello", "Earlier words.", DateTime.UnixEpoch)
            { WorldDay = 3, WorldTime = new TimeOnly(9, 0) }
    };
    var selected = NpcDialogueContextSelector.Select(ContextFixture(
        "Does the Harbour Master have a smuggling map?", memories, history));
    Assert(selected.Memories.Count == 5 && selected.Continuity.Turns.Count == 1,
        "Memory cap and fictional chronology apply before prompt construction.");
    Assert(selected.SelectionReport.Contains("#6 | Excluded — beyond five-memory limit") &&
        selected.SelectionReport.Contains("#7 | Excluded — named-subject/topic mismatch") &&
        selected.SelectionReport.Contains("Excluded — future campaign moment"),
        "Actual selection reasons are visible.");
    Assert(!NpcDialoguePromptBuilder.Build(selected, 0, []).Contains("FUTURE-REPLY-CANARY"),
        "Future reply must not enter reference prompt.");
});
Check("Named subject without evidence selects non-model fallback", () =>
{
    var selected = NpcDialogueContextSelector.Select(ContextFixture(
        "Does the Harbour Master have a secret smuggling map?",
        [new MemoryMatch(9, "The baker sells cakes.", 2, false, .01)]) with { Relationships = [] });
    Assert(selected.UseFallback && selected.SelectionReport.Contains("NO reply-generation chat request"),
        "Fallback status must be explicit.");
});
Check("Prepared lies are eligible only by explicit permission", () =>
{
    var cover = new MemoryMatch(50, "Prepared claim", 3, false, .1)
        { KnowledgeStatus = MemoryKnowledgeStatus.CoverStory };
    var denied = NpcDialogueContextSelector.Select(ContextFixture("What happened?", [cover]));
    var allowed = NpcDialogueContextSelector.Select(ContextFixture("What happened?", [cover], permitLies: true));
    Assert(denied.Memories.Count == 0 && allowed.Memories.Count == 1,
        "Prepared lies must be explicitly enabled.");
    Assert(NpcDialoguePromptBuilder.Build(allowed, 0, []).Contains("Prepared claim"),
        "Allowed cover story should be supplied to the model.");
});
Check("Shared model formatting retains selected turns and caps long messages", () =>
{
    var turn = new ConversationTurn(1, 1, new string('x', 700), new string('y', 700),
        DateTime.UnixEpoch) { WorldDay = -1, WorldTime = new TimeOnly(9, 30) };
    var messages = DialogueModelMessages.Build("system", "question", [turn]);
    Assert(messages.Count == 4 && messages[0].Role == "system" &&
        messages[1].Content.StartsWith("[Prior exchange on campaign Day -1 at 09:30]") &&
        messages[1].Content.EndsWith(new string('x', 650) + "…") &&
        messages[2].Content == new string('y', 650) + "…" &&
        messages[3].Content == "question", "Inspector and Ollama must share history formatting.");
});
Check("Model recorder captures successful and failed optional requests", () =>
{
    var model = new ScriptedChatModel("First", new InvalidOperationException("offline"));
    var recorder = new RecordingChatModel(model) { Candidate = "Natural" };
    Assert(recorder.GenerateAsync("initial system", "question").GetAwaiter().GetResult() == "First",
        "Recorder must preserve model response.");
    try
    {
        recorder.GenerateAsync("retry instructions", "question").GetAwaiter().GetResult();
        throw new Exception("Expected failure.");
    }
    catch (InvalidOperationException) { }
    Assert(recorder.Requests.Count == 2 && recorder.Requests[0].Outcome == "Completed" &&
        recorder.Requests[1].Outcome == "Failed or cancelled" &&
        recorder.Requests[1].Messages[0].Content == "retry instructions" &&
        recorder.Requests.All(r => r.Candidate == "Natural"),
        "Every model request must have its own outcome and message snapshot.");
});


Check("Approval without an optional NPC memory needs no missing-memory override", () =>
{
    var uncheckedBox = ApprovalMemorySelection.Resolve(true, false, "Do not accidentally save this");
    var pcResponse = ApprovalMemorySelection.Resolve(false, true, "Do not save a PC's NPC memory");
    Assert(!uncheckedBox.CreatesMemory && !uncheckedBox.RequestedButEmpty &&
        !pcResponse.CreatesMemory && !pcResponse.RequestedButEmpty,
        "Only an explicitly requested NPC memory can be saved.");
});
Check("A requested blank NPC memory requires explicit skip confirmation", () =>
{
    foreach (var value in new string?[] { null, "", " \t\r\n" })
    {
        var selection = ApprovalMemorySelection.Resolve(true, true, value);
        Assert(selection.RequestedButEmpty && !selection.CreatesMemory && selection.Content is null,
            "Prompt for confirmation rather than throwing, inventing or saving a blank memory.");
    }
});
Check("Approval preserves a written optional NPC memory", () =>
{
    var selection = ApprovalMemorySelection.Resolve(true, true, "  I agreed to help.  ");
    Assert(selection.CreatesMemory && !selection.RequestedButEmpty &&
        selection.Content == "I agreed to help.", "Nonblank authored memory is retained.");
});
Check("Window placement preserves negative-coordinate monitor positions", () =>
{
    var left = new Rectangle(-2560, 0, 2560, 1400);
    var primary = new Rectangle(0, 0, 2560, 1400);
    var normal = new Rectangle(-2300, 125, 1500, 950);
    Assert(WindowPlacementGeometry.Fit(normal, new Size(600, 450), [left, primary], primary) == normal,
        "Normal placement on a secondary display must not recenter to primary.");
});
Check("Window placement preserves an intentional span across adjacent monitors", () =>
{
    var left = new Rectangle(-2560, 0, 2560, 1400);
    var middle = new Rectangle(0, 0, 2560, 1400);
    var right = new Rectangle(2560, 0, 2560, 1400);
    var span = new Rectangle(-2300, 100, 7000, 1200);
    Assert(WindowPlacementGeometry.Fit(span, new Size(1080, 740), [left, middle, right], middle) == span,
        "Do not shrink multi-monitor windows to one screen.");
});
Check("Window placement recovers from a disconnected monitor", () =>
{
    var primary = new Rectangle(0, 0, 1920, 1040);
    var previous = new Rectangle(-4800, -200, 1450, 960);
    var fitted = WindowPlacementGeometry.Fit(previous, new Size(1080, 740), [primary], primary);
    Assert(primary.Contains(fitted) && fitted.Size == previous.Size,
        "A missing monitor must not strand the window or unnecessarily shrink it.");
});
Check("Window placement adjusts oversized or inaccessible bounds to fit the remaining display", () =>
{
    var primary = new Rectangle(0, 0, 1920, 1040);
    var oversized = WindowPlacementGeometry.Fit(new Rectangle(-700, -70, 3000, 1700),
        new Size(1080, 740), [primary], primary);
    Assert(oversized == primary, "Recover the window and its inaccessible title bar.");
    var small = new Rectangle(0, 0, 800, 600);
    var fitted = WindowPlacementGeometry.Fit(new Rectangle(-3000, 0, 600, 450),
        new Size(1080, 740), [small], small);
    Assert(fitted.Location == small.Location && fitted.Width >= 1080 && fitted.Height >= 740,
        "When minimum size exceeds the display, keep the title bar reachable and honor minimum size.");
});
Check("Window placement settings round-trip independent windows and maximized restore bounds", () =>
{
    var directory = Path.Combine(Path.GetTempPath(), "npcodex-layout-" + Guid.NewGuid().ToString("N"));
    try
    {
        var store = new WindowPlacementStore(directory);
        var main = WindowPlacementSettings.From(new Rectangle(-2400, 85, 1450, 960), true);
        var inspector = WindowPlacementSettings.From(new Rectangle(2800, 145, 950, 700), false);
        store.Save("MainWorkspace", main);
        store.Save("DialogueEvidence", inspector);
        var reopened = new WindowPlacementStore(directory);
        Assert(reopened.Load("MainWorkspace") == main &&
            reopened.Load("DialogueEvidence") == inspector, "Each window retains its own saved placement.");
        var changed = inspector with { Width = 1100 };
        reopened.Save("DialogueEvidence", changed);
        Assert(store.Load("MainWorkspace") == main && store.Load("DialogueEvidence") == changed,
            "Resizing one window updates its settings without overwriting another.");
    }
    finally { if (Directory.Exists(directory)) Directory.Delete(directory, true); }
});
Check("Invalid or inaccessible window placement settings fall back to defaults", () =>
{
    var directory = Path.Combine(Path.GetTempPath(), "npcodex-layout-" + Guid.NewGuid().ToString("N"));
    try
    {
        var store = new WindowPlacementStore(directory);
        Assert(store.Load("Missing") is null, "No settings must use the original default placement.");
        Directory.CreateDirectory(directory);
        File.WriteAllText(Path.Combine(directory, "Bad.json"), "{broken");
        File.WriteAllText(Path.Combine(directory, "Invalid.json"),
            """{"X":0,"Y":0,"Width":-1,"Height":200,"Maximized":true}""");
        Assert(store.Load("Bad") is null && store.Load("Invalid") is null,
            "Bad settings must not prevent launch.");
        var blocked = Path.Combine(directory, "NotADirectory");
        File.WriteAllText(blocked, "file in place of directory");
        new WindowPlacementStore(blocked).Save("MainWorkspace",
            WindowPlacementSettings.From(new Rectangle(10, 10, 500, 400), false));
    }
    finally { if (Directory.Exists(directory)) Directory.Delete(directory, true); }
});

Console.WriteLine($"{passed} passed; {failed} failed.");
if(failed>0) Environment.ExitCode=1;


// Test transport: model calls are deterministic; no database or Ollama needed.
sealed class ScriptedChatModel(params object[] results) : IChatModel
{
    private readonly Queue<object> _results = new(results);
    public string ModelName => "regression-fixture";
    public int Calls { get; private set; }

    public Task<string> GenerateAsync(string systemPrompt, string userMessage,
        CancellationToken cancellationToken = default,
        IReadOnlyList<ConversationTurn>? approvedHistory = null)
    {
        cancellationToken.ThrowIfCancellationRequested();
        Calls++;
        if (_results.Count == 0)
            throw new InvalidOperationException("Unexpected extra model call.");
        return _results.Dequeue() switch
        {
            string text => Task.FromResult(text),
            Exception exception => Task.FromException<string>(exception),
            Func<string> callback => Task.FromResult(callback()),
            _ => throw new InvalidOperationException("Invalid fixture value.")
        };
    }
}
