Feature: character origin progression

As a user
I want to choose an origin for my character
So that I can define my character's background

Background:
    Given the user is authenticated
    And the "SRD 5.2.1 catalog" ruleset exists

Rule: The user can choose an origin for a new character

    Scenario: offer an species option for a new character
        When the user creates a character
        Then the character should offer a "Species" selection option

    Scenario: offer an background option for a new character
        When the user creates a character
        Then the character should offer a "Background" selection option


    



