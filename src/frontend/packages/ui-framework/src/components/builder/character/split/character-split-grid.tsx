"use client"

import { cn } from "@/lib/utils"
import {
  CharacterActions,
  CharacterDeleteDialog,
  CharacterHeartButton,
} from "../character-card-parts"
import {
  useCharacterCards,
  type CharacterCardData,
  type CharacterCardSize,
  type CharacterCardsProps,
} from "../use-character-cards"

const sizes = {
  sm: {
    grid: "grid-cols-[repeat(auto-fill,minmax(min(100%,17rem),1fr))] gap-3",
    card: "min-h-32",
    copy: "p-3",
    title: "text-[0.9375rem]",
  },
  md: {
    grid: "grid-cols-[repeat(auto-fill,minmax(min(100%,22rem),1fr))] gap-4",
    card: "min-h-40",
    copy: "p-4",
    title: "text-lg @sm:text-xl",
  },
  lg: {
    grid: "grid-cols-[repeat(auto-fill,minmax(min(100%,30rem),1fr))] gap-6",
    card: "min-h-52",
    copy: "p-4 @md:p-6",
    title: "text-xl @md:text-2xl",
  },
} as const

export function CharacterSplitGrid({
  characters,
  size = "md",
  selectedId,
  onSelectedChange,
  heartedIds,
  onHeartToggle,
  onOpen,
  onDelete,
  className,
}: CharacterCardsProps) {
  const cards = useCharacterCards({ selectedId, onSelectedChange })

  return (
    <div
      ref={cards.rootRef}
      className={cn(
        "grid [font-family:'Overpass_Variable',var(--font-sans,sans-serif)]",
        sizes[size].grid,
        className
      )}
      data-slot="character-split-grid"
      data-size={size}
    >
      {characters.map((character) => (
        <CharacterSplitCard
          key={character.id}
          character={character}
          size={size}
          isSelected={selectedId === character.id}
          onSelect={() =>
            onSelectedChange(selectedId === character.id ? null : character.id)
          }
          isHearted={heartedIds.includes(character.id)}
          onHeartToggle={() => onHeartToggle(character.id)}
          onOpen={() => onOpen(character.id)}
          isDeleting={cards.deletingId === character.id}
          onDeleteRequest={() => cards.requestDelete(character.id)}
          onDeleteClose={cards.endDelete}
          onDelete={() => onDelete(character.id)}
        />
      ))}
    </div>
  )
}

function CharacterSplitCard({
  character: { name, build, portrait },
  size,
  isSelected,
  onSelect,
  isHearted,
  onHeartToggle,
  onOpen,
  isDeleting,
  onDeleteRequest,
  onDeleteClose,
  onDelete,
}: {
  character: CharacterCardData
  size: CharacterCardSize
  isSelected: boolean
  onSelect: () => void
  isHearted: boolean
  onHeartToggle: () => void
  onOpen: () => void
  isDeleting: boolean
  onDeleteRequest: () => void
  onDeleteClose: () => void
  onDelete: () => void
}) {
  const styles = sizes[size]

  return (
    <article
      data-slot="character-split-card"
      aria-label={name}
      data-selected={isSelected}
      className={cn(
        "group/card @container relative grid overflow-hidden rounded-xl bg-background text-foreground dark:bg-muted",
        "after:pointer-events-none after:absolute after:inset-0 after:rounded-[inherit] after:border after:border-border after:transition-colors",
        isSelected
          ? "after:border-2 after:border-primary"
          : "hover:after:border-primary/35 has-focus-visible:after:border-primary/35",
        "outline-offset-3 outline-primary has-[>[data-slot=character-split-select]:focus-visible]:outline-2"
      )}
    >
      <button
        type="button"
        data-slot="character-split-select"
        className="absolute inset-0 size-full cursor-pointer outline-none"
        aria-pressed={isSelected}
        aria-label={`${name}, ${build}`}
        onClick={onSelect}
      />

      {/* Clicks outside the actions fall through to the select button below. */}
      <div
        className={cn(
          "pointer-events-none relative grid grid-cols-[minmax(0,1.1fr)_minmax(0,0.9fr)]",
          styles.card
        )}
      >
        <div className={cn("flex min-w-0 flex-col gap-3", styles.copy)}>
          <div className="flex flex-col gap-1">
            <h3
              className={cn(
                "leading-tight font-extrabold text-balance transition-colors [font-family:Barlow,sans-serif]",
                "group-hover/card:text-primary group-has-focus-visible/card:text-primary",
                styles.title
              )}
            >
              {name}
            </h3>
            <p className="text-xs leading-snug text-muted-foreground">{build}</p>
          </div>
          {/* Trimming to the capitals centers the label without the shared offset. */}
          <div className="mt-auto self-start [&_button>span]:top-0 [&_button>span]:[text-box:trim-both_cap_alphabetic]">
            <CharacterActions
              name={name}
              label="Edit Build"
              variant="outline"
              size={size}
              onOpen={onOpen}
              onDelete={onDeleteRequest}
            />
          </div>
        </div>

        {/* The slanted edge eases upright while the card is hovered or focused. */}
        <div
          data-slot="character-split-media"
          className={cn(
            "relative overflow-hidden [clip-path:polygon(14%_0,100%_0,100%_100%,0_100%)]",
            "motion-safe:transition-[clip-path] motion-safe:duration-650 motion-safe:ease-[cubic-bezier(.16,1,.3,1)]",
            "motion-safe:group-hover/card:[clip-path:polygon(6%_0,100%_0,100%_100%,0_100%)]",
            "motion-safe:group-has-focus-visible/card:[clip-path:polygon(6%_0,100%_0,100%_100%,0_100%)]"
          )}
        >
          <img
            src={portrait}
            alt=""
            loading="lazy"
            className={cn(
              "absolute inset-0 size-full object-cover object-[50%_25%]",
              "motion-safe:transition-transform motion-safe:duration-650 motion-safe:ease-[cubic-bezier(.16,1,.3,1)]",
              "motion-safe:group-hover/card:scale-110 motion-safe:group-has-focus-visible/card:scale-110"
            )}
          />
        </div>
      </div>

      <CharacterHeartButton
        className={cn(
          "absolute top-2 right-2 hover:bg-transparent dark:hover:bg-transparent",
          !isHearted && "[&_svg]:fill-black/60 hover:[&_svg]:fill-black/80",
          "group-hover/card:pointer-events-auto group-hover/card:translate-y-0 group-hover/card:opacity-100",
          "group-has-focus-visible/card:pointer-events-auto group-has-focus-visible/card:translate-y-0 group-has-focus-visible/card:opacity-100"
        )}
        name={name}
        isHearted={isHearted}
        isVisible={isSelected}
        onToggle={onHeartToggle}
      />

      <CharacterDeleteDialog
        name={name}
        isOpen={isDeleting}
        onClose={onDeleteClose}
        onDelete={onDelete}
      />
    </article>
  )
}
