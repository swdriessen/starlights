# Starlights landing palette

Starlights is the only supported palette. Aurora and Violet are out of scope.
These values map to the landing app's semantic tokens.

| Semantic role | Token | Value |
| --- | --- | --- |
| Charcoal/night surface | `--background` | `oklch(0.175 0.012 285)` |
| Recessed surface | `--muted` | `oklch(0.135 0.012 285)` |
| Raised surface | `--card` | `oklch(0.215 0.014 285)` |
| Main text | `--foreground` | `oklch(0.94 0.008 280)` |
| Muted text | `--muted-foreground` | `oklch(0.74 0.02 280)` |
| Sole primary accent | `--primary` | `oklch(0.82 0.13 75)` |
| Text on primary | `--primary-foreground` | `oklch(0.18 0.012 285)` |
| Thin rule | `--border` | `oklch(1 0 0 / 10%)` |
| Focus indicator | `--ring` | `var(--primary)` |

Use neutral text and shapes for status distinctions. Do not introduce a second
colored accent, an alternate palette or palette-switching behavior.
