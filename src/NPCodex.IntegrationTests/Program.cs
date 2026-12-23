using NPCodex.AI;
using NPCodex.Data;
using Npgsql;

static void Assert(bool check, string description)
{
    if (!check) throw new InvalidOperationException(description);
    Console.WriteLine("PASS " + description);
}

// Requires a fresh disposable database. Never migrate or erase campaign data.
var connectionString = Environment.GetEnvironmentVariable("NPCODEX_TEST_CONNECTION")
    ?? throw new InvalidOperationException("Set NPCODEX_TEST_CONNECTION to an empty disposable test database.");
var builder = new NpgsqlConnectionStringBuilder(connectionString);
if (builder.Database != "npcodex_integration")
    throw new InvalidOperationException("Integration tests require database name npcodex_integration.");
var migrationPath = args.Length == 1 ? args[0] : Path.Combine("database", "migrations");
var migrations = Directory.GetFiles(migrationPath, "*.sql").Order().ToArray();
Assert(migrations.Length >= 9, "Migration files found.");
await using var connection = new NpgsqlConnection(connectionString);
await connection.OpenAsync();

async Task<long> CountAsync(string sql, params object[] parameters)
{
    await using var command = new NpgsqlCommand(sql, connection);
    foreach (var parameter in parameters) command.Parameters.AddWithValue(parameter);
    return (long)(await command.ExecuteScalarAsync() ?? throw new InvalidOperationException("No count."));
}

if (await CountAsync("""
    SELECT count(*) FROM information_schema.tables
    WHERE table_schema NOT IN ('pg_catalog', 'information_schema') AND table_type = 'BASE TABLE'
    """) != 0)
    throw new InvalidOperationException("Refusing to run against a nonempty database.");
foreach (var path in migrations)
{
    await using var command = new NpgsqlCommand(await File.ReadAllTextAsync(path), connection);
    await command.ExecuteNonQueryAsync();
}
Assert(await CountAsync("SELECT count(*) FROM schema_migrations") == migrations.Length,
    "All existing migrations apply to an empty PostgreSQL database.");

await using var db = new NPCodexDatabase(connectionString);
var campaign = await db.CreateCampaignAsync("Integration campaign");
var otherCampaign = await db.CreateCampaignAsync("Isolated campaign");
var npc = await db.CreateCharacterAsync(campaign, "Mira", "npc");
var listener = await db.CreateCharacterAsync(campaign, "Rowan", "pc");
var witness = await db.CreateCharacterAsync(campaign, "Witness", "npc");
var outsider = await db.CreateCharacterAsync(otherCampaign, "Outsider", "npc");

var model = new FixtureEmbeddingModel();
var memories = new NpcMemoryService(db, model);
var now = new WorldMoment(1, new TimeOnly(10, 0));
async Task<long> Memory(long ownerCampaign, long owner, string content, WorldMoment moment,
    bool secret = false, string status = MemoryKnowledgeStatus.Recollection)
{
    var id = await db.SaveNpcMemoryAsync(ownerCampaign, owner, null, content, 3, secret,
        when: moment, knowledgeStatus: status);
    if (!await memories.EmbedMemoryAsync(ownerCampaign, id))
        throw new InvalidOperationException("Fixture memory failed to embed.");
    return id;
}

var publicId = await Memory(campaign, npc, "Public evidence", now);
var secretId = await Memory(campaign, npc, "Private evidence", now, true);
var coverId = await Memory(campaign, npc, "Prepared claim", now, status: MemoryKnowledgeStatus.CoverStory);
var futureId = await Memory(campaign, npc, "Future evidence", new(1, new TimeOnly(11, 0)));
_ = await Memory(campaign, witness, "Other NPC evidence", now);
_ = await Memory(otherCampaign, outsider, "Other campaign evidence", now);
var visible = await memories.SearchAsync(campaign, npc, "evidence", 25,
    includeSecretMemories: false, currentWorldDay: now.Day, currentWorldTime: now.Time);
Assert(visible.Select(m => m.Id).SequenceEqual([publicId]),
    "Vector search excludes other owners/campaigns, secrets, future and unpermitted cover stories.");
var permitted = await memories.SearchAsync(campaign, npc, "evidence", 25,
    includeSecretMemories: false, currentWorldDay: now.Day, currentWorldTime: now.Time,
    includeCoverStories: true);
Assert(permitted.Select(m => m.Id).ToHashSet().SetEquals([publicId, coverId]),
    "Explicit prepared-lie permission includes cover story but not secrets or future memories.");
var chat = new FixtureChatModel();
var dialogue = new NpcDialogueService(db, memories, chat);
var options = await dialogue.GenerateOptionsAsync(campaign, npc, "What evidence do you have?",
    count: 1, playerCharacterId: listener, currentMoment: now);
Assert(options.Options.Count == 1 && options.Evidence?.Requests.Count == 1 &&
    chat.LastPrompt.Contains("Public evidence") && !chat.LastPrompt.Contains("Private evidence") &&
    !chat.LastPrompt.Contains("Future evidence") && !chat.LastPrompt.Contains("Prepared claim"),
    "Real database selection reaches the model seam and produces an auditable draft.");
Assert(await CountAsync("SELECT count(*) FROM interactions WHERE campaign_id = $1", campaign) == 0,
    "Generating a draft does not approve or persist a conversation.");

