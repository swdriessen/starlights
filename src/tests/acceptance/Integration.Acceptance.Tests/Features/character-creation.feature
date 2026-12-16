Feature: character creation

    As a user
    I want to create characters
    So that I can use them in games

Background:
    Given I am authenticated as a user
    And the "SRD 5.2.1 catalog" ruleset exists

Rule: The user can create a new character

    Scenario: create a character
        Given the user's character collection is empty
        When the user creates a character with the name "Bruenor Battlehammer"
        Then the user's character collection should include the character "Bruenor Battlehammer"

Rule: The user can create a new character with the same name as an existing character

    Scenario: create a character with a duplicate name
        Given the user's character collection includes a character named "Bruenor Battlehammer"
        When the user creates a character with the name "Bruenor Battlehammer"
        Then the user's character collection should include two characters named "Bruenor Battlehammer"
