# Architecture guidance

Apply this guidance to new and changed architecture, including agent-authored
work. The [specification](../specifications/SPECIFICATION.md) and
[content contracts](../specifications/CONTENT-AND-COMPUTATION.md) define
product and domain requirements; this document guides their implementation.

## Design and ownership

- Identify each responsibility, its owner, callers, invariants and reasons to
  change before introducing a shared contract, module dependency or Ruleset
  extension point. Keep unrelated behavior from accumulating in an
  orchestrator; a small coordinator may delegate cohesive responsibilities.
- Apply SOLID to actual variation and dependencies. Prefer focused contracts
  and cohesive implementations over a broad interface, a central switch for
  every new implementation, or an interface, project or abstraction for every
  class. File length alone is not a design criterion.
- Keep shared contracts Ruleset-neutral. Ruleset-owned implementations supply
  their own mechanics, validation and initialization through explicit
  contracts. Share behavior only when its meaning and invariants match across
  its consumers; adding content using supported mechanics must not require
  hardcoded generic-core cases.
- Keep module-owned data private. Other modules use explicit contracts or
  domain events, not direct writes to another module's tables. Keep domain
  behavior independent of HTTP, persistence and dependency injection.
- Make registration ownership, lifetimes, required dependencies, supported
  declarations and failures explicit. Missing, duplicate or ambiguous
  registrations are errors; registration order must not select a Ruleset
  silently. Runtime plugin discovery is not required.
- Preserve authoritative player intent, exact content bindings and persisted
  data. Trace production entry points and serialization, registration and
  public-contract consumers before restructuring. Separate
  behavior-preserving refactoring from new behavior or contract changes.
- Keep interfaces small enough that callers need not coordinate internal
  parsing, validation and evaluation steps. A shared module can contain
  multiple cohesive internal implementations without exposing each as a
  separate public contract.

## Independent architecture review

Before implementing a change that introduces or modifies a shared contract,
module dependency or Ruleset extension point:

1. Prepare a bounded proposal describing the problem, responsibilities,
   dependency direction, registration, compatibility risks, alternatives and
   verification. Cite the relevant existing code and requirements.
2. Obtain an independent review from `starlights-architect` in a separate
   agent execution, or from a human reviewer who did not produce the proposal
   or implement the change. The reviewer returns **approved** or **rejected**,
   with concrete findings and required changes. For local proposals, hash each
   frozen proposal before and after review and record its path and SHA-256 in
   the verdict. A changed snapshot or unavailable hash blocks approval.
3. Address rejection and obtain a new review before implementation. If no
   independent reviewer is available, stop and report the blocker; proceed
   only if the requester explicitly waives the gate.
4. Implement only the approved scope. If the design changes materially,
   obtain another review before implementing the changed design. Report the
   review outcome and verification with the delivery.

5. For risky shared-contract or persistence boundaries, plan an early,
   targeted probe of production callers, existing persisted shapes and
   compatibility/failure behavior. Independently review the resulting
   bounded implementation and its exact snapshot before downstream work
   depends on it. Route findings for repair and re-review; a probe does not
   authorize a changed design or replace the proposal gate.
6. Before QA, compare the complete integrated implementation diff with the approved proposal.
   Report every changed responsibility and public/registration/dependency
   boundary. New responsibilities or a path not covered by the proposal are
   a failed architecture check until the proposal is revised and re-approved.
   Implementation reports are inputs, not proof of stable scope; QA must inspect
   the actual integrated snapshot and exact Git commit/diff, including relevant
   staged, unstaged and untracked paths. Incremental commits and reviews never
   replace this final comparison or independent integrated QA.

The review is a process requirement, not an automated permission boundary.
Use automated architecture checks where they can reliably enforce an agreed
invariant; review remains necessary for responsibilities and domain meaning.

## Specialist coordination

Default to [local workflow guidance](./LOCAL-WORKFLOW.md). Local tickets and
reports replace remote issue/PR steps unless the requester explicitly authorizes
remote operations. Coordinate default local Git operations with Git Ops under
[local Git coordination](./LOCAL-WORKFLOW.md#local-git-coordination); requester
restrictions and runtime permissions still apply. The review and verification
gates still apply.

For new or ambiguous requirements,
[starlights-specification-author](../../.github/agents/starlights-specification-author.agent.md)
refines the request using
[specification guidance](./SPECIFICATION-GUIDANCE.md). Independent
specification review establishes the approved requirements; implementation
specialists then propose their technical design. This is separate from
independent architecture approval.

Use [starlights-orchestrator](../../.github/agents/starlights-orchestrator.agent.md)
when a request calls for coordinated specialist work. It delegates and collects
results; specialists own investigation, proposals, implementation and executed
verification. Its definition specifies routing, fresh-context briefs,
background execution, file ownership and worker reporting. Delegation does not
waive the independent architecture review gate.

For coordinated deliveries, obtain independent integrated verification from
[starlights-qa-reviewer](../../.github/agents/starlights-qa-reviewer.agent.md).
Implementation specialists retain their own testing responsibilities; QA
checks the original acceptance criteria without implementing repairs.
[starlights-git-ops](../../.github/agents/starlights-git-ops.agent.md) owns
local Git operations and authorized issues, pull requests and CI/CD operations.
Coordinate checkout changes before workers start and tie delivery decisions to
the verified change snapshot. Assigning that role does not authorize
publication, remote merging or deployment.

Git Ops assembles authorized worker branches in dependency order before QA.
Application conflict resolution belongs to the implementation specialists;
Git Ops completes the Git operation after their repairs. For shared-checkout
work, identify the combined snapshot without requiring a branch merge.
Record the integration commit and any included uncommitted changes. Hold the
snapshot stable during QA; subsequent changes require renewed verification.

Assign verification resources in every execution brief: checkout/worktree,
build-output paths, ports, database/storage fixtures, browser profile or
session, and cleanup owner as applicable. Separate worktrees do not isolate
ports, services or explicitly shared outputs. Serialize checks sharing these
resources and wait for completion and cleanup before transferring ownership.
Independent checks may run in parallel only when their resources are isolated.
For direct specialist invocation, establish exclusive or isolated resources
before executing checks; report a blocker when ownership is uncertain.
For work with applicable explicit network or download restrictions, apply the
[offline verification preflight](./LOCAL-WORKFLOW.md#offline-verification-preflight)
before implementation and the applicable expensive checks.

Agent tool lists select the capabilities needed for their roles. Check the
actual runtime inventory before relying on an agent: the specification author
needs reading/search and assigned documentation editing, but no execution or
delegation; the specification reviewer needs reading/search, its assigned
review records, local file hashing, exact-byte verdict copying and read-only PDF
extraction for assigned rules evidence; the architect needs hashing of proposal
snapshots and review records and exact-byte verdict copying. The Ruleset expert needs read-only
local PDF extraction and hashing using the pdf skill; QA needs execution and browser verification;
these reviewers may edit only their assigned local reports, not reviewed files.
Implementation and Git Ops agents need
editing/execution but no delegation; the orchestrator needs coordination, may
edit only assigned local request/status records and may execute only a read-only
UTC clock query for current transitions.
If required tools are unavailable, report the limitation
or use an allowed existing alternative. Tool filtering varies by harness:
execution can still modify files, and folder ownership and no-mutation rules
remain instructions, not filesystem security guarantees. Runtime inventory
and representative behavior must be verified separately from file metadata.
