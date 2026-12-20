import { useId, type ComponentProps, type CSSProperties, type ReactNode } from "react"
import { cn } from "ui-framework"
import { StatusBadge } from "@/components/approved/status-badge/status-badge"
import "./exploring-showcase.css"

export type ExploringShowcaseItem = {
  title: string
  description: string
  image: string
  imagePosition?: CSSProperties["objectPosition"]
  aiLabel?: string
}

export type ExploringShowcaseProps = Omit<ComponentProps<"section">, "title" | "children"> & {
  title: ReactNode
  description: string
  statusLabel: string
  items: readonly ExploringShowcaseItem[]
}

export function ExploringShowcase({
  title,
  description,
  statusLabel,
  items,
  className,
  ...props
}: ExploringShowcaseProps) {
  const headingId = useId()

  return (
    <div className="exploring-showcase-wrapper">
      <section {...props} className={cn("exploring-showcase", className)} aria-labelledby={headingId}>
        <header className="exploring-showcase-heading">
          <h2 id={headingId}>{title}</h2>
          <p>{description}</p>
        </header>
        <div className="exploring-showcase-grid">
          {items.map((item) => (
            <article className="exploring-showcase-card" key={item.title}>
              <img src={item.image} alt="" loading="lazy" style={{ objectPosition: item.imagePosition }} />
              <span className="exploring-showcase-statuses">
                <StatusBadge status="exploring" label={statusLabel} />
                {item.aiLabel && <StatusBadge status="ai" label={item.aiLabel} />}
              </span>
              <div className="exploring-showcase-copy">
                <h3>{item.title}</h3>
                <p>{item.description}</p>
              </div>
            </article>
          ))}
        </div>
      </section>
    </div>
  )
}
