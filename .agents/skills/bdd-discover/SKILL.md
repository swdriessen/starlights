---
name: bdd-discover
description: Grill the user about a feature's requirements and record the outcome as an example map (story, rules, examples, questions). Produces discovery notes, never Gherkin.
argument-hint: <feature name, requirement source or existing .feature file>
disable-model-invocation: true
---

# BDD discovery

Run a discovery conversation for one small story and record the result in
`discovery/<feature-slug>/discovery.md` using [the template](./discovery-template.md).
This phase produces discovery notes only. Do not write Gherkin or code.
Discovery notes are temporary; see
[discovery lifecycle](../../../docs/standards/BDD-STYLE.md#discovery-lifecycle).

## Starting from a feature file

To change existing behavior, start from its feature file in the acceptance
test project. Seed `discovery.md` from it before asking questions:

- the story and `Out of scope:` section from the feature description,
- each `Background` step as a confirmed precondition,
- each `Rule:` as R1, R2, ... in file order, and each scenario as a confirmed
  example R<n>-E1, R<n>-E2, ... under its rule, with its steps joined by `;`.

Then discover only the change. New rules and examples continue this numbering.

## Interview style

If the `grilling` skill is available, follow its interview style. Otherwise:

- Ask one question at a time and wait for the answer.
- Offer your recommended answer or concrete options with each question.
- Challenge vague words ("valid", "quickly", "some") until they have concrete meaning.
- Don't accept the first answer as complete. Ask "what else?" and "what if not?".

## What to discover

1. **Story**: the actor, what they want (goal) and why (benefit), and its
   domain area. Record what is explicitly out of scope.
2. **Preconditions**: the context every example depends on but no example
   varies. Ask about each of these explicitly, even when it seems obvious:
   - Must the actor be authenticated, and as whom?
   - Which Rulesets or content must exist?

   Record each confirmed precondition with an ID (P1, P2, ...), or record
   "None (confirmed)". See
   [preconditions](../../../docs/standards/BDD-STYLE.md#preconditions-and-background).
3. **Rules**: the business policies that govern the story, one
   [policy](../../../docs/standards/BDD-STYLE.md#rule-statements) per rule,
   each with a stable ID (R1, R2, ...). Capture the meaning precisely; the
   wording only needs to be clear, because formulation polishes it.
4. **Examples per rule**: concrete values, relevant starting state, one action,
   observable outcome, written in step form. Leave preconditions out of the
   examples. For every rule aim for:
   - a happy example,
   - a contrasting rejected or alternative example,
   - the exact boundary where behavior changes (or why there is none).
5. **Questions**: anything unresolved. Mark whether it blocks formulation.
6. **Terms**: domain words and their agreed meaning. Flag synonyms and pick one.

## Working rules

- Write rule statements, examples and terms close to the form of the
  [BDD writing standard](../../../docs/standards/BDD-STYLE.md). Confirm each
  rule's meaning (policy, actor or subject, conditions) with the user and move
  on; settling the exact wording is formulation's job.
- Use the user's domain language. Never invent rules, values or motivations.
  If you propose an example, mark it as proposed until the user confirms it.
- Keep the story small. If it grows past ~6 rules, propose splitting it and let
  the user decide.
- Update `discovery.md` as answers come in, so the user can see progress.
- If a `GLOSSARY.md` exists, reuse its terms and propose additions.

## Done when

Every in-scope rule has confirmed examples (happy, rejected, boundary where
relevant), preconditions are confirmed or confirmed as none, no blocking
questions remain, and the user has read `discovery.md`
and agreed with it. Then suggest running `/bdd-formulate` with the discovery file.
