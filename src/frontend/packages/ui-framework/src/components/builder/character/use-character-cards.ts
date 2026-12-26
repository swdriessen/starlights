import {
  useEffect,
  useId,
  useLayoutEffect,
  useRef,
  useState,
  type FocusEvent,
  type PointerEvent as ReactPointerEvent,
} from "react"

export type CharacterCardData = {
  id: string
  name: string
  build: string
  portrait: string
  stats?: readonly { label: string; value: string }[]
}

export type CharacterCardSize = "sm" | "md" | "lg"

export type CharacterCardsProps = {
  characters: readonly CharacterCardData[]
  size?: CharacterCardSize
  selectedId: string | null
  onSelectedChange: (id: string | null) => void
  heartedIds: readonly string[]
  onHeartToggle: (id: string) => void
  onOpen: (id: string) => void
  onDelete: (id: string) => void
  className?: string
}

/**
 * Opens one card at a time. Hover or keyboard focus previews a card, then the
 * selected card returns. A pending delete keeps its card open.
 */
export function useCharacterCards({
  selectedId,
  onSelectedChange,
}: Pick<CharacterCardsProps, "selectedId" | "onSelectedChange">) {
  const rootRef = useRef<HTMLDivElement>(null)
  const idPrefix = useId()
  const [width, setWidth] = useState(0)
  const [previewId, setPreviewId] = useState<string | null>(null)
  const [deletingId, setDeletingId] = useState<string | null>(null)

  useLayoutEffect(() => {
    const root = rootRef.current
    if (!root) return
    const measure = () => setWidth(root.clientWidth)
    const observer = new ResizeObserver(measure)
    observer.observe(root)
    measure()
    return () => observer.disconnect()
  }, [])

  useEffect(() => {
    if (selectedId === null || deletingId !== null) return
    const ownerDocument = rootRef.current?.ownerDocument
    if (!ownerDocument) return
    const dismissOutside = (event: PointerEvent) => {
      const card = rootRef.current?.querySelector('[data-selected="true"]')
      if (event.target instanceof Node && !card?.contains(event.target)) {
        onSelectedChange(null)
      }
    }
    ownerDocument.addEventListener("pointerdown", dismissOutside)
    return () =>
      ownerDocument.removeEventListener("pointerdown", dismissOutside)
  }, [selectedId, deletingId, onSelectedChange])

  return {
    rootRef,
    idPrefix,
    width,
    openId: deletingId ?? previewId ?? selectedId,
    deletingId,
    // Belongs on the root: the gaps between cards must not end the preview.
    clearPreview: () => setPreviewId(null),
    requestDelete: (id: string) => {
      // Selecting keeps the card open so focus can return to its delete button.
      onSelectedChange(id)
      setDeletingId(id)
    },
    endDelete: () => setDeletingId(null),
    previewEvents: (id: string) => ({
      onPointerEnter: (event: ReactPointerEvent) => {
        if (event.pointerType === "mouse") setPreviewId(id)
      },
      onFocus: (event: FocusEvent) => {
        // Pointer clicks also focus; only keyboard focus should open a card.
        if (event.target.matches(":focus-visible")) setPreviewId(id)
      },
      onBlur: (event: FocusEvent) => {
        if (event.currentTarget.contains(event.relatedTarget)) return
        setPreviewId((current) => (current === id ? null : current))
      },
    }),
  }
}
