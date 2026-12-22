type ShowcaseExample = { id: string; title: string; variant?: string }

const showcasePath = "src/frontend/apps/showcase"

function describeExample({ id, title, variant }: ShowcaseExample) {
  const location = variant ? `variant \`${variant}\` of section \`${id}\`` : `main example of section \`${id}\``
  return `the "${title}" showcase example (${location} in \`${showcasePath}/src/App.tsx\`)`
}

export function createVariantPrompt(example: ShowcaseExample) {
  return `/starlights-ui-design Create a new variant of ${describeExample(example)}.

- Use the existing example and the components it renders as the starting point, and leave them unchanged.
- Make the variant visibly different in layout or interaction, not only in color or spacing.
- Reuse existing ui-framework components and share code with the original where it fits.
- Add the variant to the \`variants\` of section \`${example.id}\` so it appears in its own preview below the existing examples.
- Check it at desktop and mobile widths, in light and dark themes, and with the keyboard.

If no direction is given below, choose one and explain it briefly.

Direction: `
}

export function createRemovalPrompt(example: ShowcaseExample) {
  const scope = example.variant
    ? `- Keep the main example and the other variants of section \`${example.id}\`.`
    : `- If section \`${example.id}\` has variants, keep them and promote the first one to the main example. Otherwise remove the whole section.`

  return `Remove ${describeExample(example)}.

${scope}
- Also remove the components, styles, exports, helpers, assets and checks that only this example uses.
- Before deleting each one, search the whole repository for other uses. Keep anything used by another example, app or package.
- Update \`${showcasePath}/showcase.browser.mjs\` and any documentation that refers to the removed example.
- Run the frontend build and lint, then list what you removed and what you kept because it is shared.`
}
