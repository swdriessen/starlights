# Discovery: Ability scores after switching generation methods

Status: agreed

## Story

- **As a** user
- **I want to** switch a Character's ability-score generation method
- **In order to** build the Character using their preferred generation method.

This discovery records the requester-approved split from
[switching confirmation](../switch-ability-score-generation/discovery.md). It
concerns D&D 5e5 Characters and the standard array, point buy and dice-rolls
methods. Dice rolls combines manual input with application-generated rolls.

**Out of scope:** Confirmation interactions, detailed rules for generating
scores within each method, and rules about unrelated Character Choices such as
class. The requester identified no link between those Choices and switching
ability-score methods.

## Rules and examples

### R2: A switch to a different method replaces the current Ability Base Scores with the destination method's starting scores.

| # | Type | Given (context) | When (action) | Then (outcome) | Status |
|---|---|---|---|---|---|
| R2-E1 | happy | A Character uses standard array | The user switches to point buy | All six Ability Base Scores start at 8. | confirmed |
| R2-E2 | alternative | A Character uses point buy | The user switches to standard array | The initial standard-array assignments apply, including Strength 15 and Dexterity 14. | confirmed |
| R2-E3 | alternative | A Character uses standard array | The user switches to dice rolls | All six Ability Base Scores are unassigned, and no dice are rolled automatically. | confirmed |

### R4: Switching back to standard array or point buy does not restore earlier assignments.

| # | Type | Given (context) | When (action) | Then (outcome) | Status |
|---|---|---|---|---|---|
| R4-E1 | happy | A Character previously assigned standard-array Strength 14 and Dexterity 15, then switched to point buy | The user switches back to standard array | Standard array starts with the initial assignments, including Strength 15 and Dexterity 14. | confirmed |
| R4-E2 | alternative | A Character previously assigned point-buy Strength 12, then switched to standard array | The user switches back to point buy | All six Ability Base Scores start at 8 rather than restoring Strength 12. | confirmed |

### R5: Switching away from dice rolls discards earlier manually entered and application-generated dice results.

| # | Type | Given (context) | When (action) | Then (outcome) | Status |
|---|---|---|---|---|---|
| R5-E1 | happy | A Character uses dice rolls with a manually entered Strength result of 14 | The user switches to point buy | The earlier dice result is discarded. | confirmed |
| R5-E2 | alternative | A Character uses dice rolls with an application-generated Strength result of 14 | The user switches to point buy | The earlier dice result is discarded. | confirmed |
| R5-E3 | alternative | A Character previously had an application-generated Strength result of 14 and now uses point buy | The user switches back to dice rolls | Strength is unassigned; the earlier result of 14 is not restored. | confirmed |

Neither kind of result returns when switching back. This conflicts with the
existing [requirement to retain application-generated dice](../../docs/specifications/BEHAVIOR.md#choose-an-ability-score-generation-method)
when switching away and back; reconcile it through requirements review before
implementation.

### R6: Selecting the active method leaves scores and dice results unchanged.

| # | Type | Given (context) | When (action) | Then (outcome) | Status |
|---|---|---|---|---|---|
| R6-E1 | happy | A Character uses standard array with Strength 14 and Dexterity 15 | The user selects standard array again | The method and all Ability Base Scores remain unchanged. | confirmed |
| R6-E2 | alternative | A Character uses dice rolls with an application-generated Strength result of 14 | The user selects dice rolls again | The method, scores and dice results remain unchanged. | confirmed |

### R7: A failed switch leaves the previous method, scores and dice results unchanged.

| # | Type | Given (context) | When (action) | Then (outcome) | Status |
|---|---|---|---|---|---|
| R7-E1 | rejected | A Character uses dice rolls with an application-generated Strength result of 14 | The user attempts to switch to an unknown generation method | The switch is rejected; the method, scores and dice results remain unchanged. | confirmed |

### R8: Switching preserves separately granted Ability Score increases.

| # | Type | Given (context) | When (action) | Then (outcome) | Status |
|---|---|---|---|---|---|
| R8-E1 | happy | A Character uses standard array with a Strength base score of 15 and a separate +2 increase, with no other effects or limits | The user switches to point buy | The Strength base score becomes 8, the +2 increase remains and the effective Strength score becomes 10. | confirmed |

The [SRD 5.2.1](../../assets/rulesets/DND5E5/SRD_CC_v5.2.1.pdf), physical
PDF page 21, lists point-buy score 8 at zero cost. Starting all six scores at 8
is a product decision, not a claim that the SRD mandates that starting state.
The current assistant execution verified the page firsthand by extracting text
with the locally cached iTextSharp PDF reader.

## Open questions

| # | Question | Blocks formulation? | Answer |
|---|---|---|---|
| Q1 | What benefit should this story state? | no | The user can build the Character using their preferred generation method. |
| Q2 | What happens to previous Ability Base Score assignments when switching away and back? | no | Standard array and point buy start afresh; dice rolls starts unassigned. |
| Q3 | What happens to previously generated application rolls when switching away and back? | no | Both manually entered and application-generated dice results are discarded. Existing roll-retention requirements need reconciliation before implementation. |
| Q4 | What Ability Base Scores, if any, does each destination method start with after a switch? | no | Standard array uses its initial assignments; point buy starts with six 8s; dice rolls starts unassigned without automatically rolling. |
| Q5 | What happens if the user selects the already active method? | no | The method, scores and dice results remain unchanged. |
| Q6 | What happens when a switch request fails? | no | Previous method, scores and dice results remain unchanged. An unknown method is rejected. |
| Q7 | Does switching affect other Character Choices or separately granted increases? | no | It preserves separately granted increases. Unrelated Choices such as class have no link to this behavior and need no rule here. |

## Terms

Use Character, Ability and Ability Base Score as defined in the
[glossary](../../GLOSSARY.md). Whether additional terms need definitions remains
to be discussed.
