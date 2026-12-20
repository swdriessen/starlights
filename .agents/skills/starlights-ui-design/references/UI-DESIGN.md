# Landing page design system

Use charcoal/night surfaces, warm Starlights gold/orange as the sole primary
accent, neutral text, thin rules and restrained contrast. Use Barlow ExtraBold
for headings and Overpass for body and interface text. Prefer painterly, muted
fantasy artwork only when its reuse is approved.

The only supported palette is Starlights. Aurora and Violet are out of scope;
do not add palette selectors or palette variants.

Map colors through semantic destination tokens:

| Role | Token |
| --- | --- |
| Page surface | `--background` |
| Main text | `--foreground` |
| Raised surface | `--card` |
| Muted surface and text | `--muted`, `--muted-foreground` |
| Sole primary accent | `--primary`, `--primary-foreground` |
| Thin rules and focus | `--border`, `--ring` |

Component CSS should map local variables to these tokens and provide safe
fallbacks. Do not retain source-specific palette variables in component styles.

Avoid text gradients, aurora ribbons, excessive glow, faux-medieval fonts and
parchment textures. Preserve readable contrast, visible keyboard focus,
reduced-motion behavior and responsive layouts.
