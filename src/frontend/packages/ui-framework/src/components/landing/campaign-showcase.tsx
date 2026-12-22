"use client"

import { useEffect, useId, useLayoutEffect, useRef, useState, type CSSProperties } from "react"
import { ArrowLeft, ArrowRight } from "lucide-react"
import { Avatar, AvatarFallback, AvatarGroup, AvatarImage } from "../ui/avatar"
import { Button } from "../ui/button"
import { Tooltip, TooltipContent, TooltipProvider, TooltipTrigger } from "../ui/tooltip"
import { cn } from "../../lib/utils"
import "./campaign-showcase.css"

export type CampaignShowcaseCampaign = {
  name: string
  setting: string
  description: string
  image: string
  imagePosition?: CSSProperties["objectPosition"]
  players: readonly { name: string; image: string }[]
  dungeonMasters: readonly { name: string; image: string }[]
}

export type CampaignShowcaseProps = {
  campaigns: readonly CampaignShowcaseCampaign[]
  heading?: string
  description?: string
  previewNote?: string
  cardStyle?: "folio" | "poster" | "inset" | "folio-frame" | "folio-sweep" | "folio-frosted"
  cardSize?: "sm" | "md" | "lg"
  cardEdge?: "default" | "sweep"
  showBorders?: boolean
  className?: string
}

function CampaignParty({
  players,
  dungeonMasters = false,
  active,
}: {
  players: readonly { name: string; image: string }[]
  dungeonMasters?: boolean
  active: boolean
}) {
  const partyId = useId()
  const groupRef = useRef<HTMLDivElement>(null)
  const [openPortrait, setOpenPortrait] = useState<string | null>(null)
  const visiblePlayers = dungeonMasters ? players : players.slice(0, 3)
  const remainingPlayers = dungeonMasters ? [] : players.slice(visiblePlayers.length)

  useEffect(() => {
    if (!active || !openPortrait) return
    const group = groupRef.current
    if (!group) return
    const ownerDocument = group.ownerDocument
    const dismissOutside = (event: PointerEvent) => {
      const target = event.target
      if (!(target instanceof Node) || group.contains(target)) return
      const index = openPortrait === "overflow" ? players.length : players.findIndex((player) => player.name === openPortrait)
      if (ownerDocument.getElementById(`${partyId}-${index}-tooltip`)?.contains(target)) return
      setOpenPortrait(null)
    }
    const dismissEscape = (event: KeyboardEvent) => {
      if (event.key === "Escape") setOpenPortrait(null)
    }
    ownerDocument.addEventListener("pointerdown", dismissOutside)
    ownerDocument.addEventListener("keydown", dismissEscape)
    return () => {
      ownerDocument.removeEventListener("pointerdown", dismissOutside)
      ownerDocument.removeEventListener("keydown", dismissEscape)
    }
  }, [active, openPortrait, partyId, players])

  return (
    <AvatarGroup
      ref={groupRef}
      className="approved-campaign-party space-x-0"
      data-role={dungeonMasters ? "dungeon-masters" : "players"}
      role="group"
      aria-label={dungeonMasters ? "Campaign dungeon masters" : "Campaign players"}
    >
      <span className="approved-campaign-party-label" aria-hidden="true">
        {dungeonMasters ? (players.length > 1 ? "DMs" : "DM") : "Party"}
      </span>
      {visiblePlayers.map((player, index) => (
        <Tooltip
          key={player.name}
          open={openPortrait === player.name}
          triggerId={`${partyId}-${index}`}
          disabled={!active}
          onOpenChange={(open) => setOpenPortrait((current) => (open ? player.name : current === player.name ? null : current))}
        >
          <TooltipTrigger
            id={`${partyId}-${index}`}
            className="approved-campaign-player"
            aria-label={dungeonMasters ? `Dungeon master: ${player.name}` : player.name}
            aria-describedby={openPortrait === player.name ? `${partyId}-${index}-tooltip` : undefined}
            closeOnClick={false}
            onClick={() => setOpenPortrait((current) => (current === player.name ? null : player.name))}
          >
            <Avatar>
              <AvatarImage src={player.image} alt="" loading="lazy" />
              <AvatarFallback>
                {player.name
                  .split(" ")
                  .map((part) => part[0])
                  .join("")}
              </AvatarFallback>
            </Avatar>
          </TooltipTrigger>
          {/* Tooltips invert theme colors; retain the dark campaign theme through the portal. */}
          <TooltipContent
            className="dark approved-campaign-tooltip"
            id={`${partyId}-${index}-tooltip`}
            role="tooltip"
          >
            <span className="approved-campaign-tooltip-copy">
              <span>{player.name}</span>
              <span className="approved-campaign-tooltip-role">{dungeonMasters ? "Dungeon master" : "Party member"}</span>
            </span>
          </TooltipContent>
        </Tooltip>
      ))}
      {remainingPlayers.length > 0 && (
        <Tooltip
          open={openPortrait === "overflow"}
          triggerId={`${partyId}-${players.length}`}
          disabled={!active}
          onOpenChange={(open) => setOpenPortrait((current) => (open ? "overflow" : current === "overflow" ? null : current))}
        >
          <TooltipTrigger
            id={`${partyId}-${players.length}`}
            className="approved-campaign-player approved-campaign-party-overflow"
            aria-label={`Show ${remainingPlayers.length} more party members`}
            aria-describedby={openPortrait === "overflow" ? `${partyId}-${players.length}-tooltip` : undefined}
            closeOnClick={false}
            onClick={() => setOpenPortrait("overflow")}
          >
            <Avatar>
              <AvatarFallback>+{remainingPlayers.length}</AvatarFallback>
            </Avatar>
          </TooltipTrigger>
          <TooltipContent className="dark approved-campaign-tooltip" id={`${partyId}-${players.length}-tooltip`} role="tooltip">
            <span className="approved-campaign-roster">
              {remainingPlayers.map((player) => (
                <span className="approved-campaign-roster-member" key={player.name}>
                  <Avatar>
                    <AvatarImage src={player.image} alt="" loading="lazy" />
                    <AvatarFallback>{player.name.split(" ").map((part) => part[0]).join("")}</AvatarFallback>
                  </Avatar>
                  <span className="approved-campaign-tooltip-copy">
                    <span>{player.name}</span>
                    <span className="approved-campaign-tooltip-role">Party member</span>
                  </span>
                </span>
              ))}
            </span>
          </TooltipContent>
        </Tooltip>
      )}
    </AvatarGroup>
  )
}

