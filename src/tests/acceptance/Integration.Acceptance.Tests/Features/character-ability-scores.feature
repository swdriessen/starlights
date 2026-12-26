@ignore
Feature: character ability scores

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

Rule: A user can switch the ability score generation method for their character

    Scenario Outline: switch ability score generation methods
        Given the user has a character with the "<from>" ability score generation method
        When the user switches the ability score generation method to "<replacement>"
        Then the character should have the "<replacement>" ability score generation method

        Examples:
            | from           | replacement    |
            | standard-array | rolling-dice   |
            | rolling-dice   | point-buy      |
            | point-buy      | standard-array |

Rule: A new character should have ability scores that are defined by the standard array

    Scenario: new character has standard array ability scores
        Given the user has created a new character
        When the user switches the ability score generation method to "standard-array"
        Then the character should have the following ability scores:
            | ability      | base score |
            | Strength     |         15 |
            | Dexterity    |         14 |
            | Constitution |         13 |
            | Intelligence |         12 |
            | Wisdom       |         10 |
            | Charisma     |          8 |







# switch and verify ability score values




Rule: ability score modifier calculation

    Scenario: calculate ability score modifier
        Given the user has created a new character
        When the user changes an ability score to 15
        Then the ability score modifier should be 2
    Scenario: calculate negative ability score modifier
        Given the user has created a new character
        When the user changes an ability score to 7
        Then the ability score modifier should be -2

# table for scores 1 - 30
    Scenario: ability score modifier table
        Given the user has created a new character
        When the user switches the ability score generation method to "standard-array"
        Then the ability score modifier table should be:
            | ability score | modifier |
            |             1 |       -5 |
            |             2 |       -4 |
            |             3 |       -4 |
            |             4 |       -3 |
            |             5 |       -3 |
            |             6 |       -2 |
            |             7 |       -2 |
            |             8 |       -1 |
            |             9 |       -1 |
            |            10 |        0 |
            |            11 |        0 |
            |            12 |        1 |
            |            13 |        1 |
            |            14 |        2 |
            |            15 |        2 |
            |            16 |        3 |
            |            17 |        3 |
            |            18 |        4 |
            |            19 |        4 |
            |            20 |        5 |
            |            21 |        5 |
            |            22 |        6 |
            |            23 |        6 |
            |            24 |        7 |
            |            25 |        7 |
            |            26 |        8 |
            |            27 |        8 |
            |            28 |        9 |
            |            29 |        9 |
            |            30 |       10 |

