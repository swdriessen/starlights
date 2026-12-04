# Ruleset and Character architecture reset: baseline inventory

**Snapshot:** `5467168608f113632d8ad14031977b11d8f3504b` on `features/agentic-setup`, clean when inspected on 2026-12-04.

This is an initial, evidence-based inventory for the bounded Ruleset/content and Character-advancement refactor. It is not a claim that the listed design is complete, nor permission to delete code or reset data. The accepted target direction is recorded in [ADR 0001](../docs/adr/0001-typed-ruleset-data-and-composable-character-domain.md).

## Keep

| Idea | Evidence and rationale |
| --- | --- |
| Separate common pack identity/format handling from Ruleset-owned interpretation. | The current reference assigns the shared `starlights-content/1` envelope and common identities to Core, then has the owning Ruleset interpret typed declarations: [content-loading reference](../docs/reference/RULESET-CONTENT-LOADING.md#shared-pack-contract) and [DND5E5 interpreter](../src/rulesets/Starlights.RuleSets.DND5E5/Content/ContentPackInterpreter.cs). Keep this boundary provisionally; the concrete schema still needs design. |
| Keep content declarative and mechanics implemented by trusted code. | This is an existing requirement in [content and computation](../docs/specifications/CONTENT-AND-COMPUTATION.md#content-model-and-authoring), not an implementation detail to discard. |
| Preserve stable Character intent separately from recalculable results. | The product specification requires persisted Character-owned facts and Choices, with derived sheet values recalculated from those facts and pinned content: [Character computation](../docs/specifications/SPECIFICATION.md#character-computation). |
| Validate exact Ruleset/content bindings and surface unsupported data. | The loading reference describes exact pack-version lookup and rejection of unsupported declarations; these protect interpretation from silent fallback: [content loading](../docs/reference/RULESET-CONTENT-LOADING.md). |
| Verify asynchronous outcomes by matching event milestones and reading back state. | The existing [integration-testing standard](../docs/standards/INTEGRATION-TESTING.md#event-based-verification) already requires correlation, bounded event waits and state assertions. Retain this direction. |

## Redesign

| Area | Evidence and concern | Direction |
| --- | --- | --- |
| Advancement facts | [`FighterAdvancementFacts`](../src/rulesets/Starlights.RuleSets.DND5E5/Building/FighterAdvancementFacts.cs#L9) stores class entries and choices alongside Hit Point gains and ability increases, and carries several persisted schema versions. Its current ownership and shape are bound to the F05 Fighter slice. | Separate genuinely D&D class-level facts from mechanics or decisions that are genuinely Fighter-specific. The new shape may break current pre-release persistence; preserve domain intent, not accidental schema. |
| Advancement behavior | [`FighterAdvancementLifecycle`](../src/rulesets/Starlights.RuleSets.DND5E5/Building/FighterAdvancementLifecycle.cs#L9) requires the exact F05 pack and Fighter Element; [`CharacterClassLevelContext`](../src/rulesets/Starlights.RuleSets.DND5E5/Building/CharacterClassLevelContext.cs#L20) only accepts one active Fighter. | Identify which operations are driven by class progression data and which need Fighter-specific behavior. Name code for those responsibilities and keep future Ruleset-specific behavior in its owning module. |
| Source organization | The DND5E5 `Building` directory currently groups 52 files. | Reorganize by cohesive capability/vertical slice, keeping ownership and dependency direction clear; avoid a single catch-all folder and folders created only for trivial types. |
| Format portability claims | The current envelope and interpreter separation is a useful starting boundary, but only D&D 5e5 has been selected as the design basis. | Design explicit typed Ruleset declarations. Do not claim cross-system portability until another Ruleset is assessed against the proposed contract. |

## Remove

No implementation has been established as safe to remove in this initial pass. A later keep/redesign/remove decision must identify the behavior, callers, persisted or serialized consumers, and applicable requirements before code is deleted. This inventory does not make the pre-release compatibility reset a reason to discard supported behavior.

## Deferred design work

- Exact JSON fields, discriminators, extension registration and schema-version policy.
- Detailed Character composition-part contracts and persistence mapping.
- Another Ruleset as a portability check.
- Numeric performance targets and baselines.
- Implementation of cross-layer telemetry.
- BDD feature files, which follow the approved design package.

## Agreed test-content direction

Maintain one authoritative current official SRD JSON source and place tailored
behavior-test declarations in a separate DND5E5-owned test/homebrew Content
Pack. A test may compose that pack with SRD content when the scenario requires
the interaction; it must not add synthetic entries to official SRD content.
This is an approved target direction, not a claim that the current test suite
already follows it.

## Independent architecture review: initial revision

- **Verdict:** Approved; no blocking architecture or policy defect found.
- **Reviewer:** `starlights-architect`, independent review of the ADR, inventory
  and proposed normative document changes.
- **Frozen ADR SHA-256 before/after review:**
  `D61DBD45BC2967FBFFDCC97B47628795C148035B9193A6B2D880A3617102C754`
- This review preceded the later decisions to use one current pre-release
  schema and a separate DND5E5 test pack; those clarifications receive a
  separate review below.
- The package is sufficient for architectural and policy direction, not for
  broad implementation. Before a code slice, inspect its callers,
  serialization/persistence behavior and tests, then obtain a slice-specific
  design and verification plan. This inventory alone does not justify removal.

## Independent architecture review: schema and test-pack clarifications

- **Verdict:** Approved; no required changes identified.
- **Reviewer:** `starlights-architect`, independent follow-up review of ADR 0001,
  this inventory and the modified policy documents.
- **Frozen ADR SHA-256 before/after review:**
  `3473A20D309B604BAB7CBE4A68E9D2CB452435651F58C184D894A3927DB4ACB2`
- The review confirmed the single-current-pre-release-schema direction,
  separate official SRD and DND5E5 test-pack ownership, and scoped reset
  boundaries. It identified schema/registration details, persistence mapping,
  slice-specific plans, release compatibility, BDD scenarios and performance
  baselines as deferred work, not blockers.
- No implementation verification was performed or implied.
