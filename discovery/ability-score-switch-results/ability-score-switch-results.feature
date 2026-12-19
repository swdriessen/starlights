Feature: Ability scores after switching generation methods
  As a user
  I want to switch a Character's ability-score generation method
  In order to build the Character using their preferred generation method.

  Background:
    Given the user is authenticated
    And the "SRD 5.2.1 catalog" ruleset exists
    And the D&D 5e5 Ruleset applies

  Rule: A user can switch a Character to a different generation method, replacing its Ability Base Scores with the new method's starting scores.

    @R2-E1
    Scenario: Point buy starts with six scores of 8
      Given a Character uses standard array
      When the user switches the Character to point buy
      Then all six Ability Base Scores are 8

    @R2-E2
    Scenario: Standard array starts with its initial assignments
      Given a Character uses point buy
      When the user switches the Character to standard array
      Then the Character has the following Ability Base Scores:
        | Ability      | Ability Base Score |
        | Strength     | 15                 |
        | Dexterity    | 14                 |
        | Constitution | 13                 |
        | Intelligence | 12                 |
        | Wisdom       | 10                 |
        | Charisma     | 8                  |

    @R2-E3
    Scenario: Dice rolls starts with unassigned scores
      Given a Character uses standard array
      When the user switches the Character to dice rolls
      Then all six Ability Base Scores are unassigned
      And no dice are rolled automatically

  Rule: A Character does not recover earlier assignments after switching back to standard array or point buy.

    @R4-E1
    Scenario: Switching back to standard array resets assignments
      Given a Character uses point buy
      And its earlier standard-array assignments included Strength 14 and Dexterity 15
      When the user switches the Character to standard array
      Then the Character has the following Ability Base Scores:
        | Ability      | Ability Base Score |
        | Strength     | 15                 |
        | Dexterity    | 14                 |
        | Constitution | 13                 |
        | Intelligence | 12                 |
        | Wisdom       | 10                 |
        | Charisma     | 8                  |

    @R4-E2
    Scenario: Switching back to point buy resets assignments
      Given a Character uses standard array
      And its earlier point-buy Strength Ability Base Score was 12
      When the user switches the Character to point buy
      Then all six Ability Base Scores are 8

  Rule: A Character discards manually entered and application-generated dice results after switching away from dice rolls.

    @R5-E1
    Scenario: Switching away from dice rolls discards a manually entered result
      Given a Character uses dice rolls
      And Strength has a manually entered dice result of 14
      When the user switches the Character to point buy
      Then the manually entered Strength dice result is discarded

    @R5-E2
    Scenario: Switching away from dice rolls discards an application-generated result
      Given a Character uses dice rolls
      And Strength has an application-generated dice result of 14
      When the user switches the Character to point buy
      Then the application-generated Strength dice result is discarded

    @R5-E3
    Scenario: Switching back to dice rolls does not restore an earlier result
      Given a Character uses point buy
      And its earlier application-generated Strength dice result was 14
      When the user switches the Character to dice rolls
      Then Strength has no assigned Ability Base Score
      And the earlier application-generated Strength dice result is not restored

  Rule: A Character retains its scores and dice results if the user selects its active generation method.

    @R6-E1
    Scenario: Selecting the active standard array retains assignments
      Given a Character uses standard array
      And Strength has an Ability Base Score of 14
      And Dexterity has an Ability Base Score of 15
      When the user selects standard array again for the Character
      Then the Character uses standard array
      And all Ability Base Scores remain unchanged

    @R6-E2
    Scenario: Selecting the active dice-rolls method retains results
      Given a Character uses dice rolls
      And Strength has an application-generated dice result of 14
      When the user selects dice rolls again for the Character
      Then the Character uses dice rolls
      And all Ability Base Scores and dice results remain unchanged

  Rule: A Character retains its method, scores and dice results after a failed switch.

    @R7-E1
    Scenario: An unknown generation method is rejected
      Given a Character uses dice rolls
      And Strength has an application-generated dice result of 14
      When the user attempts to switch the Character to an unknown generation method
      Then the switch is rejected
      And the Character uses dice rolls
      And all Ability Base Scores and dice results remain unchanged

  Rule: A Character retains separately granted Ability Score increases after a generation-method switch.

    @R8-E1
    Scenario: Switching methods retains an Ability Score increase
      Given a Character uses standard array
      And Strength has an Ability Base Score of 15 and an applicable +2 increase
      And no other effects or limits apply to Strength
      When the user switches the Character to point buy
      Then Strength has an Ability Base Score of 8
      And the +2 increase remains applicable to Strength
      And Strength has an Effective Ability Score of 10
