# Frontend standard

## Contents

- [Organization and reuse](#organization-and-reuse)
- [API boundary and generated contracts](#api-boundary-and-generated-contracts)
- [Design and verification](#design-and-verification)

These requirements apply to new and changed frontend code. Existing deviations
are migration work, not precedent. The [architecture standard](./ARCHITECTURE.md#platform-and-modules)
owns the technology stack and module boundaries.

## Organization and reuse

- Use the existing npm workspaces, feature folders, TanStack Query and shared
  UI packages. Check the [frontend manifest](../../src/frontend/package.json)
  for current dependencies and scripts.
- Before adding a UI primitive, provider, hook, theme behavior or design token,
  check `packages/ui-framework` and its public exports. Reuse shared
  implementations in apps instead of copying them.
- Keep app-specific routes, workflows, data access and page composition in
  the owning app. Promote behavior to `ui-framework` when it is genuinely shared.
- For app theming, use the shared `ThemeProvider` and `useTheme` exports and
  mount the provider at the app root. Theme persistence and the D-key shortcut
  belong to that shared provider; avoid app-local duplicates.
- Import through the package name declared by the app and its public exports;
  avoid importing implementation files directly from `packages/ui-framework/src`.

Paths in this section are relative to [src/frontend](../../src/frontend/).

## API boundary and generated contracts

Follow the specification's
[same-origin `/api` boundary](../specifications/SPECIFICATION.md#application-architecture).
Regenerate affected API contracts through the
[documented OpenAPI workflow](../reference/DEVELOPMENT.md#frontend-dependencies).
Keep application-specific React UI and TanStack Query composition outside
the generated client.

## Design and verification

For landing-page, visual-design or new-page work, read the
[UI design standard](./UI-DESIGN.md) first. Update its owning design document
in the same change when the design changes.

Follow the [testing standard](./TESTING.md) for focused checks, applicable
frontend build/lint and browser journeys. Verification scheduling and acceptance
remain owned by local workflow, not duplicated here.
