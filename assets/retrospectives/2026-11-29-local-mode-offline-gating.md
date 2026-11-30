# Local mode and offline gating

## What happened and impact

In local-005 the requester initially explicitly restricted network access and
downloads. The team respected that restriction: the T02 offline preflight and
two static follow-ups did not run builds, restores or tests. They explored
cached SDKs, resolver behavior, a local feed and offline generator paths, but
could not establish a safe full check; content/host authoring remained gated.
Record-only design work proceeded separately.

The earlier local-mode guidance also required explicit permission for any
external network access, treating dependency downloads as restricted by
default. That default made an exceptional offline workflow easy to apply to
ordinary local work. For this request the initial restriction was real; the
documented follow-ups repeated static exploration before a requester decision
to lift it. The cited history does not establish when alternatives were first
communicated to the requester.

On 2026-11-29 the requester allowed network and downloads while retaining
local Git and GitHub publication restrictions. Offline-only proof became
historical, not a passing readiness check. Actual dependency readiness, resource
ownership, checks and applicable approvals still needed assessment.

## Evidence

- [Status](../../.agent-work/local-005/status.md) records the T02 assignment,
  blocked preflight, two cache/resolver follow-ups, parallel record-only work
  and subsequent permission change.
- [Preflight](../../.agent-work/local-005/_completed/US01/readiness/offline-preflight-us01-v1.md) and
  [follow-ups](../../.agent-work/local-005/_completed/US01/readiness/offline-preflight-us01-v1-addendum-2.md)
  describe the unresolved target and dependency paths.
- [Clarification](../../.agent-work/local-005/clarification.md) preserves the
  initial restriction and its explicit supersession. These request records are
  Git-ignored working evidence, not durable archives.
- The [implicit npm restore retrospective](./2026-11-28-implicit-npm-restore.md)
  demonstrates why a genuine offline restriction still needs mixed-project
  target analysis; `.NET --no-restore` alone does not prevent npm restoration.

## Concrete improvements and candidates

- Centralize the dependency-access default and explicit offline override in
  local workflow guidance; link agents to it instead of treating local mode as
  offline. Use normal tooling and real failures when no restriction applies.
- Surface concrete options as soon as a restriction creates a blocker rather
  than repeatedly investigating unchanged offline paths. When it is lifted,
  retain the evidence and valid approvals but check actual readiness.
- Candidate overhead reduction: avoid duplicate static cache/resolver reports
  and unnecessary offline preflight after permission changes. Keep isolated
  resources, mandatory builds/tests and independent architecture and QA gates;
  these address different risks and are not removable merely for speed.
