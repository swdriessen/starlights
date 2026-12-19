# Discovery: Character ability scores

Status: agreed

## Story

- **As a** user
- **I want to** start a new D&D 5e5 Character with assigned ability scores
- **In order to** begin building without assigning all six scores first

The first story covers a new Character's default ability-score generation
method and initial scores for D&D 5e5 (SRD 5.2.1).

**Out of scope:** Detailed discovery of switching generation methods, other
generation methods and modifiers, and fallback for a missing Ability Base Score.
The requester also wants this story to cover swapping scores; its exact behavior
is being clarified.

## Rules and examples

### R1: A new D&D 5e5 Character starts with standard array selected as its ability-score generation method.

| # | Type | Given (context) | When (action) | Then (outcome) | Status |
|---|---|---|---|---|---|
| R1-E1 | happy | A new D&D 5e5 Character | The Character is created | Standard array is selected. | confirmed |

The contrast is an existing Character with a later method choice: see R4.
There is no numeric boundary for this creation default.

### R2: Creation assigns standard-array Ability Base Scores in the agreed Ability order.

| # | Type | Given (context) | When (action) | Then (outcome) | Status |
|---|---|---|---|---|---|
| R2-E1 | happy | A new D&D 5e5 Character uses standard array | The Character is created | Base scores are Strength 15, Dexterity 14, Constitution 13, Intelligence 12, Wisdom 10 and Charisma 8. | confirmed |

The contrast is an existing Character with changed assignments: see R3. There
is no numeric boundary for these fixed creation assignments.

### R3: Returning to or recalculating a Character does not restore creation-time assignments over later changes.

| # | Type | Given (context) | When (action) | Then (outcome) | Status |
|---|---|---|---|---|---|
| R3-E1 | happy | Strength 15 and Dexterity 14 have been swapped | The user returns to the Character after leaving it | Strength remains 14 and Dexterity remains 15. | confirmed |
| R3-E2 | alternative | Strength 15 and Dexterity 14 have been swapped | The Character is recalculated | Strength remains 14 and Dexterity remains 15. | confirmed |

This preservation rule does not reject a score and has no numeric boundary.

### R4: Returning to or recalculating a Character does not restore the default generation method over a later change.

| # | Type | Given (context) | When (action) | Then (outcome) | Status |
|---|---|---|---|---|---|
| R4-E1 | happy | A Character has changed from standard array to point buy | The user returns to the Character after leaving it | Point buy remains selected. | confirmed |
| R4-E2 | alternative | A Character has changed from standard array to point buy | The Character is recalculated | Point buy remains selected. | confirmed |

This preservation rule does not reject a method and has no numeric boundary.

The user also said switching methods requires a confirmation message and
replaces the current scores, but the user can switch again later. Whether
earlier scores can be recovered belongs to the switching story.

### R5: The assigned starting scores are Ability Base Scores, not fixed final scores.

| # | Type | Given (context) | When (action) | Then (outcome) | Status |
|---|---|---|---|---|---|
| R5-E1 | happy | Strength has a base score of 15 and no other applicable effects or limits | An applicable +2 increase is applied | The base score remains 15 and the final score is 17. | confirmed |
| R5-E2 | alternative | Strength has a base score of 15 and an applicable +2 increase, with no other effects or limits | The increase is removed | The base score remains 15 and the final score returns to 15. | confirmed |

Increases do not change the base score; the user can explicitly change or
reassign it. Score limits are a separate topic; this distinction has no numeric
boundary of its own.

### R6: A user can swap the Ability Base Scores assigned to any two Abilities when standard array is selected.

| # | Type | Given (context) | When (action) | Then (outcome) | Status |
|---|---|---|---|---|---|
| R6-E1 | happy | Strength has base score 15 and Dexterity has base score 14 | The user swaps the two scores | Strength has 14 and Dexterity has 15; the remaining Ability Base Scores are unchanged. | confirmed |

### R7: Standard-array assignments use each of its six values exactly once.

| # | Type | Given (context) | When (action) | Then (outcome) | Status |
|---|---|---|---|---|---|
| R7-E1 | happy | A new D&D 5e5 Character | The user creates the Character | The assigned scores 15, 14, 13, 12, 10 and 8 satisfy the standard-array value constraint. | confirmed |
| R7-E2 | alternative | Strength is assigned 15 and Dexterity 14 | The user swaps the two scores | Dexterity has 15 and Strength has 14, so 15 is still assigned only once. | confirmed |

