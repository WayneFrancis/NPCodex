# NPCodex development status

## Current phase

**Phase 12A — Dialogue reliability and knowledge boundaries (21 December 2026)**

- Stable baseline: `main` at `4f1592a851c7a4cb68f4bd8839d1b40aeeb888dd`.
- Development branch: `feature/phase-12-dialogue-reliability`. Do not merge into main until Wayne approves the stage.
- No new SQL migration. Existing databases through migration 0009 remain compatible.
- No new external dependencies. PostgreSQL, pgvector, WinForms, .NET 10 and local Ollama are retained.

### Implemented in this stage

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

Source/diff reviewed; the development environment does not have the .NET SDK, PostgreSQL or Ollama available. Use GitHub Actions for the Windows build and deterministic tests. See the feature branch/PR checks for the exact commit result. Live desktop and database acceptance is pending.

### Wayne's Phase 12A acceptance checklist

Use an existing campaign with a backup or a disposable test campaign. No migration required.

- [ ] Start the Desktop application; load an existing campaign, roster and conversation.
- [ ] Generate three different, editable reply alternatives. Inspect the relationship status and retrieved memory list.
- [ ] On a later fictional day generate a response, then rewind the day or change the time. The original draft remains visible but cannot be approved as an AI candidate and cannot generate an automatic memory draft. Regenerate and approve at the selected date.
- [ ] Change private/whispered mode or add/remove a witness after generation. Stale AI approval is rejected; regeneration or an explicitly reviewed manual response works.
- [ ] Save/edit a memory or correct an earlier exchange's time after generation. Previously generated candidates cannot be approved without regeneration.
- [ ] Generate and cancel while Ollama is working. Input remains, candidates are cleared, no interaction is saved, and a subsequent generation succeeds.
- [ ] Re-run the Mira/Rowan/Millard/Red referral scenario. The model should use the established scout arrangement without inventing Kael or unsupported regional expertise; a guarded response may withhold the name.
- [ ] Try a different service (e.g. arranging ship repairs). Uncertain replies should not insert scouts or swamps solely because a fallback was used.
- [ ] Approve a normal generated response and then a manually written PC or NPC reply. Verify statement history, witnesses and optional memories are still saved as before.
- [ ] In a disposable campaign, when Ollama is unavailable after an approval, confirm embedding failure does not lose the committed interaction or leave identical input ready for a second approval.

### Boundaries and remaining work

- Grounding remains heuristic, not semantic entailment or guaranteed prevention of hallucinations. The presence of a known name does not verify the role, claim, availability or expertise attached to it.
- Current listener-derived allegations are not affirmative contact evidence; NPC recollections and prior speech may still be incorrect. A DM must review every draft, particularly a prepared lie.
- The scene snapshot and UI invalidation are not a transactional database-wide knowledge revision; concurrent external edits to memories/profile information are not all detected. Full concurrency and knowledge history will be separate changes.
- The audience is captured for approval consistency; the generator does not yet reason about every witness's trust or permission.
- Existing manual memory text and manual dialogue remain DM-managed; imported data and past conversations are unchanged.
- The current prompt/retrieval structure, lexical role rules and fixed embedding model remain. Do not introduce a new provider, schema, or autonomous action system in this stage.

### Next stage

Complete the Windows build/regression checks and Wayne's acceptance. Then Phase 12B: separate evidence retrieval/context assembly from prompt construction, improve diagnostics, and add deterministic database integration coverage. See [ROADMAP.md](ROADMAP.md).
