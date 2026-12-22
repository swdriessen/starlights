import { useState } from "react"
import { CharacterSplitGrid } from "ui-framework"
import { CharacterExamplePreview } from "./character-example-preview"

export function CharacterSplitExample() {
  const [selectedId, setSelectedId] = useState<string | null>(null)
  const [heartedIds, setHeartedIds] = useState(["catti-brie", "bruenor-battlehammer"])

  return (
    <CharacterExamplePreview defaultCount="4">
      {({ size, characters }) => (
        <CharacterSplitGrid
          size={size}
          characters={characters}
          selectedId={selectedId}
          onSelectedChange={setSelectedId}
          heartedIds={heartedIds}
          onHeartToggle={(id) =>
            setHeartedIds((current) =>
              current.includes(id)
                ? current.filter((value) => value !== id)
                : [...current, id]
            )
          }
          onOpen={(id) => console.log(`Open ${id}`)}
          onDelete={(id) => console.log(`Delete ${id}`)}
        />
      )}
    </CharacterExamplePreview>
  )
}
