# Roadmap: epic and feature slices

This roadmap defines the target delivery sequence and acceptance boundaries for the agreed first release. Existing code may be partial implementation input; assess each slice against its acceptance criteria before marking it done.

## Contents

- [Epic: build a dependable SRD character from concept to sheet](#epic-build-a-dependable-srd-character-from-concept-to-sheet)
- [How to use this roadmap](#how-to-use-this-roadmap)
- [Current status](#current-status)
- [Milestones](#milestones)
- [Feature slices](#feature-slices)
  - [F00: Establish the platform foundation](#f00-establish-the-platform-foundation)
  - [F00-a: Create and recover accounts](#f00-a-create-and-recover-accounts)
  - [F01: Build, save and reopen the reference character](#f01-build-save-and-reopen-the-reference-character)
  - [F02: Revise a character without losing work](#f02-revise-a-character-without-losing-work)
  - [F03: Choose how to generate ability scores](#f03-choose-how-to-generate-ability-scores)
  - [F03-a: Start with assigned ability scores](#f03-a-start-with-assigned-ability-scores)
  - [F04: Choose an origin and navigate the build](#f04-choose-an-origin-and-navigate-the-build)
  - [F05: Advance a Fighter and revisit earlier decisions](#f05-advance-a-fighter-and-revisit-earlier-decisions)
  - [F05-v2: Generalize class progression](#f05-v2-generalize-class-progression)
  - [F06: Manage ordinary possessions and equipment](#f06-manage-ordinary-possessions-and-equipment)
  - [F07: Build the first spellcaster](#f07-build-the-first-spellcaster)
  - [F08: Build a prepared divine spellcaster](#f08-build-a-prepared-divine-spellcaster)
  - [F09: Support arcane progression and Pact Magic](#f09-support-arcane-progression-and-pact-magic)
  - [F10: Build the other martial classes](#f10-build-the-other-martial-classes)
  - [F11: Complete the remaining class journeys](#f11-complete-the-remaining-class-journeys)
  - [F12: Create higher-level and multiclass characters](#f12-create-higher-level-and-multiclass-characters)
  - [F13: Understand movement, senses and defenses](#f13-understand-movement-senses-and-defenses)
  - [F14: Equip magic items and manage attunement](#f14-equip-magic-items-and-manage-attunement)
  - [F15: Read contextual feature reminders](#f15-read-contextual-feature-reminders)
  - [F16: Apply identifiable numeric adjustments](#f16-apply-identifiable-numeric-adjustments)
  - [F17: Maintain a personal collection and portraits](#f17-maintain-a-personal-collection-and-portraits)
  - [F18: Export a usable PDF sheet](#f18-export-a-usable-pdf-sheet)
  - [F19: Keep characters consistent with content fixes](#f19-keep-characters-consistent-with-content-fixes)
  - [F20: Operate the builder safely on a private network](#f20-operate-the-builder-safely-on-a-private-network)
- [Release gates](#release-gates)
- [Later product epics](#later-product-epics)

## Epic: build a dependable SRD character from concept to sheet

**User story:** As a TTRPG player, I want to create, understand, save and revise a character using supported game content, so that I can bring an accurate and readable character sheet to the table.

**Target product:** the [agreed first release](./specifications/SPECIFICATION.md#first-release): a private, web-based SRD 5.2.1 character builder supporting all SRD classes at levels 1-20, multiclassing, relevant equipment and magic items, and on-screen and PDF sheets.

**Immediate goal:** a [working end-to-end prototype](./development/PROTOTYPING.md#prototype-goal) with a representative Character journey and a content structure stable enough to build on. Complete SRD coverage, extensive customization and additional Rulesets are not prerequisites for that checkpoint.

The epic is complete only when the release gates below are met. Completing the first checkpoint or a subset of classes does not redefine the product as finished.

## How to use this roadmap

- Each numbered slice normally delivers user-visible behavior through content, domain behavior, persistence, application workflow, UI and tests as needed. F00 is the bounded platform foundation for the existing application: it upgrades and secures the current API/React/Aspire setup without redesigning the Character domain or building a general rules engine. Avoid separate "build the engine," "build the database" and "build the UI" phases thereafter.
- Prioritize the [prototype goal](./development/PROTOTYPING.md#prototype-goal) over full slice breadth. Reconcile conflicting active story criteria before assignment; defer nonessential outcomes without marking the parent feature complete.
- Numbers indicate a suggested sequence, not a requirement to finish every lower number first. The listed dependencies are prerequisites; independent features may proceed separately once their prerequisites are satisfied.
- These are high-level feature slices, not estimates or sprint-sized tickets. Before starting a large class/progression feature, use the [work hierarchy](agentic-workflow/LOCAL-WORKFLOW.md#work-hierarchy-and-plans) to refine it into smaller end-to-end user stories with concrete content and independently checked expected results. Keep the parent feature open until its full scope works.
- Before implementing a slice, resolve only the open contracts it needs and add its observable examples to [BEHAVIOR.md](./specifications/BEHAVIOR.md). Consult [the content contracts](./specifications/CONTENT-AND-COMPUTATION.md), [character mechanics](./specifications/CHARACTER-RULES.md) and [the JSON baseline](./specifications/CONTENT-EXAMPLE.md) rather than inventing a parallel specification.
- Carry forward earlier features and regression checks. New content is not considered supported if its required decisions or persistent sheet effects are missing.
- During prototyping, apply the [compatibility policy](./development/PROTOTYPING.md#content-and-schema-compatibility) to F05-F20: upgrading older data, schemas or content pins, and supporting older API clients and payloads, are not slice prerequisites. Verify current-increment API behavior, schemas, journeys, ownership, data safety and recovery; do not silently reset data or repin Characters.
- Accessibility, authorization, diagnostics, safe rendering and persistence correctness apply from the first feature that uses them. Later features extend those guarantees; they are not permission to postpone them.
- Preserve [domain-first composition and independent Ruleset modules](./specifications/SPECIFICATION.md#domain-composition-and-ruleset-modules). Add the smallest typed contracts needed for the slice; persistence adapts to the domain. Do not construct a speculative framework for all future games.
- Implement slices with [command/query separation](./specifications/SPECIFICATION.md#feature-workflows-and-cqrs), sharing commands only where their domain semantics match across Rulesets.
- Use Minimal APIs for new and replaced HTTP features. Existing FastEndpoints routes may remain temporarily during migration, with equivalent security, validation and OpenAPI coverage; retire FastEndpoints once the retained routes have been migrated.

## Current status

This table is the current status summary for the roadmap and the only tracked delivery status. Keep detailed execution and verification evidence in `progress/`; keep specifications and behavior documents focused on stable requirements. The implementer updates a slice's row after the verifier passes a delivery that changes its status; `Verified` means independent verification has passed, and `Done` is set only at requester direction.

| Slice | Current status | Note |
| ----- | -------------- | ---- |
| F00: Establish the platform foundation | Done (requester-confirmed) | Marked complete at requester direction; no further confirmation required. |
| F00-a: Create and recover accounts | In progress | API and email delivery verified; browser pages remain. |
| F01: Build, save and reopen the reference character | Done (requester-confirmed) | Marked complete at requester direction; no further confirmation required. |
| F02: Revise a character without losing work | Done (requester-confirmed) | Marked complete at requester direction; no further confirmation required. |
| F03: Choose how to generate ability scores | Done (requester-confirmed) | Marked complete at requester direction; no further confirmation required. |
| F03-a: Start with assigned ability scores | Done (requester-confirmed) | Marked complete at requester direction; no further confirmation required. |
| F04: Choose an origin and navigate the build | Done (requester-confirmed) | Marked complete at requester direction; no further confirmation required. |
| F05: Advance a Fighter and revisit earlier decisions | Done (requester-confirmed) | Requester confirmed the remaining F05 items work and asked to mark F05 complete; independent verification remains limited to the recorded bounded increments. |
| F05-v2: Generalize class progression | Planned | Consolidate the current content into v2, preserve Fighter behavior and validate generic progression with a content-only Barbarian increment. |
| F06-F20 | Planned | No completion or acceptance status is recorded for these slices. |

## Milestones

| Milestone                             | Demonstrable result                                                                                                                           |
| ------------------------------------- | --------------------------------------------------------------------------------------------------------------------------------------------- |
| M0: Platform foundation verified      | F00 upgrades the existing app to the agreed stack and verifies authentication, ownership, generated API contracts and private local storage. |
| M1: First usable character            | F01's reference character can be built, saved and reopened with verified results.                                                             |
| M2: Everyday building                 | Reliable editing, ability methods, origin choices, advancement and ordinary equipment work through F02-F06.                                   |
| M3: Full class journeys               | F07-F12 complete all SRD class progressions and multiclass creation, including direct creation at higher levels.                              |
| M4: Complete first-release experience | Relevant traits and magic items, contextual sheets, adjustments, portraits, PDF, content updates and operator workflows work through F13-F20. |
| M5: Release verified                  | The release gates pass across the combined product, not just isolated feature demonstrations.                                                 |

Milestones summarize outcomes, not additional implementation layers. Some M4 features can be delivered before M3 is complete.

## Feature slices

### F00: Establish the platform foundation

**User story:** As the developer, I want the existing application to run on the agreed .NET 11 and React/Vite stack with secure identity, a generated TypeScript API client and private local storage, so that Character work starts on a dependable foundation.

**Scope:** upgrade the current .NET 10 API to .NET 11; retain React/Vite/Shadcn, Aspire and SQL Server; establish feature-organized Minimal API endpoints for the foundation and migrate existing FastEndpoints routes as needed without duplicate routes; generate the TypeScript API client and contract types from OpenAPI; establish Identity (`Modules.Identity`) with ASP.NET Core Identity cookie authentication and antiforgery; provide secure local operator commands to create accounts, reset passwords and disable/re-enable accounts; enforce owner-only access through GUID-based module contracts; add Azure Blob Storage with a local emulator and API-mediated authorization; route local browser `/api` requests through Vite; and retain the developer tunnel only as an explicit, authenticated development option. Resetting the existing development database is allowed. Do not redesign Character/Element aggregates or build a general calculation engine in F00.

**Identity boundary:** Identity owns accounts, credentials, authentication, account-role assignments and shared access integration. Other modules register resource-specific policies and enforce ownership without exposing Identity entities or depending on each other's tables. Use standard roles/policies/handlers, not a configurable permission engine. Owners use the stable user GUID as `OwnerId`, with no separate Player entity or administrator ownership bypass. External sign-in/linking, account/role-management UI, game-defined security roles and Character transfer remain outside F00.

**Done when:** focused browser/API checks verify operator-provisioned username/password sign-in and sign-out without required email, owner isolation, antiforgery on writes, account and valid-session persistence across restart, the eight-hour inactivity timeout without remember-me, and session revocation by the next API request after password reset or disabling. Re-enabling does not restore revoked sessions. Verify 401/403/404 semantics without HTML API redirects, repeatable OpenAPI client generation covering retained routes, and private blob read/write/delete through authorized API paths. Foundation endpoints use Minimal APIs; remaining legacy routes are not left unsecured or registered twice. Aspire starts SQL Server and the local blob emulator; migration/startup failures remain visible. F00 stays domain-light and introduces no dummy Character aggregate, generic repository framework or speculative component framework.

**Depends on:** none.

**Detailed contract:** [Application architecture](./specifications/SPECIFICATION.md#application-architecture), [Identity and access](./specifications/SPECIFICATION.md#identity-and-access), [private file management](./specifications/SPECIFICATION.md#private-file-management), the [Identity behavior examples](./specifications/BEHAVIOR.md#f00-identity-and-access), the [file-library examples](./specifications/BEHAVIOR.md#f00-private-file-library) and the [local/private-network requirements](./specifications/SPECIFICATION.md#first-release).

### F00-a: Create and recover accounts

**User story:** As a player, I want to create an account and recover access to it myself, so that I do not depend on the operator.

**Scope:** the API, email delivery and separate account browser application for registration, email confirmation, sign-in, password recovery, and password and email changes; configurable policies and abuse limits; Mailpit and a shared-origin gateway in Aspire. The builder delegates sign-in to account and the landing page links to account. Two-factor authentication, passkeys, account deletion, username changes, session management and external sign-in or linking are excluded.

The browser increment must not change backend account code; a blocking API gap stops the increment for requester review. Existing `Integration.E2E.Tests` cases may be temporarily ignored for this increment while the new registration, confirmation and sign-in browser journey remains active.

**Done when:** the [self-service account examples](./specifications/BEHAVIOR.md#f00-a-self-service-accounts) pass through the API and applicable browser journeys, operator-provisioned accounts keep working, the generated TypeScript client covers the endpoints, and the separate account app remains usable when the builder is stopped.

**Depends on:** F00.

**Detailed contract:** [Self-service accounts and account email](./specifications/SPECIFICATION.md#self-service-accounts-and-account-email).

### F01: Build, save and reopen the reference character

**User story:** As a player, I want to build a level-1 Human Fighter with the Soldier background and reopen it later, so that I can trust the builder with a real character.

**Scope:** use the completed F00 application and configured sign-in; load the bundled, versioned SRD 5.2.1 JSON pack; initialize the Character through the selected Ruleset; record the reference Choices; separately claim class and background equipment; equip the character; save and display its calculated sheet.

**Done when:** the [reference journey and expected values](./specifications/BEHAVIOR.md#first-checkpoint-human-fighter-soldier) pass through the browser with real content and durable storage, including save/reopen and application restart. Identity, grants, choices and possessions are not hardcoded to this one character. Private access and visible save/calculation failures work for this journey.

**Depends on:** F00.

**Acceptance evidence:** [the reference journey and expected values](./specifications/BEHAVIOR.md#first-checkpoint-human-fighter-soldier), plus the [create, list and reopen contract](./specifications/F01-01-CREATE-LIST-REOPEN.md) and its [observable examples](./specifications/BEHAVIOR.md#f011-create-list-and-reopen-a-character).

Resolve the minimum aggregate, initialization, content-format, evaluation and Character persistence contracts as part of F01; they are not moved into F00. Preserve the shared Character root, validated Ruleset-owned composition, pinned content and aggregate-wide Unit of Work described in the specification. Exercise domain invariants without EF and verify persisted aggregate state survives reopening.

### F02: Revise a character without losing work

**User story:** As a player, I want edits, interruptions and concurrent tabs to have predictable outcomes, so that my latest decisions are not silently lost.

**Scope:** autosave and calculation status; stale-response protection; conflicting-edit detection; temporary disconnection handling; accepted work surviving browser closure; recovery or explicit failure after server interruption; authenticated SignalR notifications for status and cross-tab revision changes. HTTP/OpenAPI remains authoritative for edits and reads; reconnecting clients refetch the latest saved revision.

**Done when:** focused browser/integration scenarios demonstrate retained unsaved input, no silent overwrite, explicit pending/result/failure, and no lost accepted operation. Rejected edits leave authoritative state unchanged.

**Depends on:** F01.

**Acceptance examples:** [reliable Character edits](./specifications/BEHAVIOR.md#reliable-character-edits).

### F03: Choose how to generate ability scores

**User story:** As a player, I want to use standard array, point buy, application rolls or physical dice results, so that the character matches my table's generation method.

**Scope:** the supported generation methods, allocation and validation, persistent generated rolls, effective scores, maximums, modifiers and inspectable sources.

**Done when:** each method produces independently verified values; recalculation and reopening do not reroll scores; invalid input is explained; absent-input fallback remains distinguishable from a required missing answer.

**Depends on:** F01.

**Acceptance examples:** [ability-score generation](./specifications/BEHAVIOR.md#choose-an-ability-score-generation-method).

### F03-a: Start with assigned ability scores

**User story:** As a player, I want supported generation methods to begin with editable assignments, so that getting started does not require assigning all six scores manually.

**Scope:** initialize new Characters with standard-array values in displayed ability order; initialize confirmed standard-array/application-roll switches and rerolls with the method's values in that order; start point buy at six 8s; keep physical totals unassigned. These are saved inputs, separate from origin or progression increases.

**Done when:** initial values and point accounting are independently verified; assignments remain editable; reopening, recalculation and same-method requests do not overwrite saved intent; cancellation changes nothing; retained rolls and idempotent rerolls retain F03's guarantees.

**Depends on:** F03.

**Acceptance examples:** [ability-score generation](./specifications/BEHAVIOR.md#choose-an-ability-score-generation-method).

### F04: Choose an origin and navigate the build

**User story:** As a player, I want to explore species, backgrounds and available build decisions with clear descriptions and prerequisites, so that I can make informed choices.

**Scope:** expand origin content beyond the reference build; the guided Concept, Origin, Class, Abilities, Equipment and Review flow; contextual full-description panel; search/filtering; source restrictions; Ruleset-provided options; completion status; retained dormant and invalid choices.

**Done when:** changing an origin revalidates dependent answers without silently applying invalid benefits or deleting intent. Optional details and unclaimed equipment do not block build completion; unresolved calculations remain separately visible. Mechanical non-Element choices are supported when required; flavor-only suggestion lists remain deferred.

**Depends on:** F01.

**Acceptance examples:** [guided Character building](./specifications/BEHAVIOR.md#guided-character-building).

### F05: Advance a Fighter and revisit earlier decisions

**User story:** As a Fighter player, I want to change levels and make the required progression decisions, so that I can build beyond level 1 without recreating my character.

**Scope:** Fighter levels 1-20, relevant SRD subclass progression, feats and ability improvements, fixed/rolled hit-point gains including physical rolls, and class-context decisions. Introduce the minimum shared advancement contracts through this concrete journey.

**Done when:** intermediate and level-20 builds have verified results; per-level hit-point results survive edits and reopening; reducing and restoring levels preserves and revalidates the appropriate decisions.

**Depends on:** F02, F03, F04.

**Acceptance examples:** [retaining temporarily unavailable Choices](./specifications/BEHAVIOR.md#preserve-a-temporarily-unavailable-choice) and [recalculating after removing the first class](./specifications/BEHAVIOR.md#recalculate-after-removing-the-first-class).

### F05-v2: Generalize class progression

**User story:** As a player and content author, I want class advancement to use reusable Element composition and Ruleset mechanics, so that another class using supported mechanics can be added as content without Fighter-specific implementation.

**Scope:** consolidate the current supported content in a v2 pack; replace Fighter-specific progression declarations and behavior with generic occurrence-based progression, matching, Grants, Selections and Requirements; integrate the D&D hit-point mechanic into shared evaluation; preserve supported Fighter and Champion journeys. The final story adds a bounded single-class Barbarian progression as content only, including hit points and representative level-gated choices or features. It does not claim full Barbarian support.

**Done when:** current-increment Fighter behavior is preserved; the player selects a level and required gain decisions, saves and reopens, and can lower and restore levels without losing or rerolling intent. The completed shared implementation loads and evaluates the final Barbarian content without a new class-specific implementation, registration, configuration or generic-engine change. Match preview, ancestry-based progression context and unresolved inputs follow the [content contracts](./specifications/CONTENT-AND-COMPUTATION.md). Verify both class journeys, invalid declarations and retained decisions.

**Excludes:** multiclass creation, full Barbarian mechanics or subclass coverage, companion management and a complete content-authoring UI. Existing first-release targets remain unchanged. Apply the [prototype compatibility policy](./development/PROTOTYPING.md#content-and-schema-compatibility); do not silently reset, overwrite or repin saved data.

**Depends on:** F05.

**Acceptance examples:** [Selection matching and preview](./specifications/BEHAVIOR.md#compose-and-preview-selection-matches), [progression and hit-point gains](./specifications/BEHAVIOR.md#resolve-progression-and-hit-point-gains) and [retained Choices](./specifications/BEHAVIOR.md#preserve-a-temporarily-unavailable-choice).

### F06: Manage ordinary possessions and equipment

**User story:** As a player, I want to add, equip and remove items and correct starting-equipment claims, so that my sheet reflects what my character actually possesses and uses.

**Scope:** ordinary SRD equipment, quantities, direct item acquisition, currency adjustment, armor/shield/hand allocations, attack profiles, compatible ammunition, and starting-equipment correction previews and confirmation.

**Done when:** ownership and equipment intent remain distinct; conflicts are explained without arbitrary winners; AC and attacks reflect eligible equipment; claims never duplicate possessions; unsafe corrections are blocked rather than recreating missing items or money.

**Depends on:** F02.

### F07: Build the first spellcaster

**User story:** As a Wizard player, I want to learn and prepare spells and see my casting statistics, so that I can build a usable low-level spellcaster.

**Scope:** Wizard levels 1-5; composable spell properties; spellbook acquisition, learning and preparation; cantrips; casting ability, attack bonus, save DC and slot/preparation capacities; searchable spell choices and relevant spell details.

**Done when:** representative builds at levels 1 and 5 save/reopen with verified casting values and valid spell decisions. Spellbook membership and preparation are distinct; displaying spell slots does not spend them.

**Depends on:** F05.

### F08: Build a prepared divine spellcaster

**User story:** As a Cleric player, I want to build and advance my character using its preparation and always-prepared rules, so that its spell choices and class benefits are correct.

**Scope:** Cleric levels 1-20, relevant SRD subclass features and source-specific preparation permissions. Reuse shared spell/advancement contracts rather than introducing a second engine.

**Done when:** representative intermediate and level-20 journeys verify preparation, always-prepared entries, casting statistics and persistent class effects without transferring permissions between spell sources.

**Depends on:** F07.

### F09: Support arcane progression and Pact Magic

**User story:** As a Wizard, Sorcerer or Warlock player, I want the builder to respect my class's distinct progression and spell-access rules, so that superficially similar spellcasters do not behave identically.

**Scope:** complete these classes through level 20; relevant SRD subclasses; supported spell learning/replacement; Sorcerer and Warlock choices; Pact Magic capacities; source-specific casting permissions and feature reminders.

**Done when:** each class has a valid verified level-20 journey and focused replacement/capacity cases. Undoing a supported replacement restores its original entry; unresolved replacement targets are not silently reassigned.

**Depends on:** F07.

### F10: Build the other martial classes

**User story:** As a Barbarian, Monk or Rogue player, I want my class choices, training and persistent capabilities represented correctly, so that I am not limited to Fighter.

**Scope:** these classes at levels 1-20, relevant SRD subclasses and choices, training/Expertise, applicable AC alternatives, attacks and resource-capacity reminders.

**Done when:** each class has a verified level-20 journey and relevant intermediate checks. Situational effects remain accurately qualified reminders where execution is deferred; a description is not substituted for a required persistent mechanic.

**Depends on:** F05, F06.

### F11: Complete the remaining class journeys

**User story:** As a Bard, Druid, Paladin or Ranger player, I want my combination of class features and spellcasting to work together, so that all SRD classes are genuinely supported.

**Scope:** these classes at levels 1-20, relevant SRD subclasses, spell access and preparation, class-specific choices and persistent benefits. Companion-related features retain accurate reminders without adding standalone companion management.

**Done when:** each class has a verified level-20 journey and focused checks for its differing progression and choices. Refinement must identify any feature that needs its own narrower slice before claiming class completeness.

**Depends on:** F06, F08, F09.

### F12: Create higher-level and multiclass characters

**User story:** As a player joining an ongoing game, I want to create directly at my starting level and specify multiclass advancement order, so that I do not have to simulate a campaign's play history.

**Scope:** direct creation at supported levels, ordered class entries, prerequisites and optional-rule settings, first-class benefits, advancement-bound spell decisions and multiclass casting capacities.

**Done when:** representative higher-level single-class and multiclass builds save/reopen with verified results. Removing the first class promotes the next appropriately, retains affected decisions and does not recreate starting possessions. Character Level and Class Level are never substituted for each other implicitly.

**Depends on:** F05, F08, F09, F10, F11.

### F13: Understand movement, senses and defenses

**User story:** As a player, I want my character's movement, senses and defenses summarized with their conditions and sources, so that important capabilities are not buried in prose.

**Scope:** complete the relevant SRD movement modes, sense ranges, damage and condition defenses, conditional qualifications and source inspection. Earlier class/origin slices introduce any of these mechanics they already require; this slice completes the combined presentation and interactions.

**Done when:** overlapping and conditional sources have verified outcomes without invented combination policies or unconditional claims. An original content-defined sense using supported semantics works without adding a generic-core enumeration member.

**Depends on:** F04, F06.

### F14: Equip magic items and manage attunement

**User story:** As a player, I want to add relevant magic items and understand their equipment and attunement requirements, so that eligible benefits apply to the correct physical items.

**Scope:** relevant SRD magic items, attunement intent/cost/capacity, item-specific benefits, and supported ordered Item Decorator compositions with provenance.

**Done when:** over-capacity and ineligible intent are retained and explained; unrelated eligible benefits remain active; zero-cost bonds follow their contract; incompatible new compositions fail atomically; unresolved existing compositions do not silently activate bare-base mechanics.

**Depends on:** F06, F07, F13. Extend source-specific spell access where required by items rather than treating an item spell as an ordinary class spell.

### F15: Read contextual feature reminders

**User story:** As a player, I want concise sheet reminders to reflect my level, choices and item context, so that I can use the sheet without repeatedly rereading full rules.

**Scope:** complete Markdown presentation, related-Element links and sidebars; multiple entries per occurrence; numeric/text replacements in names, descriptions and action/usage/recovery labels; ordered variants; entry/text hiding; local presentation diagnostics.

**Done when:** the agreed presentation scenarios pass in the on-screen sheet, including multiclass and repeated-origin cases. Hiding never changes mechanics, substitutions do not execute markup, and full descriptions remain static. Earlier slices provide the descriptions/reminders necessary for their own journeys.

**Depends on:** F04, F12, F14.

### F16: Apply identifiable numeric adjustments

**User story:** As a player, I want to record a numeric bonus or override while still seeing the rules-derived result, so that agreed table adjustments remain transparent.

**Scope:** supported stable Character and item/profile targets; user bonuses and final-value overrides; validation; source inspection; dormant adjustments when a target disappears.

**Done when:** overrides and bonuses follow the agreed precedence; invalid new adjustments are rejected; target replacement does not inherit another target's adjustment; an adjustment does not make an ineligible item or attack valid.

**Depends on:** F06, F07.

### F17: Maintain a personal collection and portraits

**User story:** As a player, I want to recognize, reopen and organize my play-ready characters through their details and portraits, so that my collection is useful between sessions.

**Scope:** extend the baseline collection with permanent character deletion and confirmation, duplicate-name support, optional concept/backstory/appearance/notes, expected resume destinations, pack/default portraits and private reusable uploads. Folders and custom collection groups remain deferred.

**Done when:** another account, including the default admin, cannot access private characters or uploads. Sign-out permits safe account switching; deleting a character retains its uploaded portrait; deleting an in-use portrait is blocked with an explanation.

**Depends on:** F02, F04.

### F18: Export a usable PDF sheet

**User story:** As a player, I want a readable downloadable character sheet, so that I can bring my character to a table without relying on the live builder.

**Scope:** one standard 5e5 layout, portrait, calculated values, concise abilities, equipment and spell information; continuation pages; incomplete-state indicators; consistent presentation bindings and current-result export.

**Done when:** representative long martial, spellcasting and multiclass sheets omit no relevant entries, do not export pending/stale results as current, and preserve the meaning of browser reminders. Optional long-form backstory is not included in the standard PDF.

**Depends on:** F12, F14, F15, F16, F17.

### F19: Keep characters consistent with content fixes

**User story:** As a player, I want content corrections to update my character coherently and explain resulting issues, so that corrected prose and calculations do not disagree.

**Scope:** local provider retention and attribution; explicit reference/conflict diagnostics; and compatible dependency inclusion and replacement/append behavior through controlled internal packs. Content-version updates, stable-identity migration, retained decisions across updates and fix notifications are future release-contract work, not prototype prerequisites.

**Prototype checkpoint:** current content resolves consistently for mechanics and presentation, reports unresolved references or conflicts rather than a success-shaped partial result, and obtained content remains available when its provider is temporarily unavailable. This checkpoint does not complete F19 or claim content-update migration.

**Depends on:** F02, F04, F15.

**Decision gate:** resolve replacement/append contracts before implementing those parts. Resolve fix classification, migration and compatibility under the release contract before implementing update behavior. This slice does not introduce player imports, marketplace workflows or a multiple-pack selection UI into the first release; eventual capabilities remain scoped by [SPECIFICATION.md](./specifications/SPECIFICATION.md#content-distribution).

### F20: Operate the builder safely on a private network

**User story:** As the operator, I want to start, protect, back up and restore the application, so that players can depend on their characters and portraits remaining available.

**Scope:** documented operator setup, private-network HTTPS and certificates, configured account secrets, database/storage isolation, safe logs, persistent startup, and database/portrait backup and restore.

**Done when:** the documented startup and recovery procedures work on persistent data, including restoring a saved character and its portrait; unauthorized access is rejected and private text/credentials are absent from ordinary diagnostics.

**Depends on:** F02, F17.

**Exposure rule:** earlier slices remain localhost-only unless the applicable private-network protections are already in place. Security controls are required before exposure, not deferred until this feature is marked complete.

## Release gates

Before calling the epic complete:

1. **SRD coverage:** the traceable inventory accounts for every relevant SRD 5.2.1 character-building option and mechanic, including cross-feature interactions. Populate it throughout delivery, not as an unplanned end-of-project content dump.
2. **All classes:** at least one valid browser-driven level-20 build per SRD class has independently checked key results. Focused rules tests cover representative intermediate levels, multiclassing, alternative choices, source-specific spells, equipment and invalid/unresolved cases.
3. **Real application:** critical journeys use actual content loading, application workflows and isolated persistent test data. Selected journeys use Reqnroll with C# Playwright; mocks or snapshots alone do not establish correctness.
4. **Composable design:** focused domain tests enforce aggregate invariants without persistence or DI. The synthetic Ruleset and original internal homebrew pack exercise independent module registration and reuse of supported mechanics without accidental D&D assumptions.
5. **Dependable state:** save/reopen, restart, conflicts, temporary disconnects, accepted-work recovery and idempotent equipment claims retain their agreed behavior across the combined product.
6. **Usable output:** on-screen and PDF sheets distinguish missing decisions, unresolved calculations and local presentation problems, retain source inspection, and do not silently omit long-character entries.
7. **Accessible browser experience:** keyboard navigation, labels, meaningful status announcements, light/dark themes and large-choice search work across the initial desktop experience. Chrome and Edge remain targets; initial Chromium automation does not claim installed-browser verification, which remains deferred.
8. **Operational readiness:** F20's documented restore has been exercised for current-increment data; accounts and assets remain isolated; HTTPS is configured for other-device access and startup exposes failures. The [prototype compatibility policy](./development/PROTOTYPING.md#content-and-schema-compatibility) applies to older schemas and data; no unscoped reset is authorized.
9. **Scope honesty:** situational reminders are not advertised as executed actions, and unsupported options or mechanics are not presented as complete. Explicitly open contracts needed by shipped features have been resolved and documented.
10. **HTTP migration:** retained API routes use Minimal APIs, with FastEndpoints registrations and dependencies removed. Security, request validation, OpenAPI and endpoint integration checks remain effective.

## Later product epics

These are directions, not scheduled first-release slices or newly approved requirements:

- Content-authoring and private homebrew workflows, including eventual legacy Aurora XML conversion.
- Additional supported Rulesets, using independent modules; Daggerheart remains an example rather than a committed next game.
- Per-Character Requirement Overrides, such as a DM-permitted exception to a prerequisite; authority and lifecycle are deferred.
- Play-time resources, rests, effects and other explicitly selected gameplay assistance.
- Campaigns, companions and broader TTRPG management.
- Real-time campaign/room broadcasts and DM-triggered notifications, using SignalR after campaign membership and broadcast authorization are designed. These are not part of the first release.
- Marketplace and standalone compendium experiences, only after their separate scope and design are agreed.

Other deferred items, including editable character transfer, duplication, offline editing and alternate sheet templates, retain their status in [SPECIFICATION.md](./specifications/SPECIFICATION.md). None is a hidden completion condition for this epic.
