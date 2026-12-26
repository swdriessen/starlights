---
name: starlights-ui-design
description: Use when designing, implementing, reviewing or refining the Starlights landing page and its reusable landing components.
---

# Starlights landing-page design

## Workflow

1. Read [verified product facts](../../../PRODUCT.md) and the
   [landing design system](../../../DESIGN.md).
2. Inspect the affected route, shared `ui-framework` components, semantic
   theme tokens and responsive behavior before editing.
3. Use shadcn primitives and semantic design-system components first, then
   Tailwind CSS utilities. Add custom CSS only for behavior or visual details
   that neither the shadcn/ui primitives nor Tailwind can express cleanly.
4. Promote genuinely reusable landing components into `ui-framework` and use
   only public package exports. Use the showcase app as the local development
   and documentation demo for those components.
5. Use the existing landing components and public `ui-framework` exports.
   Keep product claims within `PRODUCT.md`; distinguish development focus from
   shipped capability.
6. Use only artwork whose reuse is explicitly approved. Treat prototype,
   generated and personal images as unavailable until their rights are
   verified.
7. Check desktop and mobile layouts, keyboard focus, reduced motion and
   browser errors. Report any check or required asset that is unavailable.

The Starlights charcoal-and-gold palette is the only supported direction.
Map its values to semantic destination tokens rather than hard-coding colors
in components.
