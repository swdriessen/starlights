---
name: bdd-discover
description: Grill the user about a feature's requirements and record the outcome as an example map (story, rules, examples, questions). Produces discovery notes, never Gherkin.
argument-hint: <feature name or requirement source>
disable-model-invocation: true
---

# BDD discovery

Run a discovery conversation for one small story and record the result in
`discovery/<feature-slug>/discovery.md` using [the template](./discovery-template.md).
This phase produces discovery notes only. Do not write Gherkin or code.

## Interview style

If the `grilling` skill is available, follow its interview style. Otherwise:

- Ask one question at a time and wait for the answer.
- Offer your recommended answer or concrete options with each question.
- Challenge vague words ("valid", "quickly", "some") until they have concrete meaning.
- Don't accept the first answer as complete. Ask "what else?" and "what if not?".

## What to discover

1. **Story**: the actor, what they want (goal) and why (benefit). Record what
   is explicitly out of scope.
2. **Rules**: the business policies that govern the story. Write each rule as one
   policy statement ("A reservation cannot exceed available stock"). Split
   sentences that mix several policies. Give each rule a stable ID (R1, R2, ...).
3. **Examples per rule**: concrete values, relevant starting state, one action,
   observable outcome. For every rule aim for:
   - a happy example,
   - a contrasting rejected or alternative example,
   - the exact boundary where behavior changes (or why there is none).
4. **Questions**: anything unresolved. Mark whether it blocks formulation.
5. **Terms**: domain words and their agreed meaning. Flag synonyms and pick one.

## Working rules

- Use the user's domain language. Never invent rules, values or motivations.
  If you propose an example, mark it as proposed until the user confirms it.
- Keep the story small. If it grows past ~6 rules, propose splitting it and let
  the user decide.
- Update `discovery.md` as answers come in, so the user can see progress.
- If a `GLOSSARY.md` exists, reuse its terms and propose additions.

## Done when

Every in-scope rule has confirmed examples (happy, rejected, boundary where
relevant), no blocking questions remain, and the user has read `discovery.md`
and agreed with it. Then suggest running `/bdd-formulate` with the discovery file.
