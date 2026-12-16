Feature: character builder - ability scores

As a user
I want to change the ability scores of my character
So that I can influence my character build

The ability score generation methods that exist are:

- standard array (15, 14, 13, 12, 10, 8)
- rolling dice (3d6, 4d6 discard lowest, also supports manual input)
- point buy (27 points)


Background:
    Given the user is authenticated
    And the "SRD 5.2.1 catalog" ruleset exists

Rule: A new character should have the standard array ability score generation method by default

    Scenario: new character has standard array
        When the user creates a character
        Then the character should have the "standard-array" ability score generation method

Rule: A new character should have ability scores that are defined by the standard array

    Scenario: new character has standard array ability scores
        When the user creates a character
        Then the character should have the following ability scores:
            | ability      | base score |
            | Strength     |         15 |
            | Dexterity    |         14 |
            | Constitution |         13 |
            | Intelligence |         12 |
            | Wisdom       |         10 |
            | Charisma     |          8 |