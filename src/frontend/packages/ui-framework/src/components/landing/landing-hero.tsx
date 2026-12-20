import { useEffect, useId, useRef, useState, type ComponentPropsWithoutRef, type CSSProperties, type ReactNode } from "react"
import { ArrowDown } from "lucide-react"
import { Button } from "../ui/button"
import { cn } from "../../lib/utils"
import "./landing-hero.css"

/** Requires Barlow 800 and Overpass 400/600 fonts; theme tokens and defaults live in the sibling stylesheet. */
export type LandingHeroProps = Omit<ComponentPropsWithoutRef<"section">, "title" | "children"> & {
  image?: string
  imagePosition?: CSSProperties["backgroundPosition"]
  eyebrow: string
  title: ReactNode
  accent: ReactNode
  description: string
  action: { href: string; label: string }
  headingLevel?: 1 | 2
  transition?: "sweep" | "angle" | "fade"
  sheen?: "low" | "medium" | "high"
  effect?: { type: "mist" } | { type: "parallax"; backdrop: string; subject: string; foreground: string }
}

export function LandingHero({
  image,
  imagePosition = "center 28%",
  eyebrow,
  title,
  accent,
  description,
  action,
  headingLevel = 1,
  transition = "sweep",
  sheen = "low",
  effect,
  className,
  ...props
}: LandingHeroProps) {
  const titleId = useId()
  const sectionRef = useRef<HTMLElement>(null)
  const [motionActive, setMotionActive] = useState(false)
  const [motionPaused, setMotionPaused] = useState(false)
  const Heading = headingLevel === 1 ? "h1" : "h2"

  useEffect(() => {
    const section = sectionRef.current
    if (!section) return
    let visible = false
    const update = () => setMotionActive(visible && !document.hidden)
    const observer = new IntersectionObserver(([entry]) => {
      visible = entry.isIntersecting
      update()
    })
    observer.observe(section)
    document.addEventListener("visibilitychange", update)
    return () => {
      observer.disconnect()
      document.removeEventListener("visibilitychange", update)
    }
  }, [])

  return (
    <section
      {...props}
      ref={sectionRef}
      className={cn("approved-landing-hero", className)}
      aria-labelledby={titleId}
      data-sheen={sheen}
      data-motion-active={motionActive && !motionPaused}
      data-effect={effect?.type}
    >
      <div
        className="approved-hero-art"
        style={{
          ...(image ? { backgroundImage: `url(${JSON.stringify(image)})` } : {}),
          backgroundPosition: imagePosition,
        }}
        aria-hidden="true"
      >
        {effect?.type === "parallax" && (
          <div className="approved-hero-depth-scene">
            {([
              ["backdrop", effect.backdrop],
              ["subject", effect.subject],
              ["foreground", effect.foreground],
            ] as const).map(([depth, layer]) => (
              <div
                key={depth}
                className="approved-hero-depth"
                data-depth={depth}
                style={{ backgroundImage: `url(${JSON.stringify(layer)})`, backgroundPosition: imagePosition }}
              />
            ))}
          </div>
        )}
        {transition === "fade" ? (
          <div className="approved-hero-divider approved-hero-divider--fade" />
        ) : (
          <svg className="approved-hero-divider" viewBox="0 0 1440 240" preserveAspectRatio="none" focusable="false">
            <path d={transition === "sweep" ? "M0 184C460 188 930 40 1440 40V242H0Z" : "M0 184L1440 40V242H0Z"} />
          </svg>
        )}
      </div>
      {effect?.type === "mist" && (
        <div className="approved-hero-mist" aria-hidden="true">
          <span />
          <span />
        </div>
      )}
      <div className="approved-hero-stars" aria-hidden="true">
        {Array.from({ length: 46 }, (_, index) => (
          <span
            key={index}
            style={{
              left: `${(index * 47 + 7) % 100}%`,
              top: `${(index * 31 + 11) % 100}%`,
              animationDelay: `${-(index % 17)}s`,
              animationDuration: `${13 + (index % 13)}s`,
            }}
          />
        ))}
      </div>
      <div className="approved-hero-copy">
        <div className="approved-hero-eyebrow">{eyebrow}</div>
        <Heading className="approved-hero-title" id={titleId}>
          {title}
          <br />
          <span>{accent}</span>
        </Heading>
        <p className="approved-hero-description">{description}</p>
      </div>
      <a className="approved-hero-action" href={action.href}>
        {action.label}
        <ArrowDown size={15} aria-hidden="true" />
      </a>
      {effect && (
        <Button
          variant="outline"
          size="sm"
          className="approved-hero-motion-toggle"
          onClick={() => setMotionPaused((paused) => !paused)}
        >
          {motionPaused ? "Play" : "Pause"} {effect.type === "mist" ? "mist" : "parallax"}
        </Button>
      )}
    </section>
  )
}
