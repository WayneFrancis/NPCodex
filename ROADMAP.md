# Development roadmap

NPCodex is a local-first RPG DM application. NPCodex determines which knowledge is eligible; the language model expresses the NPC's response. The DM controls what becomes canon. Preserve existing campaigns and maintain regression coverage.

| Phase | Goal | Proposed scope |
| --- | --- | --- |
| 12A | Dialogue reliability | Draft scene snapshot, cancellation, grounded name check, testable bounded generation, regression baseline. |
| 12B | Architecture and diagnostics | Separate context collection, retrieval and prompt assembly; model/embedding boundary; evidence trace; integration tests for migrations, approvals, privacy and corrections. |
| 13 | Long-term recall | Retrieve eligible statement history across sessions by speaker/hearer and fictional time; combine lexical and semantic search; reliable embedding processing. |
| 14 | Structured knowledge | World facts vs character claims, acquisition/effective dates, provenance, supersession, knowledge inspector. Existing free-text memories remain. |
| 15 | Dialogue reasoning | Structured candidate claims, validation against evidence, reusable occupations/services/referrals, model evaluation. |
| 16 | Social simulation | DM-controlled knowledge propagation and correction, independent trust/respect/affection, goals and commitments. |
| 17 | Living world | Schedules, background scenes, controlled world events, optional voice and reference document workflows. |

Each phase is incremental, with an explicit acceptance checklist. No new schema or larger architectural changes should be applied to an existing campaign without migration tests and a backup/rollback plan. Do not merge development branches into main without Wayne's approval.
