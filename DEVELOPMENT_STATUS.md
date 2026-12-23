# NPCodex development status

## Current phase

**Phase 12B — Context assembly and evidence diagnostics (23 December 2026)**

Phase 12A passed its 12 submitted acceptance checks. Phase 12B has 13 of 14 initial manual checks passed; approval requires a targeted retest after the follow-up fix. Window placement persistence is included in the follow-up.

- Stable baseline: `main` at `4f1592a851c7a4cb68f4bd8839d1b40aeeb888dd`.
- Development branch: `feature/phase-12-dialogue-reliability`. Do not merge into main until Wayne approves the stage.
- No new SQL migration. Existing databases through migration 0009 remain compatible.
- No new external dependencies. PostgreSQL, pgvector, WinForms, .NET 10 and local Ollama are retained.

### Implemented in Phase 12B

- `NpcDialogueContextLoader` reads profile, ranked memories, speaker identity, attitude and relationship data; `NpcDialogueContextSelector` chooses context without touching the database or model. `NpcDialoguePromptBuilder` constructs style prompts from that selection. Existing ranking and prompt rules are retained.
- `IEmbeddingModel` supports deterministic fixtures without changing the default Ollama embedding model or 768-dimensional storage.
- The Dialogue tab has a **View evidence** button. Evidence selection shows memory IDs/distances, contact matches and chronological/continuity decisions; Reply requests shows formatted system/user/assistant messages for each candidate and retry. Fallbacks show zero reply requests. Private and excluded content is not printed; database-level exclusions are described, not enumerated.
- Evidence is transient, DM-only and marked stale after draft invalidation. Regeneration, cancellation, input reset or approval clears it. It is not an audit log or a guarantee of which tokens the model actually used. In auto-responder scenes it covers reply generation, not the preceding responder-selection request.
- Added six deterministic regression checks and a disposable PostgreSQL/pgvector integration project covering migrations, retrieval/privacy, generated-vs-approved persistence, witness hearing, cross-campaign invalid-scene rejection and signed-day correction. No Ollama installation is required for automated checks.

### Wayne's initial Phase 12B acceptance — 23 December 2026

**13/14 passed.** Startup, generation, evidence opening/context, memory diagnostics, Red's relevant contact history, unrelated-query scope, private and future evidence exclusion, model-request display, zero-request fallback, stale-draft handling, cancellation/regeneration, and copying diagnostics all passed.

The approval/persistence check failed with “Write the memory or uncheck the memory option.” Approval's previous empty-memory validation stopped the operation before the scene transaction. This does not establish that the persistence itself failed; the combined check must be retested end to end.

Wayne also requested that windows remember their size and position.

### Phase 12B follow-up

