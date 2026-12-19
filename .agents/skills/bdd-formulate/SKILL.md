---
name: bdd-formulate
description: Turn an agreed discovery.md example map into a consistent, domain-focused Gherkin feature file with Rules and Scenarios, then review it for consistency.
argument-hint: <path to discovery.md or existing .feature file to review>
disable-model-invocation: true
---

# BDD formulation

Turn an agreed `discovery.md` into `discovery/<feature-slug>/<feature-slug>.feature`.
If you get an existing `.feature` file instead, run only the consistency review.

Every rule statement, step, scenario name and tag follows the
[BDD writing standard](../../../docs/standards/BDD-STYLE.md). Read it first;
its worked example shows the mapping from discovery to feature file.

## Before writing

- Read the discovery file, the standard and any `GLOSSARY.md`.
- If blocking questions are open, a rule has no confirmed example, or the
  `Preconditions` section is missing or unconfirmed, stop and list what is
  missing. Do not invent rules, values, preconditions or motivations to fill
  gaps. Missing meaning goes back to `/bdd-discover`.
- If a rule's meaning is ambiguous, or readable wording would require changing
  its policy, actor, subject or conditions, stop and ask. Changes of meaning go
  back to `/bdd-discover`; rewording for readability is formulation's job.

## Structure

```gherkin
@<area>
Feature: <business capability>
  As a <actor>
  I want to <goal>
  In order to <benefit>

  Background:
    Given <P1 precondition>
    And <P2 precondition>

  Rule: <R1 rule statement, reworded for readability>

    @R1-E1
    Scenario: <subject> <outcome>
      Given <relevant starting state>
      When <one business action>
      Then <observable outcome>
```

- One `Feature` per story. The description is the story from discovery, kept as is.
- One `Rule:` per discovery rule. Reword it so it reads well and matches the
  standard's patterns, preserving its core as described under
  [rewording during formulation](../../../docs/standards/BDD-STYLE.md#rewording-during-formulation).
- One scenario per confirmed example, placed under the rule it illustrates.
  Each `;`-separated part of an example cell becomes one step.
- Put each confirmed precondition in the `Background` as described under
  [preconditions](../../../docs/standards/BDD-STYLE.md#preconditions-and-background).
  Add other context to a `Background` only when it applies to every scenario
  in that rule or feature.
- Use a `Scenario Outline` only when the behavior is identical and only the values
  differ. Otherwise write separate scenarios.

## Consistency review

After writing, or when given an existing feature file, check and fix:

- [ ] Each `Rule:` title preserves its discovery rule's policy, actor or
      subject, and every condition.
- [ ] Each rule statement and step matches a pattern in the standard.
- [ ] Each scenario has exactly one example-ID tag that matches its discovery
      row; no tags outside the standard's tag table were added.
- [ ] Each confirmed precondition appears exactly once, as a `Background`
      step, and no scenario repeats it.
- [ ] Every domain term matches discovery or `GLOSSARY.md`. No synonyms.
- [ ] The same concept uses identical step wording everywhere (reusable steps).
- [ ] Each scenario has exactly one When.
- [ ] No implementation detail has leaked into the steps.
- [ ] Scenarios are independent and don't rely on the order they run in.

## Verify traceability

Compare the two files by their text rather than from memory: extract the rule
IDs, rule statements and confirmed example IDs from `discovery.md`, and the
`Rule:` titles and `@R<n>-E<m>` tags from the feature file. Report two tables.

One row per reworded rule, so the user can confirm the meaning is unchanged:

| Rule | Discovery wording | Feature wording |
|---|---|---|
| R1 | <statement in discovery.md> | <Rule: title> |

One row per confirmed example:

| Example | Type | Scenario |
|---|---|---|
| R1-E1 | happy | <scenario name> |

Done when every confirmed example has exactly one scenario, every scenario maps
to a confirmed example, and every reworded rule is listed. Report what you
changed and any rule or example you could not express without new information.