export function CampaignShowcase({
  campaigns,
  heading = "Campaign examples",
  description = "Campaign content supplied by the page.",
  previewNote,
  cardStyle = "folio",
  cardSize = "md",
  cardEdge = "default",
  showBorders = true,
  className,
}: CampaignShowcaseProps) {
  const carouselId = useId()
  const [featured, setFeatured] = useState(0)
  const carouselRef = useRef<HTMLDivElement>(null)
  const previousRects = useRef(new Map<string, DOMRect>())
  const cardAnimations = useRef<Animation[]>([])
  const focusFeatured = useRef(false)
  const touchStart = useRef<{ x: number; y: number } | null>(null)

  useLayoutEffect(() => {
    const carousel = carouselRef.current
    if (!carousel) return
    if (focusFeatured.current) {
      focusFeatured.current = false
      carousel.querySelector<HTMLElement>('[data-featured="true"]')?.focus({ preventScroll: true })
    }
    if (previousRects.current.size === 0) return
    const oldRects = previousRects.current
    previousRects.current = new Map()
    const cards = Array.from(carousel.querySelectorAll<HTMLElement>(".approved-campaign-card")).map((card) => {
      const copy = card.querySelector<HTMLElement>(".approved-campaign-card-copy")
      return { card, rect: card.getBoundingClientRect(), copy, copyRect: copy?.getBoundingClientRect() }
    })
    cardAnimations.current = cards.flatMap(({ card, rect, copy, copyRect }) => {
      if (rect.width === 0) return []
      const previous = oldRects.get(card.dataset.campaign ?? "")
      if (!previous) return [card.animate([{ opacity: 0 }, { opacity: 1 }], { duration: 300, easing: "ease-out" })]
      const animations = [
        card.animate(
          [
            { width: `${previous.width}px`, height: `${rect.height}px`, transform: `translate(${previous.left - rect.left}px, ${previous.top - rect.top}px)` },
            { width: `${rect.width}px`, height: `${rect.height}px`, transform: "translate(0, 0)" },
          ],
          { duration: 450, easing: "cubic-bezier(.16, 1, .3, 1)" },
        ),
      ]
      if (card.dataset.featured === "true" && copy && copyRect) {
        card.dataset.partyLayout = rect.width > 520 ? "row" : "column"
        const layout = { width: `${copyRect.width}px`, minWidth: `${copyRect.width}px`, height: `${copyRect.height}px` }
        const contentAnimation = copy.animate([layout, layout], { duration: 450 })
        contentAnimation.onfinish = () => { delete card.dataset.partyLayout }
        animations.push(contentAnimation)
      }
      return animations
    })
  }, [featured])

  function selectCampaign(index: number, moveFocus = false) {
    if (index === featured) return
    const carousel = carouselRef.current
    if (!carousel) return
    focusFeatured.current = moveFocus
    const activeElement = carousel.ownerDocument.activeElement
    if (activeElement instanceof HTMLElement && carousel.contains(activeElement) && activeElement.closest(".approved-campaign-card")) {
      carousel.focus({ preventScroll: true })
    }
    previousRects.current.clear()
    if (!window.matchMedia("(prefers-reduced-motion: reduce)").matches) {
      previousRects.current = new Map(
        Array.from(carousel.querySelectorAll<HTMLElement>(".approved-campaign-card"))
          .filter((card) => card.dataset.featured === "true" || card.dataset.campaign === campaigns[index].name)
          .filter((card) => card.getBoundingClientRect().width > 0)
          .map((card) => [card.dataset.campaign ?? "", card.getBoundingClientRect()]),
      )
    }
    cardAnimations.current.forEach((animation) => animation.cancel())
    carousel.querySelectorAll<HTMLElement>("[data-party-layout]").forEach((card) => { delete card.dataset.partyLayout })
    setFeatured(index)
  }

  if (campaigns.length === 0) return null

  const moveCampaigns = (direction: -1 | 1) => {
    selectCampaign((featured + direction + campaigns.length) % campaigns.length)
  }

  const visibleIndexes = [...new Set([-1, 0, 1].map((offset) => (featured + offset + campaigns.length) % campaigns.length))]

  return (
    <TooltipProvider delay={200}>
      <div
        className={cn("approved-campaign-showcase", className)}
        data-card-style={cardStyle}
        data-card-size={cardSize}
        data-card-edge={cardEdge}
        data-campaign-borders={showBorders ? "true" : "false"}
        data-campaign-count={Math.min(campaigns.length, 3)}
      >
        <header className="approved-campaign-heading">
          <h2>
            {heading}
          </h2>
          <p>{description}</p>
        </header>
        <div
          id={carouselId}
          ref={carouselRef}
          className="approved-campaign-carousel"
          role="region"
          aria-label="Featured campaign previews"
          tabIndex={0}
          onTouchStart={(event) => {
            const touch = event.touches[0]
            touchStart.current = { x: touch.clientX, y: touch.clientY }
          }}
          onTouchEnd={(event) => {
            const start = touchStart.current
            touchStart.current = null
            if (!start) return
            const touch = event.changedTouches[0]
            const dx = touch.clientX - start.x
            const dy = touch.clientY - start.y
            if (Math.abs(dx) > 50 && Math.abs(dx) > Math.abs(dy)) moveCampaigns(dx < 0 ? 1 : -1)
          }}
        >
          {visibleIndexes.map((index) => {
            const campaign = campaigns[index]
            const isFeatured = index === featured
            const titleId = `${carouselId}-campaign-${index}-title`
            return (
              <article
                className="approved-campaign-card"
                key={campaign.name}
                data-campaign={campaign.name}
                data-featured={isFeatured ? "true" : "false"}
                tabIndex={isFeatured ? -1 : undefined}
                aria-labelledby={titleId}
              >
                {!isFeatured && (
                  <button
                    type="button"
                    className="approved-campaign-card-select"
                    aria-label={`Show ${campaign.name}`}
                    onClick={(event) => {
                      selectCampaign(index, event.detail === 0)
                    }}
                  />
                )}
                <div className="approved-campaign-media">
                  <img src={campaign.image} alt="" loading="lazy" style={{ objectPosition: campaign.imagePosition }} />
                  <span className="approved-campaign-setting">{campaign.setting}</span>
                </div>
                <div className="approved-campaign-card-copy">
                  <h3 id={titleId}>{campaign.name}</h3>
                  {isFeatured && <p>{campaign.description}</p>}
                  <div className="approved-campaign-table" inert={!isFeatured} aria-hidden={!isFeatured}>
                    <CampaignParty players={campaign.players} active={isFeatured} />
                    <CampaignParty players={campaign.dungeonMasters} dungeonMasters active={isFeatured} />
                  </div>
                </div>
              </article>
            )
          })}
        </div>
        <div className="approved-campaign-controls">
          <span className="sr-only" aria-live="polite" aria-atomic="true">
            Featured campaign: {campaigns[featured].name}
          </span>
          <Button
            variant="outline"
            className="approved-campaign-control"
            aria-label="Previous campaigns"
            aria-controls={carouselId}
            onClick={() => moveCampaigns(-1)}
          >
            <ArrowLeft aria-hidden="true" />
          </Button>
          <Button
            variant="outline"
            className="approved-campaign-control"
            aria-label="Next campaigns"
            aria-controls={carouselId}
            onClick={() => moveCampaigns(1)}
          >
            <ArrowRight aria-hidden="true" />
          </Button>
        </div>
        {previewNote && <p className="approved-campaign-preview-note">{previewNote}</p>}
      </div>
    </TooltipProvider>
  )
}
