---
name: starlights-documentation-writer
description: 'Write, review or restructure Starlights documentation using its target documentation structure, explicit requirement wording and shared vocabulary. Use for specifications, engineering standards, prototype policies, references, READMEs, GLOSSARY.md, AGENTS.md, agent definitions and skill instructions, including documentation migrations, TOCs, terminology and link maintenance. Excludes ordinary code comments and XML API documentation.'
---

# Write Starlights documentation

## Contents

- [Workflow](#workflow)
- [Document ownership and target layout](#document-ownership-and-target-layout)
- [Requirement wording](#requirement-wording)
- [Document conventions](#document-conventions)
- [Agent-facing documents](#agent-facing-documents)
- [Safe migration and validation](#safe-migration-and-validation)

## Workflow

1. **Establish authority:** Read the request, applicable `AGENTS.md` files and
   the owning documents. Distinguish approved requirements, verified current
   behavior, proposals and historical evidence. A wording cleanup is not
   permission to change product behavior, delivery guarantees or review gates.
2. **Choose the owner:** Use the target layout below. Inspect the current tree
   before choosing a destination; some documents may still be in `docs/guidance`.
   A request to author a document does not authorize moving its entire category.
   For an authorized restructuring, identify the bounded source/destination map
   and dependent links before moving anything.
3. **Write once:** Put each rule in one authoritative document. Keep routing
   pointers at entry points, task procedures in skills, and role boundaries in
   agent definitions. Preserve exceptions, qualifiers and compatibility scope
   when extracting or strengthening language.
4. **Validate and report:** Apply the checks below. Report authored/moved files,
   changed policy versus unchanged wording, executed checks and unresolved
   links or decisions. A written standard is not automated enforcement or
   proof that existing implementation complies.

## Document ownership and target layout

This is the requester-approved target organization, not a claim that the
repository has already migrated. Resolve actual paths before linking.

| Location | Owns |
| --- | --- |
| `docs/specifications/` | Product outcomes, observable behavior and stable domain/content contracts: what the product must do. |
| `docs/standards/` | Engineering requirements: architecture, C#, testing, integration testing and UI design. |
| `docs/agentic-workflow/` | Agent operating procedures: permissions, assignments, review gates, specification authoring and handoff. |
| `docs/development/PROTOTYPING.md` | Temporary prototype-phase exceptions, their scope and release-transition conditions. |
| `docs/reference/` | Verified implementation details, API/operational references and explanations, not a second source of normative policy. |
| `docs/ROADMAP.md` | Delivery scope and concise current status. |
| `progress/` | Snapshot-specific execution and verification evidence. |
| `assets/retrospectives/` | Historical observations and improvement proposals, not active instructions. |

For migration mappings and document-specific ownership, read
[the document map](references/document-map.md). Keep specifications separate
from engineering standards and agent workflow even when they discuss the same
feature. Link the relevant owner rather than copying its rules.

## Requirement wording

- Use **must** / **must not** for binding requirements or prohibitions,
  **should** for recommendations that permit justified alternatives, and
  **may** for genuine options. Use ordinary case rather than repeated
  uppercase MUST/ALWAYS/NEVER.
- Establish mandatory scope explicitly in engineering standards, for example:
  "These requirements apply to new and changed code. Existing deviations are
  migration work, not precedent." State applicable exception authority by
  reference to the existing approval process; invent no new approver or gate.
- Name mandatory documents as standards or requirements; use "guidance" for
  genuinely advisory material. Preserve an existing path until its migration
  is authorized and update dependents when renaming it.
- Reserve **prefer**, **consider**, **try to**, **ideally** and **where
  appropriate** for actual discretion. Replace ambiguous qualifiers with the
  triggering condition, actor and required outcome. Preserve a recommendation
  as **should** unless the requester or authoritative policy makes it binding.
- Avoid **just**, **simply**, **obviously**, **easy** and **trivial** when they
  minimize effort or hide prerequisites. Replace unsupported **robust**,
  **seamless**, **secure**, **production-ready**, **best practice**, **always**
  and **never** claims with concrete scope, behavior, evidence or limits.
  These are precision rules, not a ban on quoting or accurately using a word.
- Describe the approved target normatively and current behavior factually.
  Label proposals, unknowns, deferred work and unexecuted checks. Preserve the
  prototype policy's narrow compatibility exceptions; "older saves need not
  work" is not authority to delete data or waive unrelated API/content contracts.

## Document conventions

- Use one descriptive H1 and a logical heading hierarchy. Preserve existing
  TOCs. Add a linked TOC to documents with at least 100 lines or six content
  sections, and to all engineering standards, including documents still under
  `docs/guidance`. Include nested sections, omit the TOC's own heading and
  check actual Markdown anchors, including punctuation and duplicate headings.
  Short routing READMEs, agents and skills need no empty TOC.
- Use relative links in Markdown files, resolved from the final destination.
  Use repository paths rather than personal absolute paths, private logs or
  machine-specific prerequisites. Update inbound links and fragments after
  heading or file moves. Keep examples executable for the stated shell.
- Use [GLOSSARY.md](../../../GLOSSARY.md) for shared domain language and its
  explicit avoided terms. Preserve distinctions such as Owner versus player,
  Selection versus Choice, and Build Completion versus Sheet Readiness.
  Invoke `domain-modeling` when defining or changing domain terminology;
  renaming a concept in prose alone does not settle a domain-model change.
- A README introduces its directory's purpose, audience, useful setup/usage
  and navigation. The root README serves users/contributors; `docs/README.md`
  indexes documentation; a package README covers its public use and local
  operations. Include only relevant sections, not a universal template.
- Verify commands, scripts and implementation claims against local sources.
  Link canonical commands instead of duplicating volatile versions or output.
  Use applicable skills before documenting .NET test commands or other
  specialist-owned procedures. Keep status/evidence out of stable contracts.

## Agent-facing documents

For `AGENTS.md`, agent definitions, skills or documents they direct agents to
consume, use `writing-for-agents`; for skill creation or behavior changes,
also use `skill-creator`. Preserve existing skill frontmatter identities and
supported agent metadata; prefix new repository-authored names `starlights-`.

- `AGENTS.md` routes applicable tasks and records essential cross-cutting
  constraints. Nested files cover their own subtree rather than repeat the root.
- Agent definitions identify role, tool/permission boundaries, responsibilities
  and handoffs. Skills describe a triggered procedure with checkable completion
  criteria and references. Neither expands runtime permissions or approves
  its own work.
- Keep detailed policy in its owning document and point to it with a clear
  trigger. Preserve selective requirements review and independent architecture
  and QA gates; documentation edits do not waive them.
- Historical records retain their original observations and verdicts. If a
  permitted link-only repair is needed, preserve the surrounding evidence.
  Report inaccessible or frozen records instead of silently rewriting history.

## Safe migration and validation

For authorized migrations, inventory source files, owners, inbound/outbound
links, heading fragments and applicable routing pointers first. Move content
without silently changing requirements, resolve relative paths from the new
location, and update discoverability through READMEs and `AGENTS.md`.
Consolidate duplicates only when meaning, exceptions and ownership match.
Leave unrelated documents and code unchanged; remove an obsolete page only
after its useful content and references are accounted for.

Check changed local link targets, fragments, TOC coverage/order, heading
hierarchy, frontmatter where applicable, terminology and policy consistency.
For pure documentation changes, use documentation checks rather than builds
or product tests unless a documented command or executable example changed
and requires verification. Structural checks do not prove agent compliance.
Report missing validation and recommend an applicable automated check only
where it can enforce a concrete invariant.
