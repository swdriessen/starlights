import { useId, type CSSProperties, type ReactNode } from "react"
import { LandingAction } from "./landing-action"
import "./adventure-callout.css"

export type AdventureCalloutProps = {
  title: ReactNode
  description: string
  image: string
  imagePosition?: CSSProperties["objectPosition"]
  action: { href: string; label: string; ariaLabel?: string }
}

export function AdventureCallout({ title, description, image, imagePosition, action }: AdventureCalloutProps) {
  const headingId = useId()
  return (
    <section className="adventure-callout" aria-labelledby={headingId}>
      <img src={image} alt="" loading="lazy" style={{ objectPosition: imagePosition }} />
      <div className="adventure-callout-copy">
        <h2 id={headingId}>{title}</h2>
        <p>{description}</p>
        <LandingAction href={action.href} label={action.label} aria-label={action.ariaLabel} className="adventure-callout-action" />
      </div>
    </section>
  )
}
