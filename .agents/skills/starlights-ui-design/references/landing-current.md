# Current landing-page direction

## Component composition

The approved reusable components are `LandingHeader`, `LandingHero`,
`ApprovedSectionDivider`, `StatusBadge`, `ExploringShowcase`,
`ToolsShowcase` and `CampaignShowcase`. Reuse their public props and keep
component-specific styles scoped to their root classes.

The header overlays its positioned parent. The hero accepts no image when
approved artwork is unavailable. The showcase components accept page-owned
content; do not populate them with fictional tools, campaigns, participants or
status claims.

## Typography and visual treatment

Use Barlow ExtraBold at weight 800 for headings and Overpass for body and
interface text. Keep controls crisp, rules thin, contrast restrained and the
warm gold accent singular. Use neutral status treatment when color alone would
otherwise introduce a second accent.

Prefer painterly, muted fantasy artwork after reuse rights are verified. The
bundled
[Starlights tools screenshot](../assets/landing-tools-starlights.png) is a
design reference only, not landing-page artwork or proof of product capability.

## Interaction and responsive behavior

Preserve component keyboard behavior, visible focus, touch targets and reduced
motion. Keep the hero and showcase layouts usable at narrow mobile widths.
Do not add motion that is not present in the approved components.

## Content

Use [PRODUCT.md](../../../../PRODUCT.md) for verified product facts and
[DESIGN.md](../../../../DESIGN.md) for the page's semantic token mapping.
Describe development focus as work in progress, not as shipped functionality.
