Feature: character builder - creation

    As a user
    I want to create characters
    So that I can use them in games

Background:
    Given the user is authenticated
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

Rule: The user can choose a class for a new character

    Scenario: offer a class option for a new character
        When the user creates a character with the name "Bruenor Battlehammer"
        Then the character should offer "Fighter" as a class option

Rule: The user's chosen class is saved

    Scenario: select a class and reopen the character
        Given the user's character collection includes a character named "Bruenor Battlehammer"
        When the user chooses the class "Fighter"
        Then reopening the character should show "Fighter" as the chosen class