var publicScene = await db.RecordApprovedSceneAsync(campaign, npc, listener, "Can you help?",
    "Yes.", now, "I offered help.", 3, false, null, [witness], presentCharacters: [witness]);
Assert(publicScene.AllMemoryIds.Count == 2 &&
    await CountAsync("""
        SELECT count(*) FROM statement_hearers h JOIN conversation_statements s
        ON h.campaign_id = s.campaign_id AND h.statement_id = s.statement_id
        WHERE s.campaign_id = $1 AND s.interaction_id = $2 AND h.character_id = $3
        """, campaign, publicScene.InteractionId, witness) == 2,
    "Public approval creates both statements and witness hearing records and memories.");
var whispered = await db.RecordApprovedSceneAsync(campaign, npc, listener, "Speak privately.",
    "I understand.", now, null, 3, false, publicScene.SessionId, [],
    presentCharacters: [witness], isPrivate: true);
Assert(whispered.AllMemoryIds.Count == 0 &&
    await CountAsync("""
        SELECT count(*) FROM statement_hearers h JOIN conversation_statements s
        ON h.campaign_id = s.campaign_id AND h.statement_id = s.statement_id
        WHERE s.campaign_id = $1 AND s.interaction_id = $2 AND h.character_id = $3
        """, campaign, whispered.InteractionId, witness) == 0,
    "Private approval excludes the witness from heard statements.");
try
{
    await db.RecordApprovedSceneAsync(campaign, npc, listener, "Invalid", "Invalid",
        now, null, 3, false, publicScene.SessionId, [], presentCharacters: [outsider]);
    throw new Exception("Cross-campaign participant was accepted.");
}
catch (InvalidOperationException) { }
Assert(await CountAsync("SELECT count(*) FROM interactions WHERE campaign_id = $1", campaign) == 2,
    "Invalid cross-campaign scene leaves no partial interaction.");

var heard = (await db.GetNpcMemoriesAsync(campaign, witness))
    .Single(m => publicScene.AllMemoryIds.Contains(m.Id));
Assert(await memories.EmbedMemoryAsync(campaign, heard.Id), "Original witness memory can be embedded.");
var statement = (await db.GetStatementsToEmbedAsync(campaign, model.ModelName))
    .First(s => s.Content == "Can you help?");
var original = await db.GetConversationMomentAsync(campaign, statement.Id)
    ?? throw new InvalidOperationException("Missing approved statement.");
var corrected = new WorldMoment(-2, new TimeOnly(9, 15));
Assert(await db.CorrectConversationMomentAsync(campaign, original, corrected) == 2,
    "Moment correction updates both matching memories.");
var correctedMemory = (await db.GetNpcMemoriesAsync(campaign, witness)).Single(m => m.Id == heard.Id);
Assert(correctedMemory.WorldDay == -2 && correctedMemory.WorldTime == corrected.Time &&
    correctedMemory.Content.StartsWith("On Day -2 at 09:15") && !correctedMemory.HasEmbedding,
    "Signed day correction updates generated witness text and clears its old vector.");
var turns = await db.GetConversationTurnsAsync(campaign, npc, publicScene.SessionId);
Assert(turns.Count == 2 && turns[0].WorldDay == -2 && turns[0].NpcReply == "Yes." &&
    turns[1].WorldDay == 1, "Approved history preserves dialogue and corrects only the chosen exchange.");
Assert(await CountAsync("SELECT count(*) FROM conversation_time_edits WHERE campaign_id = $1", campaign) == 1,
    "Moment correction creates an audit record.");
// The DM explicitly approved a dialogue without a written responding-NPC memory.
var witnessOnly = await db.RecordApprovedSceneAsync(campaign, npc, listener,
    "Is the gate open?", "Yes.", now, null, 3, false, publicScene.SessionId, [witness],
    presentCharacters: [witness]);
Assert(witnessOnly.ReplyNpcMemoryId is null && witnessOnly.AllMemoryIds.Count == 1 &&
    (await db.GetNpcMemoriesAsync(campaign, witness))
        .Any(m => witnessOnly.AllMemoryIds.Contains(m.Id)),
    "Approval without a written NPC memory still preserves the selected witness memory.");
Console.WriteLine("Database integration checks completed.");

sealed class FixtureEmbeddingModel : IEmbeddingModel
{
    public string ModelName => "integration-fixture";
    private static float[] Vector()
    {
        var vector = new float[768];
        vector[0] = 1;
        return vector;
    }
    public Task<float[]> EmbedDocumentAsync(string content, CancellationToken cancellationToken = default)
        => Task.FromResult(Vector());
    public Task<float[]> EmbedQueryAsync(string question, CancellationToken cancellationToken = default)
        => Task.FromResult(Vector());
}

sealed class FixtureChatModel : IChatModel
{
    public string ModelName => "integration-fixture";
    public string LastPrompt { get; private set; } = "";
    public Task<string> GenerateAsync(string systemPrompt, string userMessage,
        CancellationToken cancellationToken = default, IReadOnlyList<ConversationTurn>? approvedHistory = null)
    {
        LastPrompt = systemPrompt;
        return Task.FromResult("I can offer help.");
    }
}
