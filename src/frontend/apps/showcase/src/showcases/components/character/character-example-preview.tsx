import { useState, type ReactNode } from "react"
import {
  ToggleGroup,
  ToggleGroupItem,
  type CharacterCardData,
  type CharacterCardSize,
} from "ui-framework"
import { exampleCharacters } from "./example-characters"

const sizes = ["sm", "md", "lg"] as const
const counts = ["4", "15"] as const

export function CharacterExamplePreview({
  defaultCount = "15",
  children,
}: {
  defaultCount?: (typeof counts)[number]
  children: (example: {
    size: CharacterCardSize
    characters: CharacterCardData[]
  }) => ReactNode
}) {
  const [size, setSize] = useState<CharacterCardSize>("md")
  const [count, setCount] = useState(defaultCount)

  return (
    <div className="flex flex-col gap-6">
      <div className="flex flex-wrap items-center gap-4">
        <PreviewOption label="Size" options={sizes} value={size} onChange={setSize} />
        <PreviewOption label="Characters" options={counts} value={count} onChange={setCount} />
      </div>
      <div className="character-showcase-preview rounded-lg border p-4 sm:p-6">
        {children({ size, characters: exampleCharacters.slice(0, Number(count)) })}
      </div>
    </div>
  )
}

function PreviewOption<T extends string>({
  label,
  options,
  value,
  onChange,
}: {
  label: string
  options: readonly T[]
  value: T
  onChange: (value: T) => void
}) {
  return (
    <div className="flex items-center gap-2">
      <span className="text-xs text-muted-foreground">{label}</span>
      <ToggleGroup
        aria-label={label}
        variant="outline"
        size="sm"
        spacing={0}
        value={[value]}
        onValueChange={(values) => {
          const next = options.find((option) => option === values[0])
          if (next) onChange(next)
        }}
      >
        {options.map((option) => (
          <ToggleGroupItem
            key={option}
            value={option}
            className="aria-pressed:bg-primary aria-pressed:text-primary-foreground"
          >
            {option}
          </ToggleGroupItem>
        ))}
      </ToggleGroup>
    </div>
  )
}
