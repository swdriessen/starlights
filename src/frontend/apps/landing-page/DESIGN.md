# Starlights landing page design

## Direction

Use charcoal/night surfaces, warm Starlights gold/orange as the sole primary
accent, neutral text, thin rules and restrained contrast. Use Barlow ExtraBold
for headings and Overpass for body and interface text. Prefer painterly, muted
fantasy artwork only when its reuse is approved.

Starlights is the only supported palette. Aurora and Violet are out of scope.
Do not add palette selectors or palette-specific alternatives.

## Semantic tokens

Map the palette to the destination's shadcn semantic tokens:

| Token | Starlights value |
| --- | --- |
| `--background` | `oklch(0.175 0.012 285)` |
| `--foreground` | `oklch(0.94 0.008 280)` |
| `--card` | `oklch(0.215 0.014 285)` |
| `--muted` | `oklch(0.135 0.012 285)` |
| `--muted-foreground` | `oklch(0.74 0.02 280)` |
| `--primary` | `oklch(0.82 0.13 75)` |
| `--primary-foreground` | `oklch(0.18 0.012 285)` |
| `--border` | `oklch(1 0 0 / 10%)` |
| `--ring` | `var(--primary)` |

Use these semantic tokens in component styling. Component-local CSS variables
must map to them and include safe fallbacks. Keep the primary accent gold;
status distinctions may use neutral text and shapes rather than introducing a
second palette accent.

## Typography and imagery

- Use Barlow ExtraBold, weight 800, for headings and brand marks.
- Use Overpass for body text, navigation, controls and status labels.
- Keep artwork muted and painterly. Verify license and publication rights
  before using any local, generated or prototype image.
- Do not treat the bundled design-reference screenshot as landing-page artwork.

## Interaction and layout

Use thin borders, visible keyboard focus, readable contrast and restrained
motion. Preserve reduced-motion behavior and touch-sized controls. Keep the
layout responsive from desktop to narrow mobile widths.

Use the shared `LandingAction` for pill-shaped links: `outline` with size `sm`
in the header, and the default `solid` style in artwork callouts. Its label owns
vertical text trimming, including wrapped labels; do not add instance-specific
vertical offsets. Both variants and sizes are demonstrated in the showcase.

Use a centered, artwork-led character-builder callout after the tool cards.
Its display heading also scales to its copy container so narrow embedded
previews do not clip the text.
Keep exploratory tools and AI possibilities in distinct sections. Present
campaign examples as fictional previews, followed by a navigable footer.
Use matching light tooltips for campaign party members and dungeon masters,
with dark, readable name and role text and centered portrait anchoring.

Avoid text gradients, aurora ribbons, excessive glow, faux-medieval fonts and
parchment textures.
