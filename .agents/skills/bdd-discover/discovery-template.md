# Discovery: <Feature name>

Status: in progress | agreed

## Story

- **As a** <actor>
- **I want to** <goal>
- **In order to** <benefit>

**Area:** `@<area>`

**Out of scope:**
<!-- Keep each item to one line; formulation copies this list into the
     feature description's "Out of scope:" section. -->
- <explicitly excluded behavior>

## Preconditions

<!-- Context every example depends on but no example varies: authentication
     and existing Rulesets or content. Write "None (confirmed)" when the user
     confirms there are none. -->

| # | Precondition | Applies to | Status |
|---|---|---|---|
| P1 | the user is authenticated | all rules | confirmed |
| P2 | the "<name>" Ruleset exists | all rules | confirmed |

## Rules and examples

<!-- Rule statements and example cells follow docs/standards/BDD-STYLE.md.
     Separate multiple steps in one cell with ";". Type: happy, rejected,
     alternative or boundary. -->

### R1: <rule statement>

| # | Type | Given (context) | When (action) | Then (outcome) | Status |
|---|---|---|---|---|---|
| R1-E1 | happy | <state with concrete values> | <one action> | <observable result> | confirmed |
| R1-E2 | rejected | ... | ... | ... | confirmed |
| R1-E3 | boundary | ... | ... | ... | proposed |

### R2: <rule statement>

| # | Type | Given (context) | When (action) | Then (outcome) | Status |
|---|---|---|---|---|---|
| R2-E1 | happy | ... | ... | ... | confirmed |

## Open questions

| # | Question | Blocks formulation? | Answer |
|---|---|---|---|
| Q1 | ... | yes | |

## Terms

| Term | Meaning | Avoid |
|---|---|---|
| <term> | <agreed meaning> | <synonyms not to use> |