This is a fixed set of values, not a continuous numeric range.

### R8: The standard-array interface does not allow users to enter score values.

| # | Type | Given (context) | When (action) | Then (outcome) | Status |
|---|---|---|---|---|---|
| R8-E1 | alternative | Standard array is selected | The user views the score controls | The controls do not allow entering a score such as 16 or a second 15. | confirmed |

The existing [feature file](../../src/tests/acceptance/Integration.Acceptance.Tests/Features/character-ability-scores.feature)
is discussion input, not an accepted source: the requester indicated that not
everything in it is correct.

Existing requirements and examples in [ability-score generation](../../docs/specifications/BEHAVIOR.md#choose-an-ability-score-generation-method)
and [numeric composition and abilities](../../docs/specifications/CONTENT-AND-COMPUTATION.md#numeric-composition-and-abilities)
agree with the creation defaults discovered here. Whether method switching
retains earlier application rolls remains for the switching story.

The local [SRD 5.2.1](../../assets/rulesets/DND5E5/SRD_CC_v5.2.1.pdf),
physical PDF page 21, specifies the six standard-array values. The default
method and assignment order above are product decisions, not claims that the SRD
requires them. The current assistant execution verified the page firsthand by
extracting text with the locally cached iTextSharp PDF reader.

## Open questions

| # | Question | Blocks formulation? | Answer |
|---|---|---|---|
| Q1 | Which small story should this discovery cover first? | no | New Character's default method and initial scores. |
| Q2 | What are the actor, goal, benefit and exclusions for that story? | no | A user starts a new D&D 5e5 Character with assigned scores to begin building without assigning all six first; see exclusions above. |
| Q3 | Which existing requirements or examples, if any, need to change? | no | The existing creation defaults match this story. Switching recovery requires separate reconciliation. |
| Q4 | Which Ruleset or Rulesets does this story cover? | no | D&D 5e5 (SRD 5.2.1); other Rulesets may differ. |
| Q5 | Which Ruleset-specific claims can be verified against the local SRD? | no | The standard-array values are verified on physical PDF page 21; default method and assignment order are product decisions. |
| Q6 | Which generation method, if any, is selected for a new Character? | no | Standard array. |
| Q7 | What initial Ability Base Scores, if any, are assigned at creation? | no | Strength 15, Dexterity 14, Constitution 13, Intelligence 12, Wisdom 10 and Charisma 8. |
| Q8 | Do returning to a Character or recalculation restore creation-time assignments over changes? | no | No; later changes are retained. Other actions remain to be discussed. |
| Q9 | Is a missing Ability Base Score's fallback part of this story or a separate story? | no | A separate story. |
| Q10 | Does returning to a Character or recalculating it preserve a later change of generation method? | no | Yes. Switching requires a confirmation message and is a permanent change. |
| Q11 | What does "permanent" mean when switching methods? | no | Switching replaces the current scores, but the user can switch methods again. Recovery of earlier scores belongs to a later story. |
| Q12 | Are the creation-time scores inputs before later increases, rather than fixed final scores? | no | Yes; the assigned numbers are base scores, not final scores. |
| Q13 | Which term should this discovery use for the base score? | no | Ability Base Score; the glossary has been updated. |
| Q14 | Can a user change or reassign a base score, or is it immutable after creation? | no | A user can change or reassign it; increases do not change it. |
| Q15 | Are there other creation-time default-score rules in this story? | no | No; other options apply after creation. |
| Q16 | Are previous application-roll results recoverable after switching away and back? | no | Deferred to the switching story; existing examples describe retention. |
| Q17 | What swapping behavior is allowed, and what happens to the assigned scores? | no | With standard array selected, the user can swap two Abilities' scores; the other scores remain unchanged. |
| Q18 | Can a standard-array score be assigned more than once or replaced with a value outside the array? | no | No; each array value is used once. |
| Q19 | Should creation defaults and standard-array assignment be separate discovery stories? | no | Keep them together; the feature-file organization can be decided during formulation. |
| Q20 | What happens when the user attempts an invalid standard-array assignment? | no | The standard-array interface does not allow entering values; another method may offer different options. |
| Q21 | Does a rejection explain the problem and suggest choosing another method? | no | No; the standard-array interface does not allow entering values. |

## Terms

Use Ability, Ability Base Score, Effective Ability Score and Choice as defined
in the [glossary](../../GLOSSARY.md). Existing specifications call Ability Base
Score an Ability Score Input.
