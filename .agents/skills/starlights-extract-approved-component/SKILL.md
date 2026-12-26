---
name: starlights-extract-approved-component
description: Extract a selected local demo element into the shared Starlights ui-framework and show it in the component showcase with its source comparison. Use for approved-component extraction, reusable React promotion, and pixel-and-behavior parity checks before replacing an existing implementation.
---

# Starlights approved component extraction

Turn a working demo element into a portable component, not a redesign or a DOM
snapshot. The original is the visual and behavioral reference. "Approved" names
the extracted component's destination and does not mean the user has accepted an
unverified result.

## 1. Resolve the selection and destination

- Accept an attached browser element, URL plus selector, screenshot with source
  context, or named source component. Inspect the live element and its React
  implementation; a screenshot alone cannot establish behavior or responsive rules.
- If the selection is ambiguous, ask for the element or selector before editing.
  When invoked without a target, ask what to extract rather than picking a section.
- Find the demo app that owns the selected route. Read
  [frontend guidance](../../../src/frontend/AGENTS.md), the owning app's
  `AGENTS.md`, [frontend standard](../../../docs/standards/FRONTEND.md),
  [UI design standard](../../../docs/standards/UI-DESIGN.md), dependency
  manifests, TypeScript setup, shadcn configuration and relevant styles.
- In this repository, write reusable components to
  `src/frontend/packages/ui-framework/src/components/<domain>/<component-name>.tsx`,
  with a sibling `<component-name>.css` only when existing utilities cannot express
  the behavior or visuals clearly. Use an existing domain folder such as
  `landing` or `builder`; add a descriptive domain folder only when the component
  belongs to a distinct shared surface.
- Export the component and its public types from
  `src/frontend/packages/ui-framework/src/index.ts`. Consumer code must import
  through the `ui-framework` package, never through implementation files.
- Add a showcase page or route in `src/frontend/apps/showcase/src/pages/` and
  register it in `src/frontend/apps/showcase/src/App.tsx` using the existing
  navigation and `ComponentPage` patterns. Reuse a dedicated page file when the
  component needs substantial usage or props documentation.
- Ask before writing to a project outside this repository or replacing an existing
  implementation outside `ui-framework`.
- Identify the smallest meaningful component boundary matching the selection.
  A selected card is not permission to extract its whole carousel or page.

Done when the target, owning app, ui-framework path, public export, showcase
route and extraction boundary are known.

## 2. Establish the baseline

- Use the `starlights-ui-design` skill for product context and `shadcn` for component
  APIs, composition, and the project's primitive library. Preserve the selected
  design where it differs from general guidance; flag conflicts instead of polishing.
- Inspect nearby implementations before introducing helpers or dependencies.
- Inspect `packages/ui-framework/src/components/`, public exports, shared theme
  providers, semantic tokens and existing primitive dependencies before creating
  a new abstraction.
- Record the original's geometry, artwork crop, typography, colors, radii, borders,
  shadows, spacing, responsive layout, and interactive states. Trace inherited
  styles, variables, ancestor selectors, and required providers.
- Trace state-specific overrides and motion code, not just the resting layout:
  include clipped versus full-bleed artwork, transition timing and interruption,
  and tooltip styling and behavior when its portal leaves the component subtree.
- Capture a desktop and narrow-screen baseline. For a stateful selection, record
  representative content and transitions, including incoming and outgoing states.
  Keep evidence in session storage rather than adding baseline files to app source.

Done when there is enough source and browser evidence to compare the extraction
against the original, including the styles it inherits.

## 3. Implement a portable React component

### Public API and ownership

- Follow the app's naming, export, and formatting conventions. Use a descriptive
  component name and file name, not a route/version-specific name.
- Expose a typed props interface for meaningful data, actions, and supported
  variants. Keep demo fixtures and random generation outside the approved component.
  Prefer the smallest useful API over a universal renderer or speculative options.
- Keep state at the appropriate owner. Use props/callbacks for app-owned selection
  or navigation and internal state for local presentation such as an open tooltip.
  Preserve existing behavior without duplicating independent sources of truth.
- Reuse installed shadcn components and their variants. Compose their accessible
  primitives rather than rebuilding buttons, avatars, tooltips, or overlays.
  Inspect `packages/ui-framework/src/components/ui/` and existing package
  documentation before adding anything.
- Follow the project's alias and React ref conventions. Forward appropriate DOM
  props and merge `className` with the existing `cn` helper when customization is
  part of the component's API. Preserve type safety without broad casts.
- Generate internal IDs with `useId`; make intentional external anchors explicit.
  Each instance needs unique label, tooltip, control, and description relationships.

### Styling and dependencies

- Keep styling self-contained: use shadcn variants, semantic theme tokens, and
  local layout classes. Add a scoped sibling stylesheet only for behavior or
  visuals that cannot be expressed clearly with existing utilities.
- Port inherited styles deliberately. The approved component should render
  correctly without demo-only `.app`, route attributes, global element selectors,
  the appearance panel, or unrelated page CSS.
- Map source colors onto the target app's semantic tokens. If additional tokens
  are needed to preserve the design, scope and document them; do not silently
  change the selected appearance or overwrite the app's global theme.
