@accounts
Feature: Account registration and email confirmation

  As a visitor
  I want to register an account and confirm my email address
  In order to sign in to my account

  Out of scope:
  - Browser UI behavior.
  - Password recovery.
  - Password and email address changes.
  - Abuse-limit policies.
  - Operator-provisioned account behavior and removal.
  - Resending confirmation links.
  - Replacing pending registrations.
  - Expiring pending registrations and their links.
  - Confirmation-optional configurations and real email delivery.
  - Detailed registration input validation, including username uniqueness, allowed characters and length, email format, and password policy.

Background:
    Given the system has no accounts

Rule: A visitor can register an account while public registration is enabled.

    Scenario: A new account has a pending registration while public registration is enabled
        Given public registration is enabled
        When the visitor registers "mira" with "mira@example.test" and password "Example7!"
        Then account "mira" has a pending registration with email address "mira@example.test"

    Scenario: A new account is absent while public registration is disabled
        Given public registration is disabled
        When the visitor registers "mira" with "mira@example.test" and password "Example7!"
        Then the visitor is told registration is unavailable
        And account "mira" is absent

Rule: A successful new registration has a confirmation email sent to the supplied address.

    Scenario: The supplied address has one confirmation email after a successful new registration
        Given public registration is enabled
        When the visitor registers "mira" with "mira@example.test" and password "Example7!"
        Then the inbox for "mira@example.test" has one email containing a confirmation link for the registration

    Scenario: The supplied address has no confirmation email while public registration is disabled
        Given public registration is disabled
        When the visitor registers "mira" with "mira@example.test" and password "Example7!"
        Then the inbox for "mira@example.test" has no confirmation email

Rule: A visitor can confirm a registration with its emailed confirmation link and the password chosen during registration.

    Scenario: The email address is confirmed with the emailed link and registration password
        Given account "mira" has a pending registration with password "Example7!"
        And the visitor has the confirmation link from the registration email
        When the visitor confirms the registration using the link and password "Example7!"
        Then the email address is confirmed

    Scenario: The email address is unconfirmed after confirmation with the wrong password
        Given account "mira" has a pending registration with password "Example7!"
        And the visitor has the confirmation link from the registration email
        When the visitor confirms the registration using the link and password "Different8!"
        Then the confirmation is rejected
        And the email address is unconfirmed

    Scenario: The email address is unconfirmed after confirmation with an altered link
        Given account "mira" has a pending registration with password "Example7!"
        And the confirmation link has its confirmation code replaced with "not-a-token"
        When the visitor confirms the registration using the link and password "Example7!"
        Then the visitor is told confirmation failed
        And the email address is unconfirmed

Rule: A visitor can sign in to a registered account with the correct password after its email address is confirmed.

    Scenario: The visitor is signed in after email confirmation with the correct password
        Given the visitor is signed out
        And account "mira" has a confirmed email address and password "Example7!"
        When the visitor signs in as "mira" with password "Example7!"
        Then the visitor is signed in as "mira"

    Scenario: The visitor is told to confirm the email address before signing in
        Given the visitor is signed out
        And account "mira" has an unconfirmed email address and password "Example7!"
        When the visitor signs in as "mira" with password "Example7!"
        Then the visitor is told to confirm the email address before signing in
        And the visitor is signed out

    Scenario: The visitor is signed out without learning the email confirmation state after a wrong password
        Given the visitor is signed out
        And account "mira" has an unconfirmed email address and password "Example7!"
        When the visitor signs in as "mira" with password "Different8!"
        Then the visitor is told sign-in failed without being told the email confirmation state
        And the visitor is signed out

Rule: A registration acknowledgement keeps an existing non-pending email address's registration state private.

    Scenario: The registration acknowledgement conceals whether the address belongs to a confirmed account
        Given public registration is enabled
        And account "mira" has confirmed email address "mira@example.test"
        When the visitor registers "rival" with "mira@example.test" and password "Different8!"
        Then the visitor has the same registration acknowledgement as for an unused email address

    Scenario: The registration acknowledgement conceals whether the address belongs to a disabled account
        Given public registration is enabled
        And account "mira" is disabled and non-pending with email address "mira@example.test"
        When the visitor registers "rival" with "mira@example.test" and password "Different8!"
        Then the visitor has the same registration acknowledgement as for an unused email address

    Scenario: The visitor has a registration acknowledgement for an unused email address
        Given public registration is enabled
        When the visitor registers "rival" with "rival@example.test" and password "Different8!"
        Then the visitor has a registration acknowledgement

Rule: An existing non-pending account keeps its credentials and enabled state after another registration uses its email address.

    Scenario: An existing enabled account keeps its password and enabled state after another registration uses its address
        Given public registration is enabled
        And account "mira" is enabled with confirmed email address "mira@example.test" and password "Example7!"
        When the visitor registers "rival" with "mira@example.test" and password "Different8!"
        Then account "mira" has password "Example7!" and is enabled
        And account "rival" is absent

    Scenario: An existing disabled account keeps its password and disabled state after another registration uses its address
        Given public registration is enabled
        And account "mira" is disabled and non-pending with email address "mira@example.test" and password "Example7!"
        When the visitor registers "rival" with "mira@example.test" and password "Different8!"
        Then account "mira" has password "Example7!" and is disabled
        And account "rival" is absent

    Scenario: A new account has a pending registration for an unused email address
        Given public registration is enabled
        When the visitor registers "rival" with "rival@example.test" and password "Different8!"
        Then account "rival" has a pending registration with password "Different8!"

Rule: An existing non-pending account's email address has an already-registered notice sent to it after another registration uses that address.

    Scenario: A confirmed account's email address has an already-registered notice instead of a confirmation link
        Given public registration is enabled
        And account "mira" has confirmed email address "mira@example.test"
        When the visitor registers "rival" with "mira@example.test" and password "Different8!"
        Then the inbox for "mira@example.test" has an already-registered notice instead of a confirmation link

    Scenario: A disabled account's email address has an already-registered notice instead of a confirmation link
        Given public registration is enabled
        And account "mira" is disabled and non-pending with email address "mira@example.test"
        When the visitor registers "rival" with "mira@example.test" and password "Different8!"
        Then the inbox for "mira@example.test" has an already-registered notice instead of a confirmation link

    Scenario: A new email address has a confirmation email instead of an already-registered notice
        Given public registration is enabled
        When the visitor registers "rival" with "rival@example.test" and password "Different8!"
        Then the inbox for "rival@example.test" has a confirmation email instead of an already-registered notice
