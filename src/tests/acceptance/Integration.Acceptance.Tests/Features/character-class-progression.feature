Feature: character class progression

As a user
I want to choose a class for my character
So that I can define my character's role

Background:
    Given the user is authenticated
    And the "SRD 5.2.1 catalog" ruleset exists

Rule: The user can choose a class for a new character

    Scenario: offer a class option for a new character
        When the user creates a character
        Then the character should offer "Fighter" as a class option

Rule: The user's chosen class is persisted automatically

    Scenario: select a class and reopen the character
        Given the user's character collection includes a character named "Bruenor Battlehammer"
        When the user chooses the class "Fighter"
        Then reopening the character should show "Fighter" as the chosen class
