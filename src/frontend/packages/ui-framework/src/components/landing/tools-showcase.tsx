import { useId, type ComponentProps, type CSSProperties, type ReactNode } from "react"
import { ChevronRight } from "lucide-react"
import { cn } from "../../lib/utils"
import { StatusBadge } from "./status-badge"
import "./tools-showcase.css"

export type ToolsShowcaseItem = {
  title: string
  description: string
  image: string
  imagePosition?: CSSProperties["objectPosition"]
  href: string
  linkLabel: string
  statusLabel: string
  status: "development" | "planned"
}

export type ToolsShowcaseProps = Omit<ComponentProps<"section">, "title" | "children"> & {
  title: ReactNode
  description: string
  featured: ToolsShowcaseItem
  items: readonly ToolsShowcaseItem[]
}

function ToolCard({ item, featured = false }: { item: ToolsShowcaseItem; featured?: boolean }) {
  return (
    <a className={cn("tools-showcase-card", featured && "tools-showcase-card-featured")} href={item.href}>
      <img src={item.image} alt="" loading="lazy" style={{ objectPosition: item.imagePosition }} />
      <StatusBadge status={item.status} label={item.statusLabel} className="tools-showcase-status" />
      <div className="tools-showcase-copy">
        <h3>{item.title}</h3>
        <p>{item.description}</p>
        <span className="tools-showcase-link">
          <span>{item.linkLabel}</span>
          <ChevronRight size={featured ? 18 : 16} aria-hidden="true" />
        </span>
      </div>
    </a>
  )
}

export function ToolsShowcase({ title, description, featured, items, className, ...props }: ToolsShowcaseProps) {
  const headingId = useId()
  return (
    <div className="tools-showcase-wrapper mx-auto w-full container px-5 sm:px-8">
      <section {...props} className={cn("tools-showcase", className)} aria-labelledby={headingId}>
        <header className="tools-showcase-heading">
          <h2 id={headingId}>{title}</h2>
          <p>{description}</p>
        </header>
        <div className="tools-showcase-grid">
          <ToolCard item={featured} featured />
          <div className="tools-showcase-list">
            {items.map((item) => <ToolCard item={item} key={item.title} />)}
          </div>
        </div>
      </section>
    </div>
  )
}
