"use client"

import type { CSSProperties } from "react"

import { cn } from "@/lib/utils"
import {
  CharacterActions,
  CharacterDeleteDialog,
  CharacterHeartButton,
  CharacterStats,
} from "../character-card-parts"
import { getCharacterRows } from "../character-rows"
import { useCharacterCards, type CharacterCardsProps } from "../use-character-cards"

const sizes = {
  sm: { height: 168, portrait: 150, details: 172, minWidth: 132, slant: 14 },
  md: { height: 220, portrait: 200, details: 196, minWidth: 160, slant: 18 },
  lg: { height: 300, portrait: 270, details: 220, minWidth: 190, slant: 24 },
} as const

export function CharacterLineup({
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
  const { height, portrait, details, minWidth, slant } = sizes[size]
  const { compact, rows } = getCharacterRows({
    characters,
    width: cards.width,
    openWidth: portrait + details,
    minWidth,
  })

  return (
    <div
      ref={cards.rootRef}
      className={cn("character-lineup", className)}
      data-size={size}
      data-compact={compact}
      style={
        {
          "--lineup-height": `${height}px`,
          "--lineup-portrait": `${portrait}px`,
          "--lineup-details": `${details}px`,
          "--lineup-min": `${minWidth}px`,
          "--lineup-slant": `${compact ? 0 : slant}px`,
          "--lineup-slope": slant / height,
        } as CSSProperties
      }
      onPointerLeave={cards.clearPreview}
    >
      {rows.map(({ items, isLone, grow }) => (
        <div
          key={items[0].id}
          className="character-lineup-row"
          data-has-open={items.some(({ id }) => id === cards.openId)}
          style={{ "--lineup-grow": grow } as CSSProperties}
        >
          {items.map(({ id, name, build, portrait: image, stats }) => {
            const isOpen = cards.openId === id
            const isSelected = selectedId === id
            const detailsId = `${cards.idPrefix}-${id}`

            return (
              <article
                key={id}
                className="character-lineup-card"
                aria-label={name}
                data-open={isOpen}
                data-selected={isSelected}
                {...cards.previewEvents(id)}
              >
                <div className="character-lineup-panel">
                  <img className="character-lineup-media" src={image} alt="" />
                  <div className="character-lineup-scrim" />

                  <button
                    type="button"
                    className="character-lineup-select"
                    aria-expanded={isOpen}
                    aria-pressed={isSelected}
                    aria-controls={detailsId}
                    aria-label={`${name}, ${build}`}
                    onClick={() => onSelectedChange(isSelected ? null : id)}
                  />

                  <div className="character-lineup-caption" aria-hidden="true">
                    <p className="character-lineup-name">{name}</p>
                    <p className="text-xs leading-snug">{build}</p>
                  </div>

                  <CharacterHeartButton
                    className="character-lineup-heart"
                    name={name}
                    isHearted={heartedIds.includes(id)}
                    isVisible={isOpen}
                    onToggle={() => onHeartToggle(id)}
                  />

                  <div
                    id={detailsId}
                    className="character-lineup-details"
                    inert={!isOpen}
                  >
                    {/* A compact card keeps its caption beside the portrait. */}
                    {!compact && (
                      <div>
                        <h3 className="character-lineup-name">{name}</h3>
                        <p className="text-xs leading-snug text-muted-foreground">
                          {build}
                        </p>
                      </div>
                    )}
                    <CharacterStats
                      stats={stats}
                      layout={compact || size === "sm" ? "inline" : "columns"}
                    />
                    <div className="mt-auto">
                      <CharacterActions
                        name={name}
                        label="Open"
                        size={size}
                        onOpen={() => onOpen(id)}
                        onDelete={() => cards.requestDelete(id)}
                      />
                    </div>
                  </div>
                </div>

                <CharacterDeleteDialog
                  name={name}
                  isOpen={cards.deletingId === id}
                  onClose={cards.endDelete}
                  onDelete={() => onDelete(id)}
                />
              </article>
            )
          })}
          {isLone && <div className="flex-1" aria-hidden="true" />}
        </div>
      ))}
    </div>
  )
}
