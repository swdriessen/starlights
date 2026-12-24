# Discovery: Account registration and email confirmation

Status: agreed

## Contents

- [Story](#story)
- [Preconditions](#preconditions)
- [Rules and examples](#rules-and-examples)
- [Open questions](#open-questions)
- [Terms](#terms)
- [Evidence](#evidence)

## Story

- **As a** visitor
- **I want to** register an account and confirm my email address
- **In order to** sign in to my account

The actor, goal and benefit are confirmed.

**Area:** `@accounts`

**Out of scope:**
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

The requester confirmed this registration-and-confirmation slice and rejected
"without operator help" as its motivation. Operator accounts are temporary
according to the requester; their removal is not part of this discovery.
Existing specifications still describe operator provisioning and are unchanged.

## Preconditions

There is no shared authentication precondition or authentication Background.
An example that needs a signed-in user states that context in its Given.
No Ruleset or game content is required (confirmed).

| # | Precondition | Applies to | Status |
|---|---|---|---|
| P3 | there are no accounts in the system | all rules, before example-specific Given setup | confirmed |

Each example starts from this empty account state. An example that needs an
existing account establishes it in its own Given steps. Usernames and email
addresses are therefore unused unless that example explicitly assigns them.

Email confirmation uses the application default, and emails are observed through
the test inbox rather than external delivery. These are test-environment details,
not Background steps.

Registration availability varies in R1 and is stated explicitly in the
other registration examples rather than assumed as a global precondition.

## Rules and examples

All rules, examples and synthetic example values are confirmed.
The examples describe visitor-observable behavior rather than HTTP responses.
R7 separates the confirmation-email policy previously mixed into R1.
Passwords below are fictional acceptance-test inputs.

### R1: A visitor can register an account while public registration is enabled.

| # | Type | Given (context) | When (action) | Then (outcome) | Status |
|---|---|---|---|---|---|
| R1-E1 | happy | public registration is enabled | the visitor registers "mira" with "mira@example.test" and password "Example7!" | "mira" has a pending registration with email address "mira@example.test" | confirmed |
| R1-E2 | rejected | public registration is disabled | the visitor registers "mira" with "mira@example.test" and password "Example7!" | the visitor is told registration is unavailable; no account "mira" is created | confirmed |

The boundary for R1 is the enabled/disabled setting, not a numeric threshold.

### R7: A successful new registration sends a confirmation email to the supplied address.

| # | Type | Given (context) | When (action) | Then (outcome) | Status |
|---|---|---|---|---|---|
| R7-E1 | happy | public registration is enabled | the visitor registers "mira" with "mira@example.test" and password "Example7!" | "mira@example.test" receives one email containing a link to confirm the registration | confirmed |
| R7-E2 | rejected | public registration is disabled | the visitor registers "mira" with "mira@example.test" and password "Example7!" | "mira@example.test" receives no confirmation email | confirmed |

The boundary for R7 is whether a new registration is created. R6 covers the
different email sent for an existing non-pending account. Email delivery and
registration permission are separate policies even though these examples use
the same registration action. R7 appears here in reading order while retaining
its discovery ID.

### R2: A visitor can confirm a registration with its emailed confirmation link and the password chosen during registration.

| # | Type | Given (context) | When (action) | Then (outcome) | Status |
|---|---|---|---|---|---|
| R2-E1 | happy | "mira" has a pending registration with password "Example7!"; the visitor has the confirmation link from its registration email | the visitor confirms the registration using the link and password "Example7!" | the email address is confirmed | confirmed |
| R2-E2 | rejected | "mira" has a pending registration with password "Example7!"; the visitor has the confirmation link from its registration email | the visitor confirms the registration using the link and password "Different8!" | the confirmation is rejected; the email address remains unconfirmed | confirmed |
| R2-E3 | rejected | "mira" has a pending registration with password "Example7!"; the confirmation link has its confirmation code replaced with "not-a-token" | the visitor confirms the registration using the altered link and password "Example7!" | the visitor is told confirmation failed; the email address remains unconfirmed | confirmed |

The boundary for R2 is whether both required proofs match. Time-based expiry
belongs to the deferred lifecycle story.

### R3: A visitor can sign in to a registered account with the correct password after its email address is confirmed.

| # | Type | Given (context) | When (action) | Then (outcome) | Status |
|---|---|---|---|---|---|
| R3-E1 | happy | the visitor is signed out; "mira" has a confirmed email address and password "Example7!" | the visitor signs in as "mira" with password "Example7!" | the visitor is signed in as "mira" | confirmed |
| R3-E2 | rejected | the visitor is signed out; "mira" has an unconfirmed email address and password "Example7!" | the visitor signs in as "mira" with password "Example7!" | the visitor is told to confirm the email address before signing in; the visitor remains signed out | confirmed |
| R3-E3 | rejected | the visitor is signed out; "mira" has an unconfirmed email address and password "Example7!" | the visitor signs in as "mira" with password "Different8!" | the visitor is told sign-in failed without being told the email confirmation state; the visitor remains signed out | confirmed |

The boundary for R3 is the email address's confirmation state. The wrong-password
example also keeps confirmation state private until the password matches.

### R4: A registration acknowledgement keeps an existing non-pending email address's registration state private.

| # | Type | Given (context) | When (action) | Then (outcome) | Status |
|---|---|---|---|---|---|
| R4-E1 | happy | public registration is enabled; confirmed account "mira" uses "mira@example.test" | the visitor registers "rival" with "mira@example.test" and password "Different8!" | the visitor receives the same registration acknowledgement as for an unused email address | confirmed |
| R4-E2 | alternative | public registration is enabled; disabled account "mira" uses "mira@example.test" | the visitor registers "rival" with "mira@example.test" and password "Different8!" | the visitor receives the same registration acknowledgement as for an unused email address | confirmed |
| R4-E3 | alternative | public registration is enabled | the visitor registers "rival" with "rival@example.test" and password "Different8!" | the visitor receives a registration acknowledgement | confirmed |

R4 has no acknowledgement-changing boundary between an unused address and an existing
non-pending address, including an address on a disabled account. Pending-address
replacement is deferred. Validation errors and exhausted abuse limits are
outside these examples.

### R5: An existing non-pending account keeps its credentials and enabled state after another registration uses its email address.

| # | Type | Given (context) | When (action) | Then (outcome) | Status |
|---|---|---|---|---|---|
| R5-E1 | happy | public registration is enabled; confirmed enabled account "mira" uses "mira@example.test" and password "Example7!" | the visitor registers "rival" with "mira@example.test" and password "Different8!" | "mira" keeps password "Example7!" and remains enabled; no account "rival" is created | confirmed |
| R5-E2 | alternative | public registration is enabled; disabled account "mira" uses "mira@example.test" and password "Example7!" | the visitor registers "rival" with "mira@example.test" and password "Different8!" | "mira" keeps password "Example7!" and remains disabled; no account "rival" is created | confirmed |
| R5-E3 | alternative | public registration is enabled | the visitor registers "rival" with "rival@example.test" and password "Different8!" | "rival" has a pending registration with password "Different8!" | confirmed |

The boundary for R5 is whether the address belongs to an existing non-pending
account. Enabled and disabled accounts are both preserved. The visitor intentionally receives no duplicate-email rejection.

### R6: An existing non-pending account's email address receives an already-registered notice after another registration uses it.

| # | Type | Given (context) | When (action) | Then (outcome) | Status |
|---|---|---|---|---|---|
| R6-E1 | happy | public registration is enabled; confirmed account "mira" uses "mira@example.test" | the visitor registers "rival" with "mira@example.test" and password "Different8!" | "mira@example.test" receives an already-registered notice rather than a confirmation link | confirmed |
| R6-E2 | alternative | public registration is enabled; disabled account "mira" uses "mira@example.test" | the visitor registers "rival" with "mira@example.test" and password "Different8!" | "mira@example.test" receives an already-registered notice rather than a confirmation link | confirmed |
| R6-E3 | alternative | public registration is enabled | the visitor registers "rival" with "rival@example.test" and password "Different8!" | "rival@example.test" receives a confirmation email rather than an already-registered notice | confirmed |

The boundary for R6 is the existing non-pending account, not its enabled state.
Emails are observed through the captured inbox, not external delivery.

## Open questions

None remain unresolved. The table retains the discovery decisions.

| # | Question | Blocks formulation? | Answer |
|---|---|---|---|
| Q1 | What is the first story's scope? | yes | Registration and email confirmation, with the exclusions above (confirmed). |
| Q2 | Is the proposed story benefit acceptable? | yes | Yes (confirmed). |
| Q3 | Must the visitor be unauthenticated for every example? | yes | No global authentication precondition; required authentication belongs in an example's Given (confirmed). |
| Q4 | Are Rulesets and game content unnecessary for every example? | yes | Yes (confirmed). |
| Q5 | Can confirmation-required configuration and captured emails be shared preconditions? | yes | Superseded: use the default confirmation behavior and test inbox without adding Background steps for them (confirmed). |
| Q6 | Is registration availability varied or fixed as enabled? | yes | Varied: enabled permits registration and disabled refuses it (confirmed in R1). |
| Q7 | Which registration, confirmation, resend and expiry policies and concrete examples are included? | yes | R1-R7 form the core story. Resend, replacement and expiry are a separate lifecycle story (confirmed). |
| Q8 | Should the pending-registration lifecycle be a separate story? | yes | Yes: defer resend, replacement and expiry; retain core registration, registered-email privacy, confirmation and sign-in before/after confirmation. Detailed validation was subsequently split out in Q10 (confirmed). |
| Q9 | Are R1-R3 and their concrete examples accepted? | yes | Yes (confirmed). |
| Q10 | Should detailed field validation be a separate story? | yes | Yes (confirmed). |
| Q11 | Are the duplicate-address policies and their contrasts accepted? | yes | Yes, including disabled existing accounts (confirmed in R4-R6). |
| Q12 | Is the area accounts? | yes | Yes (confirmed). |
| Q13 | Which concrete invalid-token example belongs in R2-E3? | yes | Use a confirmation link whose code is replaced with "not-a-token", with the correct registration password. Confirmation fails and the address remains unconfirmed (confirmed). The cross-registration example was rejected. |
| Q14 | Has the requester read and agreed to the completed discovery? | yes | Yes: the requester agreed after the email-rule separation, visitor-focused rewrite, reading-order correction and empty-account Background, and requested an Accounts glossary section. |
| Q15 | Should confirmation email delivery have its own rule? | yes | Yes: separated into R7 at requester direction. |
| Q16 | Should acceptance wording describe visitor-observable behavior rather than HTTP responses? | yes | Yes (confirmed). Transport status and error codes belong in API bindings or contract tests, not these acceptance examples. |
| Q17 | Where does the confirmation-email rule belong in reading order? | yes | Immediately after R1; retain its stable discovery ID R7 (confirmed). |
| Q18 | What shared account state belongs in the Background? | yes | No accounts initially exist. Existing accounts are introduced by individual examples, so unused usernames and addresses need no repeated Given (confirmed). |
| Q19 | Should account terminology have a shared glossary section? | yes | Yes: recorded under Accounts in the shared glossary at requester direction. |

## Terms

The [Accounts glossary](../../GLOSSARY.md#accounts) defines account, visitor,
registration, pending registration and confirmation link.

## Evidence

- [Self-service account contract](../../docs/specifications/SPECIFICATION.md#self-service-accounts-and-account-email).
- [Existing account behavior examples](../../docs/specifications/BEHAVIOR.md#f00-a-self-service-accounts).
- [Registration API](../../src/modules/identity/Modules.Identity/Features/Register/RegisterEndpoint.cs).
- [Confirmation API](../../src/modules/identity/Modules.Identity/Features/ConfirmEmail/ConfirmEmailEndpoint.cs).
- [Current registration integration tests](../../src/tests/integration/Starlights.Integration.Tests/Identity/Accounts/RegistrationTests.cs).

The API and integration-test sources provide the transport-level mappings for
the observable outcomes above. They do not dictate the acceptance wording.
