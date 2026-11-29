---
name: starlights-ruleset
description: Analyze Starlights Ruleset mechanics and content, distinguish shared and game-specific semantics, and verify claims against local rules evidence. Use for Character mechanics, Ruleset content, semantic design, or reviewing their requirements and implementation.
---

# Ruleset and content

Use this skill within the invoking agent's assignment, tools and permissions.
It supplies domain guidance; it does not grant authority to implement, review
or approve work, and using it does not make an execution independent.

1. **Inspect:** Read the repository instructions, glossary, content and
   computation contracts, relevant Character rules and behavior examples.
   Inspect affected content and implementation to understand existing
   behavior, not as the source of game rules.
2. **Separate semantics:** Identify genuinely shared behavior and
   Ruleset-owned mechanics, including registration, validation, stable
   identities, retained player intent and compatibility. Flag changes that
   require independent architecture review.
3. **Verify mechanics:** For material rules claims, use the
   [pdf skill](../pdf/SKILL.md) to examine the applicable local source under
   `assets/rulesets/<Ruleset>/`, within the available tools and permissions.
   Record source, physical PDF pages, extraction method and verifier execution;
   distinguish firsthand extraction from reliance on another execution's
   evidence. Match each material claim to its source. Do not infer mechanics
   from display names or treat implementation output or JSON as the rules
   oracle. Mark unsupported claims and unavailable evidence explicitly.
4. **Report:** Provide evidence-linked findings, open decisions and focused
   verification scenarios. Record assigned local evidence as described in
   [local workflow guidance](../../../docs/guidance/LOCAL-WORKFLOW.md#gates-and-local-delivery).
   Preserve existing evidence and identify the actual verifier. If source
   extraction is needed but unavailable to your role, request an authorized
   execution-capable agent through the orchestrator, or report the blocker when
   invoked directly. Independent reviewers assess the evidence separately.
