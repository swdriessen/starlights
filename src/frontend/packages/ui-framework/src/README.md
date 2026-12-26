# UI Framework

Preset: `b5defF3dg` (`--preset b5defF3dg`).

- Base UI primitives with Mira component styling.
- Zinc neutrals, Sky primary, Teal charts, and Inter Variable typography.
- Shared light and dark tokens live in [index.css](./index.css).

Run shadcn commands from the [package root](../), which contains
[components.json](../components.json), not from this `src` directory. From
the repository root:

```powershell
Set-Location src\frontend\packages\ui-framework
npx shadcn@latest preset resolve --json
```

The package's public exports are defined in [package.json](../package.json)
and [index.ts](./index.ts). Apps should consume those exports rather than
importing implementation files. Follow [frontend guidance](../../../AGENTS.md)
for app-versus-package ownership and the
[UI design standard](../../../../../docs/standards/UI-DESIGN.md) for visual direction;
the shared preset is not the landing prototype's separate token palette.

When changing presets, merge upstream component styles rather than overwriting
local behavior. Preserve the existing `cn` helper, public exports, and local
keyboard-focus adjustments.
