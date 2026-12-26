Feature: Starting a Character with ability scores
  As a user
  I want to start a new D&D 5e5 Character with assigned ability scores
  In order to begin building without assigning all six scores first

  Background:
    Given the user is authenticated
    And the "SRD 5.2.1 catalog" ruleset exists
    And the D&D 5e5 Ruleset applies

  Rule: A new D&D 5e5 Character has standard array as its default ability-score generation method.

    @R1-E1
    Scenario: A new Character uses standard array
      When the user creates a Character
      Then the Character uses standard array

  Rule: A new Character has standard-array Ability Base Scores assigned in the agreed Ability order.

    @R2-E1
    Scenario: A new Character starts with assigned Ability Base Scores
      Given standard array is the ability-score generation method for a new Character
      When the user creates a Character
      Then the Character has the following Ability Base Scores:
        | Ability      | Ability Base Score |
        | Strength     | 15                 |
        | Dexterity    | 14                 |
        | Constitution | 13                 |
        | Intelligence | 12                 |
        | Wisdom       | 10                 |
        | Charisma     | 8                  |

  Rule: A Character retains changed Ability Base Score assignments after the user returns or the Character is recalculated.

    @R3-E1
    Scenario: Returning to a Character retains swapped Ability Base Scores
      Given a Character has Strength and Dexterity Ability Base Scores swapped from 15 and 14, respectively
      When the user returns to the Character after leaving it
      Then Strength has an Ability Base Score of 14
      And Dexterity has an Ability Base Score of 15

    @R3-E2
    Scenario: Recalculating a Character retains swapped Ability Base Scores
      Given a Character has Strength and Dexterity Ability Base Scores swapped from 15 and 14, respectively
      When the Character is recalculated
      Then Strength has an Ability Base Score of 14
      And Dexterity has an Ability Base Score of 15

  Rule: A Character retains its changed generation method after the user returns or the Character is recalculated.

    @R4-E1
    Scenario: Returning to a Character retains its changed generation method
      Given a Character's method changed from standard array to point buy
      When the user returns to the Character after leaving it
      Then the Character uses point buy

    @R4-E2
    Scenario: Recalculating a Character retains its changed generation method
      Given a Character's method changed from standard array to point buy
      When the Character is recalculated
      Then the Character uses point buy

  Rule: A Character's assigned starting scores are Ability Base Scores, not fixed final scores.

    @R5-E1
    Scenario: An increase changes the Effective Ability Score, not the Ability Base Score
      Given a Character has a Strength Ability Base Score of 15
      And no other effects or limits apply to Strength
      When an applicable +2 increase is applied to Strength
      Then Strength has an Ability Base Score of 15
      And Strength has an Effective Ability Score of 17

    @R5-E2
    Scenario: Removing an increase restores the Effective Ability Score
      Given a Character has a Strength Ability Base Score of 15 and an applicable +2 increase
      And no other effects or limits apply to Strength
      When the increase is removed
      Then Strength has an Ability Base Score of 15
      And Strength has an Effective Ability Score of 15

  Rule: A user can swap any two Ability Base Scores on a Character using standard array.

    @R6-E1
    Scenario: A user swaps two Ability Base Scores
      Given a Character uses standard array
      And Strength has an Ability Base Score of 15
      And Dexterity has an Ability Base Score of 14
      When the user swaps the Character's Strength and Dexterity Ability Base Scores
      Then Strength has an Ability Base Score of 14
      And Dexterity has an Ability Base Score of 15
      And the other Ability Base Scores remain unchanged

  Rule: A Character using standard array has each of its six values assigned exactly once.

    @R7-E1
    Scenario: A new Character uses each standard-array value once
      When the user creates a Character
      Then the Character has the Ability Base Scores 15, 14, 13, 12, 10 and 8, each assigned once

    @R7-E2
    Scenario: Swapping scores retains one use of each value
      Given a Character uses standard array
      And Strength has an Ability Base Score of 15
      And Dexterity has an Ability Base Score of 14
      When the user swaps the Character's Strength and Dexterity Ability Base Scores
      Then Strength has an Ability Base Score of 14
      And Dexterity has an Ability Base Score of 15
      And the Ability Base Score 15 is assigned once

  Rule: The standard-array interface does not allow a user to enter Ability Base Score values.

    @R8-E1
    Scenario: A user cannot enter standard-array values
      Given a Character uses standard array
      When the user views the Character's score controls
      Then the user cannot enter Ability Base Score values
      And the user cannot enter 16 or a second 15
