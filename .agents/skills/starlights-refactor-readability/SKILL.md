---
name: starlights-refactor-readability
description: 'Refactor selected or explicitly scoped code purely for human readability. Use for readability-only cleanup: simplifying logic, improving names, and removing unnecessary abstractions without changing behavior.'
---

# Refactor for human readability

Follow [repository instructions](../../../AGENTS.md) and
[local workflow](../../../docs/agentic-workflow/LOCAL-WORKFLOW.md).
For C#, use `csharp-refactoring` and the
[C# standard](../../../docs/standards/CSHARP.md).

1. **Scope:** Use the requested code, selection or named files. Read surrounding
   code and relevant callers before editing. Ask if the scope is unclear;
   preserve unrelated work.
2. **Simplify:** Refactor purely for human readability. Simplify logic, improve
   variable names and remove unnecessary abstractions. Prefer clear, direct
   code; extract only meaningful responsibilities.
3. **Preserve:** Keep behavior, contracts, error semantics, evaluation order and
   side effects unchanged. Preserve runtime and serialized names when renaming
   code. Defer changes that require a behavior or contract decision.
4. **Verify:** Review the complete scoped diff and run focused checks covering
   the changed code under the [testing standard](../../../docs/standards/TESTING.md).
   Fix regressions caused by the refactor; report unresolved verification.
5. **Report:** Briefly explain the readability improvements and actual check
   results. If the code is already clear, explain why no change is needed.
