@ability-scores
Feature: Ability scores after switching generation methods
  As a user
  I want to switch a Character's Ability Generation Method
  In order to build the Character using their preferred Ability Generation Method

  This story covers the standard array, point buy and dice rolls Ability
  Generation Methods. Dice rolls combines manually entered and
  application-generated dice results.

  Out of scope:
  - Confirmation interactions before a switch.
  - Rules within each Ability Generation Method, such as the point-buy pool and costs, standard-array assignment and dice-roll entry. Each method gets its own discovery and feature file.
  - Unrelated Character Choices, such as class; the requester identified no link between them and switching.
  - Authorization and Character ownership.
  - Switch failures other than an unknown Ability Generation Method.

  Background:
    Given the user is authenticated
    And the "SRD 5.2.1 catalog" Ruleset exists

  Rule: A Character uses the default Ability Base Scores of the Ability Generation Method the user switches it to.

    Scenario: Switching to point buy sets all six Ability Base Scores to 8
      Given the Character uses standard array
      When the user switches the Character to point buy
      Then all six Abilities have an Ability Base Score of 8

    Scenario: Switching to standard array sets the standard array values
      Given the Character uses point buy
      When the user switches the Character to standard array
      Then Strength has an Ability Base Score of 15
      And Dexterity has an Ability Base Score of 14
      And Constitution has an Ability Base Score of 13
      And Intelligence has an Ability Base Score of 12
      And Wisdom has an Ability Base Score of 10
      And Charisma has an Ability Base Score of 8

    Scenario: Switching to dice rolls sets six Ability Base Scores to 0 and clears dice results
      Given the Character uses standard array
      When the user switches the Character to dice rolls
      Then all six Abilities have an Ability Base Score of 0
      And the Character has no dice results

  Rule: A Character keeps its Ability Generation Method, Ability Base Scores and dice results if the user selects its active Ability Generation Method.

    Scenario: Selecting active standard array keeps its Ability Base Scores
      Given the Character uses standard array
      And Strength has an Ability Base Score of 14
      And Dexterity has an Ability Base Score of 15
      When the user selects standard array for the Character
      Then the Character uses standard array
      And Strength has an Ability Base Score of 14
      And Dexterity has an Ability Base Score of 15

    Scenario: Selecting active dice rolls keeps its dice result
      Given the Character uses dice rolls
      And Strength has an application-generated dice result of 14
      When the user selects dice rolls for the Character
      Then the Character uses dice rolls
      And Strength has an application-generated dice result of 14

  Rule: A Character keeps its Ability Generation Method, Ability Base Scores and dice results if a switch fails.

    Scenario: Rejected unknown method keeps dice rolls and its dice result
      Given the Character uses dice rolls
      And Strength has an application-generated dice result of 14
      When the user switches the Character to an unknown Ability Generation Method
      Then the switch is rejected
      And the Character uses dice rolls
      And Strength has an application-generated dice result of 14

  Rule: A Character keeps separately granted Ability Score increases after an Ability Generation Method switch.

    Scenario: Switching to point buy keeps a Strength Ability Score increase
      Given the Character uses standard array
      And Strength has an Ability Base Score of 15
      And Strength has a +2 Ability Score increase
      When the user switches the Character to point buy
      Then Strength has an Ability Base Score of 8
      And Strength has an Effective Ability Score of 10

    Scenario: Switching to dice rolls keeps a Strength Ability Score increase
      Given the Character uses standard array
      And Strength has an Ability Base Score of 15
      And Strength has a +2 Ability Score increase
      When the user switches the Character to dice rolls
      Then Strength has an Ability Base Score of 0
      And Strength has an Effective Ability Score of 2
