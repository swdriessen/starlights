# Documentation

## Contents

- [Start here](#start-here)
- [Specifications](#specifications)
- [Engineering standards](#engineering-standards)
- [Architecture decisions](#architecture-decisions)
- [Implementation references](#implementation-references)
- [Agent workflow](#agent-workflow)
- [Development policy](#development-policy)

## Start here

- [Local setup](../README.md#getting-started)
- [Development and verification](reference/DEVELOPMENT.md)
- [Delivery roadmap and current status](ROADMAP.md)
- [Domain glossary](../GLOSSARY.md)
- [Historical execution and verification records](../progress/)

Specifications define target contracts; the roadmap summarizes current status.
Progress records preserve the evidence for their recorded snapshot, not a
promise that every check or limitation still describes the current checkout.

## Specifications

- [Character-building behavior examples](specifications/BEHAVIOR.md)
- [Character-building application specification](specifications/SPECIFICATION.md)
- [Character rules and computation](specifications/CHARACTER-RULES.md)
- [Content and computation contracts](specifications/CONTENT-AND-COMPUTATION.md)
- [Representative content JSON baseline](specifications/CONTENT-EXAMPLE.md)
- [F01.1 create, list and reopen contract](specifications/F01-01-CREATE-LIST-REOPEN.md)

## Engineering standards

- [Architecture standard](standards/ARCHITECTURE.md)
- [C# standard](standards/CSHARP.md)
- [Frontend organization, shared UI and API contracts](standards/FRONTEND.md)
- [Testing levels, frameworks and browser verification](standards/TESTING.md)
- [Integration testing: shared harness, reusable journeys and event verification](standards/INTEGRATION-TESTING.md)
- [BDD writing: rule statements, Gherkin steps and tags](standards/BDD-STYLE.md)
- [UI design: shared direction](standards/UI-DESIGN.md)
- [UI design: landing page](standards/UI-DESIGN-LANDING.md)
- [UI design: character builder](standards/UI-DESIGN-BUILDER.md)

## Architecture decisions

- [Typed Ruleset data and composable Character domain](adr/0001-typed-ruleset-data-and-composable-character-domain.md)
- [Ruleset and Character architecture reset baseline inventory](../progress/ruleset-architecture-reset-baseline.md)

## Implementation references

- [Local account administration, sessions and private-file operations](reference/LOCAL-OPERATIONS.md)
- [Starlights CLI](../tools/starlights-cli/README.md)
- [Performance investigations and Character build telemetry](reference/PERFORMANCE-INVESTIGATIONS.md)
- [Typed integration-test notification listeners](reference/INTEGRATION-EVENT-LISTENERS.md)
- [Ruleset content loading](reference/RULESET-CONTENT-LOADING.md)
- [Content Element anatomy and authoring guide](ruleset/README.md)
- [Content Element implementation and target direction](ruleset/IMPLEMENTATION.md)
- [Character build API and reliable edits](reference/REFERENCE-BUILD-API.md)
- [Shared UI package configuration and CLI working directory](../src/frontend/packages/ui-framework/src/README.md)
- [In-process domain event publishing and handler scopes](../src/platform/components/Starlights.Platform.Eventing.EventPublisher/README.md)
- [EF Core migration tool and helper scripts](../tools/migrations/readme.md)

## Agent workflow

- [Start or resume work: workflow overview, lifecycle and roles](agentic-workflow/README.md)
- [Agentic roadmap: workflow navigation](AGENTIC_ROADMAP.md)
- [Local workflow](agentic-workflow/LOCAL-WORKFLOW.md)
- [Specification authoring process](agentic-workflow/SPECIFICATION-PROCESS.md)
- [Workflow retrospectives: historical lessons and improvement proposals](../assets/retrospectives/)

## Development policy

- [Prototyping phase: scope, saved-Character compatibility and verification](development/PROTOTYPING.md)
