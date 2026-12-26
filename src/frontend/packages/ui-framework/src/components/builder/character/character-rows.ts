import type { CharacterCardData } from "./use-character-cards"

/**
 * Splits characters into rows that each fill the full width. `minWidth` is what
 * every other card keeps while one is open, so names never have to be squeezed.
 * Opening a card never rewraps a row, so it stays under the pointer.
 */
export function getCharacterRows({
  characters,
  width,
  openWidth,
  minWidth,
}: {
  characters: readonly CharacterCardData[]
  width: number
  openWidth: number
  minWidth: number
}) {
  const capacity = Math.floor((width - openWidth) / minWidth) + 1
  if (capacity < 2) {
    return {
      compact: true,
      rows: characters.map((item) => ({ items: [item], isLone: false, grow: 0 })),
    }
  }

  // Spread the remainder over the rows. With two per row a card can still be left
  // alone; it keeps the width of half a row instead of stretching its portrait.
  const rowCount = Math.ceil(characters.length / capacity)
  const rows = Array.from({ length: rowCount }, (_, row) => {
    const start = Math.ceil((row * characters.length) / rowCount)
    const end = Math.ceil(((row + 1) * characters.length) / rowCount)
    const items = characters.slice(start, end)
    const cells = Math.max(items.length, 2)
    const share = openWidth / width
    return {
      items,
      isLone: items.length === 1,
      grow: Math.max((share * cells - 1) / (1 - share), 0),
    }
  })
  return { compact: false, rows }
}
