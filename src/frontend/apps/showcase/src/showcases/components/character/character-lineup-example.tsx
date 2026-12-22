import { useState } from "react"
import { CharacterLineup } from "ui-framework"
import { CharacterExamplePreview } from "./character-example-preview"

export function CharacterLineupExample() {
  const [selectedId, setSelectedId] = useState<string | null>(null)
  const [heartedIds, setHeartedIds] = useState(["catti-brie", "bruenor-battlehammer"])

  return (
    <CharacterExamplePreview>
      {({ size, characters }) => (
        <CharacterLineup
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