- When the responding-NPC memory is checked but blank/whitespace, the existing approval dialog now explicitly offers approval **without that memory**, defaulting to No. No returns to editing without saving; Yes continues only after explicit consent. Authored NPC memories and witness selections retain their existing semantics. Nothing is generated or silently saved as a memory.
- Main workspace, dialogue evidence, full statement, correct exchange moment, create NPC/PC, add location and move character windows now remember placement using independent JSON preferences under `%LOCALAPPDATA%\NPCodex\WindowLayout`. Sizable windows retain normal dimensions and maximized state (where allowed); fixed-size dialogs retain position. Minimized windows do not reopen minimized. Available working areas are checked to recover inaccessible bounds while retaining usable monitor spans, including negative desktop coordinates. Unavailable/corrupt settings fall back to defaults; preferences never modify campaign data. Standard Windows message boxes are unchanged.
- Added nine regression checks covering memory selection and placement geometry/settings, plus one integration check for saving a witness memory when no responding-NPC memory is written. Follow-up CI [run 51213051162](https://github.com/WayneFrancis/NPCodex/actions/runs/51213051162) at `b6c311048c7717f341afdebe6e4e498b38e456ae` passed: Release build 0 warnings and 0 errors; **57 regression checks and 15 PostgreSQL/pgvector integration checks passed**. Manual WinForms placement and approval retest remains pending.

### Implemented in Phase 12A

- `IChatModel` is the transport seam. The Ollama implementation remains the default.
- `NpcReplyGenerator` isolates candidate generation, bounded variation/speaker/grounding repairs and final review checks from database retrieval.
- The contact guard no longer treats the campaign name index as NPC knowledge. Selected NPC-side evidence and aliases support names; a listener's unsupported referral is not evidence. Sentence-opening named contact claims are checked as well.
- Generalized prompt rules and neutral fallback language remove the hardcoded swamp reference. A special conservative fallback for an explicitly stated preferred scout remains for backward compatibility. Distrust, secret relationships and ambiguous/negated preferences do not justify volunteering a name.
- `DialogueDraftContext` binds a generated reply to the campaign, speakers, session, utterance, fictional time, prepared-lie permission, audience/private setting and approved-history snapshot. Editing time or privacy invalidates AI candidates while retaining their text for inspection. Other scene changes, memory saves and historical time corrections also invalidate relevant drafts. Approval refreshes the conversation and checks the snapshot before writing. Explicit manual responses still work.
- Generation can be cancelled from the Dialogue tab. No partial candidates are saved.
- Once approval commits, the input is cleared before embedding and refreshing. A later refresh error explicitly reports the saved interaction rather than leaving it available for accidental re-approval.
- Regression harness expanded from 19 to 42 deterministic checks.

### Validation

Commands (Windows/.NET 10, from repository root):

```powershell
dotnet build NPCodex.slnx --configuration Release
dotnet run --project src/NPCodex.RegressionTests --configuration Release --no-build
```

Verified GitHub Actions Windows build and regression suite at commit `856a786f0af3c966ece6377df218e1baf29f5166`: **42 passed, 0 failed**. [CI run](https://github.com/WayneFrancis/NPCodex/actions/runs/50726630599). The development environment did not independently run .NET, PostgreSQL or Ollama.

### Wayne's Phase 12A acceptance results — 23 December 2026

**12/12 submitted checks passed.** Wayne tested the Phase 12A feature branch and reported:

- [x] NPCodex starts and loads an existing campaign.
- [x] Three editable dialogue alternatives are generated normally.
- [x] Changing the campaign day after generation prevents approval of stale AI drafts.
- [x] Changing the campaign time prevents approval of stale AI drafts.
- [x] Adding or removing a witness, or changing whisper mode, invalidates affected drafts.
- [x] Saving or correcting a memory invalidates existing generated drafts.
- [x] Cancel generation works without saving an interaction.
- [x] Generation works normally after cancellation.
- [x] Mira correctly recalls Red as her preferred scout without inventing another contact.
- [x] Unrelated service enquiries do not introduce references to scouts or swamps.
- [x] Generated and manually written conversations can be approved normally.
- [x] Conversation history, witness records and optional memories remain correctly saved.

The additional post-commit Ollama outage/refresh-failure scenario described in the original detailed checklist was not separately reported as tested. Keep it as an outstanding integration/negative-path test, not a failed acceptance check.

### Acceptance reporting format

For future development stages, present the interactive acceptance checklist with Pass / Fail / Not tested options per item, a multiline **Observations / further comments** field at the end, and a **Submit test results** button that sends the results and comments as a chat message in one action (the G13Reborn workflow). Do not require Wayne to copy and paste the results.

### Boundaries and remaining work

- Grounding remains heuristic, not semantic entailment or guaranteed prevention of hallucinations. The presence of a known name does not verify the role, claim, availability or expertise attached to it.
- Current listener-derived allegations are not affirmative contact evidence; NPC recollections and prior speech may still be incorrect. A DM must review every draft, particularly a prepared lie.
- The scene snapshot and UI invalidation are not a transactional database-wide knowledge revision; concurrent external edits to memories/profile information are not all detected. Full concurrency and knowledge history will be separate changes.
- The audience is captured for approval consistency; the generator does not yet reason about every witness's trust or permission.
- Existing manual memory text and manual dialogue remain DM-managed; imported data and past conversations are unchanged.
- The current retrieval ranking, lexical role rules and default embedding model remain. Do not introduce a new provider, schema, or autonomous action system in this stage.

### Next stage

Phase 12B automated validation: [GitHub Actions run 51082606631](https://github.com/WayneFrancis/NPCodex/actions/runs/51082606631) at commit `9c3587c2101ea98c9d72ecc0a0d6292bf62b9027` completed successfully. Windows Release build: **0 warnings, 0 errors**. Deterministic regressions: **48 passed, 0 failed**. PostgreSQL 17 + pgvector integration: **14 checks passed**, including all nine migrations. The initial real WinForms/Ollama acceptance is 13/14; the follow-up retest remains pending. Run the Windows build and deterministic regression harness above. The database integration harness requires a fresh disposable PostgreSQL 17 + pgvector database named `npcodex_integration`; set `NPCODEX_TEST_CONNECTION` explicitly and run from the repository root:

```powershell
dotnet run --project src/NPCodex.IntegrationTests --configuration Release
```

The harness refuses other database names or databases with existing tables. It applies the repository migrations and leaves its fixture data in the disposable database. Never use an existing campaign database. Automated checks run on the feature-branch pull request; live WinForms/Ollama acceptance remains a separate DM test.

After approval and placement follow-up acceptance, continue with Phase 13 cross-session recall (see [ROADMAP.md](ROADMAP.md)); no merge without approval.
