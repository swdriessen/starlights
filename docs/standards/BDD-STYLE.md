# BDD writing standard

## Contents

- [Scope](#scope)
- [Discovery lifecycle](#discovery-lifecycle)
- [Language](#language)
- [Feature description](#feature-description)
- [Rule statements](#rule-statements)
  - [Rewording during formulation](#rewording-during-formulation)
- [Examples and steps](#examples-and-steps)
- [Preconditions and Background](#preconditions-and-background)
- [Scenario names](#scenario-names)
- [Tags](#tags)
- [Worked example](#worked-example)

## Scope

These requirements apply to new and changed discovery notes (`discovery.md`)
and Gherkin feature files. Existing deviations are migration work, not
precedent. Discovery captures each rule's meaning and should approximate this
form; formulation turns it into the final, readable wording and checks the
result against this standard. For the status of approved feature files as
acceptance sources, see the [testing standard](TESTING.md#scope-and-test-levels).

## Discovery lifecycle

Discovery notes are temporary working artifacts. A feature file is finalized
after the requester confirms its traceability report. From then on, the
feature file in `src/tests/acceptance/Integration.Acceptance.Tests/Features/<Area>/`
is the source of truth for its behavior. Finalization runs in this order:

1. Move the feature file into the acceptance `Features/<Area>/` folder.
   Convert the lowercase kebab-case `Area` tag to a PascalCase folder name;
   for example, `@ability-scores` uses `AbilityScores`.
2. Carry over what the feature file does not hold:
   - Each open question must be resolved, or moved to an issue or to the
     owning specification.
   - New or changed terms must be in [GLOSSARY.md](../../GLOSSARY.md).
   - Out-of-scope decisions must be in the
     [feature description](#feature-description).
3. Delete the `discovery/<feature-slug>/` folder.
4. Remove the `@R<n>-E<m>` example-ID tags from the feature file. They trace
   scenarios to discovery rows, so they must stay until the discovery folder
   is deleted.

To change the behavior later, start `/bdd-discover` from the feature file. Its
story, description sections, `Background`, `Rule:` titles and scenarios seed
the new discovery, which numbers rules and examples afresh.

## Language

- Use terms from [GLOSSARY.md](../../GLOSSARY.md) and the discovery `Terms`
  table, including their capitalization. Use one term per concept.
- Write in the third person with a named actor from the story ("the user",
  "the Owner"). Use the same actor name throughout a feature.
- Write declaratively: describe business state and actions. Use UI wording
  only when the interface itself is the subject of the rule.
- Write rules and steps in the present tense.
- Introduce a subject once in full ("a new D&D 5e5 Character"), then refer to
  it in short form ("the Character").
- Use a possessive only to distinguish owners or roles ("the Owner's Character"
  versus "another user's Character"). Otherwise, name the subject directly.

## Feature description

The feature description is the free text between the `Feature:` line and the
`Background`. It starts with the story from discovery, unchanged, followed by
these optional sections in this order:

| Section | Content |
| --- | --- |
| `Out of scope:` | A short list of the discovery's out-of-scope items, one line each. |

- Include a section only when discovery has content for it.
- Write a section as its name on one line, followed by `- ` list items,
  indented like the story and separated from it by a blank line.
- The description is documentation only: it holds no rules, steps or examples.

## Rule statements

A **policy** is one business decision that the business could change without
changing any other decision. Each rule states exactly one policy, and its
examples illustrate only that policy.

Two parts of a statement are separate policies if one could change while the
other stays the same. Different situations that show the same decision are
examples of one policy, not separate policies.

| Statement | Policies | Result |
| --- | --- | --- |
| Switching methods requires a confirmation message and replaces the current scores. | Two: confirmation can be dropped while scores are still replaced. | Two rules. |
| A Character keeps changed Ability Base Scores after the user returns to it or it is recalculated. | One: later changes persist. Returning and recalculating are two situations. | One rule with an example for each situation. |
| Each standard-array value is used exactly once; the standard-array interface does not allow entering values. | Two: typed values could be allowed while each value is still used once. | Two rules. |

A rule statement is one policy in one sentence, written for the
reader. In a feature file it must use one of these patterns; in discovery it
should approximate them:

| Kind | Pattern | Example |
| --- | --- | --- |
| Actor action | `<Actor> can\|cannot <action> <subject> [<condition>]` | A user can swap any two Ability Base Scores while standard array is selected. |
| Automatic behavior | `<Subject> <has\|keeps\|uses\|becomes> <state> [<condition>]` | A new D&D 5e5 Character uses standard array as its generation method. |

- Name an actor only for an actor action. For automatic behavior, the subject
  starts the sentence; the rule names no "system" actor.
- State the policy positively: what is kept, allowed or produced.
- Attach conditions with `while`, `after`, `if` or `unless`. `When` is
  reserved for Gherkin steps.
- Keep every condition from the agreed policy. A shorter rule must not drop a
  qualifier.

| Instead of | Write |
| --- | --- |
| Returning to or recalculating a Character does not restore creation-time assignments over later changes. | A Character keeps changed Ability Base Scores after the user returns to it or it is recalculated. |
| When standard array is selected, the user can swap the scores of their Character's Abilities. | A user can swap any two Ability Base Scores while standard array is selected. |

### Rewording during formulation

Formulation may reword a discovery rule so it reads better. The rewording
must preserve the rule's core:

- the same policy (what is allowed, kept or produced),
- the same actor or subject,
- every condition and qualifier.

A rewording that would change any of these is a change of meaning: it goes
back to discovery. Formulation reports each reworded rule beside its discovery
wording so the requester can confirm it.

## Examples and steps

Discovery examples are written in step form, so formulation maps them to steps
directly. Formulation may smooth step wording under the same constraint as
rules: values, state, action and outcome stay unchanged.

| Step | Pattern | Example |
| --- | --- | --- |
| Given | `<subject> <has\|is\|uses> <state>` | Given Strength has an Ability Base Score of 15 |
| When (actor) | `<actor> <action> <subject>` | When the user swaps Strength and Dexterity |
| When (automatic) | `<subject> is <event>` | When the Character is recalculated |
| Then | `<subject> <has\|is\|uses> <observable state>` | Then Strength has an Ability Base Score of 14 |

- Given describes state only. When is exactly one action or event. Then is an
  observable outcome.
- Phrase Then steps like Given steps for the same concept, so one step
  definition serves both.
- Use identical wording for the same concept in every scenario.
- Use concrete values from the agreed example. Include only the details that
  affect the outcome.
- A scenario should have three to six steps. Use `And` or `But` only to extend
  the preceding step kind.

## Preconditions and Background

A **precondition** is context that every example in a feature, or in one rule,
depends on but that no example varies: who is authenticated and which Rulesets
or content exist. Discovery records each precondition
explicitly, or records that there are none, so that it is never assumed
silently.

- Each confirmed precondition becomes one step in the `Background`, in the
  order recorded. A precondition that applies to only one rule goes in that
  rule's `Background`.
- Examples and their scenarios leave preconditions out of their Given steps.
- Context that some examples vary is not a precondition. For example, if an
  unauthenticated user is rejected, authentication is a rule with its own
  examples.
- Write preconditions as Given state steps, using this wording:

| Precondition | Step |
| --- | --- |
| Authentication | `Given the user is authenticated` |
| Existing Ruleset or content | `And the "SRD 5.2.1 catalog" Ruleset exists` |

Use the story's actor in the authentication step.

## Scenario names

A scenario name states the outcome of its example:
`<subject> <outcome> [<distinguishing condition>]`.

- The rule title states the policy; the scenario name states what happens in
  this example. Use distinct names for sibling scenarios.
- Use behavior-based names ("Recalculating a Character keeps swapped Ability
  Base Scores") instead of placeholders such as "Test 1" or "Happy path".

## Tags

Formulation adds only the tags in this table. Each tag comes from data that
already exists in discovery or in the feature file.

| Tag | Level | Source | Rule |
| --- | --- | --- | --- |
| `@R<n>-E<m>` | Scenario | Example ID | Required, exactly one per scenario, while the discovery folder exists. Removed after it is deleted, as described under [discovery lifecycle](#discovery-lifecycle). |
| `@<area>` | Feature | Discovery `Area` line | Required, one lowercase kebab-case tag. Reuse an existing area tag, such as `@ability-scores`, before adding a new one. |
| `@backlog`, `@ignore` | Feature, Rule or Scenario | Existing lifecycle state | Preserve as found. Add or remove only on the requester's instruction, or as `/bdd-implement` allows for scenarios it implements. |
| `@blocked` | Scenario | Implementation outcome | Added with `@ignore` by `/bdd-implement` when a fully bound scenario fails because the application lacks the behavior; removed when the scenario passes. |

The example `Type` (happy, rejected, alternative, boundary) is a discovery
review aid for checking coverage; it is not a feature-file tag.

Write scenario tags in this order: example ID, if present, then lifecycle tags.

## Worked example

This example shows the mapping from discovery to the feature file. It
illustrates style only; it is not an approved requirement.

Discovery (`discovery/character-ability-scores/discovery.md`):

```markdown
**Out of scope:**
- Rules within point buy and dice rolls.

## Preconditions

| # | Precondition | Applies to | Status |
|---|---|---|---|
| P1 | the user is authenticated | all rules | confirmed |
| P2 | the "SRD 5.2.1 catalog" Ruleset exists | all rules | confirmed |

### R6: A user can swap the Ability Base Scores assigned to any two Abilities when standard array is selected.

| # | Type | Given (context) | When (action) | Then (outcome) | Status |
|---|---|---|---|---|---|
| R6-E1 | happy | the Character uses standard array; Strength has an Ability Base Score of 15; Dexterity has an Ability Base Score of 14 | the user swaps Strength and Dexterity | Strength has an Ability Base Score of 14; Dexterity has an Ability Base Score of 15; the other Ability Base Scores are unchanged | confirmed |
```

Feature file (`discovery/character-ability-scores/character-ability-scores.feature`):

```gherkin
@ability-scores
Feature: Starting a Character with ability scores
  As a user
  I want to start a new D&D 5e5 Character with assigned ability scores
  In order to begin building without assigning all six scores first

  Out of scope:
  - Rules within point buy and dice rolls.

  Background:
    Given the user is authenticated
    And the "SRD 5.2.1 catalog" Ruleset exists

  Rule: A user can swap any two Ability Base Scores while standard array is selected.

    @R6-E1
    Scenario: Swapping two Ability Base Scores exchanges their values
      Given the Character uses standard array
      And Strength has an Ability Base Score of 15
      And Dexterity has an Ability Base Score of 14
      When the user swaps Strength and Dexterity
      Then Strength has an Ability Base Score of 14
      And Dexterity has an Ability Base Score of 15
      And the other Ability Base Scores are unchanged
```

- P1 and P2 become the `Background` steps in their recorded order; the scenario
  does not repeat them.
- The discovery's out-of-scope item becomes the `Out of scope:` section of the
  feature description.
- The `Rule:` title rewords the discovery statement for readability: "the
  Ability Base Scores assigned to any two Abilities" becomes "any two Ability
  Base Scores", and the condition moves from `when` to `while`. The actor,
  policy and condition are unchanged.
- Each `;`-separated discovery cell becomes one step; the first uses the
  column's keyword and the rest use `And`.
- `@R6-E1` comes from the example's ID. Its `happy` type stays in discovery.
- The `Then` steps reuse the `Given` wording "has an Ability Base Score of".
