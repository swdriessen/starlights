---
name: bdd-formulate
description: Turn an agreed discovery.md example map into a consistent, domain-focused Gherkin feature file with Rules and Scenarios, then review it for consistency.
argument-hint: <path to discovery.md or existing .feature file to review>
disable-model-invocation: true
---

# BDD formulation

Turn an agreed `discovery.md` into `discovery/<feature-slug>/<feature-slug>.feature`.
If you get an existing `.feature` file instead, run only the consistency review.

## Before writing

- Read the discovery file and any `GLOSSARY.md`.
- If blocking questions are open, or a rule has no confirmed example, stop and
  list what is missing. Do not invent rules, values or motivations to fill gaps.
  Missing meaning goes back to `/bdd-discover`.

## Structure

```gherkin
Feature: <business capability>
  As a <actor>
  I want to <goal>
  In order to <benefit>

  Rule: <R1 policy statement>

    Scenario: <what happens, in business terms>
      Given <relevant starting state>
      When <one business action>
      Then <observable outcome>
```

- One `Feature` per story. The description is the story from discovery, kept as is.
- One `Rule:` per discovery rule, worded as the policy statement.
- One scenario per confirmed example, placed under the rule it illustrates.
- Use a `Background` only for context that genuinely applies to every scenario
  in that rule or feature.
- Use a `Scenario Outline` only when the behavior is identical and only the values
  differ. Otherwise write separate scenarios.
- Optional: tag scenarios with the example ID (`@R1-E2`) for traceability.

## Style

- **Declarative, not imperative.** Describe what happens, not how. No clicks,
  fields, URLs, HTTP, SQL or UI wording, unless the UI itself is the subject.
- **Given** sets up state, **When** is exactly one action, **Then** is an
  observable outcome. Never put actions in Given or assertions in When.
- Use third person and a named actor or persona consistently ("the customer",
  not a mix of "I", "user" and "customer").
- Use present tense for When and Then. Use state descriptions for Given
  ("Given 5 units are available").
- Use concrete values from the examples. Include only the details that matter
  for the outcome.
- Name scenarios after the behavior and outcome ("Reservation exceeding stock
  is rejected"), never "Test 1" or "Happy path".
- Aim for 3-6 steps per scenario. Use And/But only to extend the same step kind.

## Consistency review

After writing, or when given an existing feature file, check and fix:

- [ ] Every confirmed example appears once. No scenario lacks a rule or example.
- [ ] Every domain term matches discovery or `GLOSSARY.md`. No synonyms.
- [ ] The same concept uses identical step wording everywhere (reusable steps).
- [ ] Each scenario has exactly one When.
- [ ] No implementation detail has leaked into the steps.
- [ ] Rule titles are policies. Scenario titles describe outcomes.
- [ ] Scenarios are independent and don't rely on the order they run in.

Report what you changed and any rule or example you could not express without
new information.
