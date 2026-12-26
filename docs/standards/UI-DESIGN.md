# Starlights UI design standard

## Contents

- [Design intent](#design-intent)
- [Colour and themes](#colour-and-themes)
- [Typography and components](#typography-and-components)
- [Motion, accessibility and responsive design](#motion-accessibility-and-responsive-design)
- [Imagery and provenance](#imagery-and-provenance)

This standard defines the shared visual direction for new and changed Starlights web interfaces.
It is the starting point for frontend design, not a claim that every app has
already adopted the landing-page prototype's implementation.

For surface-specific decisions and reference implementations, see:

- [Landing page: Eclipse (v4)](UI-DESIGN-LANDING.md), including the roadmap
  constellation, hero, imagery and landing-specific layout.
- [Character builder](UI-DESIGN-BUILDER.md), including the v5 mockup and the
  distinct reference-build editor.

Follow [frontend guidance](../../src/frontend/AGENTS.md) for shared component
ownership, app boundaries and theme integration. Existing implementation and
the product specifications determine current capabilities; prototype details
are not evidence that a feature is shipped.

## Design intent

Starlights is a calm, premium fantasy tool: a quiet night sky above a game
table rather than a loud marketing page. Prefer near-neutral surfaces, a soft
gold accent, generous space, thin rules and restrained motion. Let meaningful
artwork provide colour. Avoid faux-medieval fonts, parchment textures, ornate
frames, gradients on text and excessive glow.

The Character Builder is the focus. Represent other capabilities and their
status honestly; do not imply that planned or exploratory work is available.

## Colour and themes

The Eclipse prototype uses dark as its home theme, with a corresponding light
theme. Its palette uses neutral background and surface tones, primary and
muted text, hairline rules, and gold as the primary accent. Cool lilac-blue is
reserved for the roadmap's Exploring state, not a general UI accent. Use
semantic tokens rather than hard-coded component colours; preserve readable
contrast in both themes.

The [landing reference](UI-DESIGN-LANDING.md#colour) documents the prototype
tokens, theme values, contrast pairs and the limitations of their current
shadcn mapping. These tokens are scoped to the landing prototype; do not
assume they are already shared by other applications. Use the existing shared
theme provider and components when working in an app, and introduce shared
tokens only through the frontend's established ownership boundaries.

## Typography and components

The reference pairs uppercase Oswald headings with Geist body and interface
text. Its controls use crisp, small radii, thin borders and a single gold
primary action. Reuse existing shared primitives before introducing new ones;
adapt page composition and control patterns to the surface rather than
copying a landing-page layout into an application workflow. See the
[landing typography](UI-DESIGN-LANDING.md#typography) and
[builder controls](UI-DESIGN-BUILDER.md#controls-and-states) for their
specific treatments.

## Motion, accessibility and responsive design

Keep motion slow and purposeful, and provide a reduced-motion path that
exposes the final content. Support keyboard navigation and visible focus;
convey status with text or shape as well as colour. Aim for WCAG AA contrast,
use meaningful image alternatives and keep controls usable on touch screens.

Layouts should adapt to the content and the task at smaller widths. The
[landing responsive rules](UI-DESIGN-LANDING.md#responsive-behaviour) and
[builder responsive rules](UI-DESIGN-BUILDER.md#responsive) are deliberately
different.

## Imagery and provenance

The reference uses painterly, muted fantasy imagery. Prototype artwork,
including personal reference and generated images, is **not cleared for
publication**; replace or license each image before publishing. See
[landing imagery](UI-DESIGN-LANDING.md#imagery) for the existing assets and
their provenance.
