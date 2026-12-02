---
agent: agent
description: Implement or update ASP.NET Core Minimal API endpoints in the Starlights modular monolith.
model: GPT-5.2
---

# Implement / Update API Endpoint (Starlights)

## Task

Implement the requested HTTP behavior in its owning module using ASP.NET Core
Minimal APIs for new and replaced endpoints.

## Establish scope

1. Follow [repository instructions](../../AGENTS.md), including the applicable
   specification and architecture review gates. Read the
   [C# guidance](../../docs/guidance/CSHARP-GUIDANCE.md).
2. Inspect the target module's route registration, authorization, validation,
   persistence, error handling and integration-test patterns. Read the actual
   dependency configuration rather than assuming package versions.
3. Use [dotnet-webapi](../../.agents/skills/dotnet-webapi/SKILL.md) and
   [Minimal API OpenAPI guidance](../../.agents/skills/aspnet-minimal-api-openapi/SKILL.md)
   for API mechanics, within the repository's feature and module boundaries.
   A maintenance fix to a retained FastEndpoints route need not migrate
   unrelated routes; preserve its secured contract and avoid duplicate routes.

## Implement

- Organize each API operation as a vertical feature slice in the owning module.
  Reuse its application workflows and persistence adapters; add abstractions
  only for a concrete responsibility or boundary.
- Register routes explicitly under `/api/...`, using `MapGroup()` where
  appropriate. Preserve existing route and operation identities unless the
  request authorizes changing them.
- Define request/response records where needed and return typed results with
  appropriate HTTP status codes. Use the existing Problem Details and
  validation mechanisms with clear, safe messages.
- Enforce authentication, ownership and authorization at the appropriate
  boundary. Allow anonymous access only when required. Preserve antiforgery
  protection for cookie-authenticated writes.
- Use dependency injection for required services, including `ILogger<T>` where
  appropriate. Follow the repository's structured logging and tracing policy.
- Supply OpenAPI operation names, summaries, response and error metadata.
  Update API examples and regenerate affected client contracts through the
  documented workflow; verify repeatable output.

## Verify and deliver

Extend the applicable module or application integration harness rather than
unit-testing endpoint delegates. Cover successful behavior, invalid input and
applicable domain failures, authentication and owner isolation. Check response
shape and persistence effects where relevant; keep fixtures isolated.

Follow [verification and handoff gates](../../docs/guidance/LOCAL-WORKFLOW.md#gates-and-local-delivery)
for check selection and independent acceptance. Report the implemented routes,
contract changes, executed checks and remaining blockers. A skipped or
unavailable required check is not a pass.