- Accept asset URLs as props or composition slots rather than importing a demo's
  fictional portraits or artwork into the approved component. Pass the original
  assets from the comparison call site. For components using images, expose an
  optional typed `imagePosition` per image or image item for horizontal and vertical
  positioning, using CSS `object-position` or `background-position` as appropriate.
  Apply it to every visible copy of the image; when omitted, preserve the original
  crop. Preserve layout, alt and loading behavior without requiring image dimensions
  when CSS already reserves the space. Prototype assets are not cleared for publication.
- Make required providers and primitive dependencies explicit. Reuse an existing
  provider at the integration point. App theming uses the shared `ThemeProvider`
  and `useTheme` exports; do not introduce an app-local theme system.
- Keep keyboard focus, touch behavior, disabled states, reduced motion, and
  accessible names intact. Decorative layers should not intercept interaction.

Done when the component has a clear typed API and public export, with no
demo-only styles, fixtures, application state or direct implementation imports.

## 4. Render in the showcase, then compare

- Add the extracted component to the showcase before changing any existing
  implementation elsewhere. Render it with representative data and the declared
  public props, assets and theme. The showcase instance must be the real
  `ui-framework` export, not a showcase-local copy or app-specific wrapper.
- Leave the original rendered element and its implementation intact during
  extraction. When the source app supports a side-by-side comparison, add the
  extracted instance directly below the original in normal page flow. Do not
  replace the original or merely render the old implementation twice.
- Match the original's parent width and layout constraints. If the selection is a
  grid child, recreate only the necessary comparison wrapper so the extracted
  child is the same size, not stretched to the page width.
- Feed both instances the same content, assets, variant choices, and initial
  state. Reuse the already-generated fixture for randomized parties or other
  volatile data; do not generate a second random sample.
- Keep interactions independent where practical so each version can be exercised.
  If the original is controlled, use separate comparison state initialized to the
  same value. Appearance changes should affect both consistently.
- Use unique anchors and accessible relationships in the duplicate. Route internal
  links to the intended instance without creating duplicate page IDs.
- Any "Extracted component" comparison label belongs outside the measured element.
  Keep it visually unobtrusive and outside the approved component's API.
- Limit original-source changes to the comparison integration and unavoidable
  shared-data wiring. Preserve original markup, styling, and behavior.

Done when the showcase renders the genuine exported component and, where the
source app is retained for comparison, the original and extracted instances are
both visible, directly comparable and free of ID collisions or shared-state
surprises.

## 5. Verify parity and portability

- Run the smallest existing type-check/build and lint commands covering the change.
  Add focused behavior tests to an existing test seam where appropriate.
- Compare both instances at the same viewport, dimensions, data, palette, and state.
  Check desktop and mobile together; include supported variants affected by
  extracted styles. Wait for fonts and assets to load before comparing.
- Compare geometry numerically where possible, targeting differences of at most
  1 CSS pixel in matching boxes. Inspect screenshots at matching crops and scales;
  investigate differences in borders, text wrapping, artwork, and optical alignment.
  Equal bounds alone do not prove an identical rendering.
- For image components, check the original crop when `imagePosition` is omitted
  and a non-centered value on both axes, including repeated image layers and
  relevant carousel states and viewport sizes.
- Exercise real interactions on each instance: hover, keyboard focus and
  activation, touch where supported, dismissal, and selection/navigation.
  Check console errors, duplicate IDs, clipping, and horizontal overflow.
- For animated selections, inspect intermediate frames in both directions and
  interrupted navigation. Confirm actual running animations and reduced-motion
  behavior; settled screenshots and equal bounds alone miss missing motion and jitter.
- Compare preview artwork clipping and tooltip content, colors and dismissal
  against the original in hover, focus and touch states. Check computed styles
  on the portaled popup as well as the trigger, since ancestor tokens may not
  follow it. Repeat for affected variants and narrow layouts.
- Test independence from demo ancestors and styles in an isolated render or
  temporary browser check that retains only the declared theme and dependencies.
  Remove temporary harnesses afterward; keep the requested on-page comparison.
- If checks expose a mismatch, fix the extracted component, not the original
  reference. If a necessary token, provider, asset, or browser capability is
  unavailable, report the exact limitation rather than claiming identity.
- Run the smallest existing checks covering `ui-framework` and the showcase:
  from `src/frontend`, use `npm run build -w packages/ui-framework`,
  `npm run build -w apps/showcase`, and the relevant workspace lint/typecheck
  scripts for the changed package and app. Use the repository's frontend test
  command only when a focused test or browser journey is required.
- Do not replace an existing implementation in another app until the extracted
  component renders correctly in the showcase and parity has passed for the
  affected states. Replacement requires a separate explicit request or an
  already-approved replacement scope; do not infer approval from extraction.

Done when the comparison matches the observed original in the checked states,
the component's required dependencies are known, and checks have passed or their
limits are explicit. Report unchecked states and known differences rather than
claiming parity from build success or geometry alone. Leave the comparison in
place for the user's review.

## Handoff

Report concisely:

- The ui-framework component path, public export and showcase route.
- Whether a side-by-side comparison remains in the source app and where.
- The public props and required shadcn primitives, providers, tokens, assets or stylesheet.
- Visual/behavioral checks performed and any remaining differences.
- Whether an existing implementation was replaced. If replacement was not
  requested or is not yet verified, state that it remains unchanged.

Keep the source implementation intact until the requested parity gate passes.
Keep the component in ui-framework and the showcase until the user explicitly
requests installation elsewhere; do not declare the design user-approved.
