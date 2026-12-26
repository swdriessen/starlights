import type { ComponentPropsWithoutRef, ReactNode } from "react"
import { Orbit } from "lucide-react"
import { cn } from "../../lib/utils"
import { LandingAction } from "./landing-action"
import "./landing-header.css"

export type LandingHeaderProps = Omit<ComponentPropsWithoutRef<"header">, "children"> & {
  brand: { label: string; href: string; homeLabel?: string }
  links: readonly { label: string; href: string }[]
  action?: { label: string; href: string }
  logo?: ReactNode
  navigationLabel?: string
}

export function LandingHeader({
  brand,
  links,
  action,
  logo = <Orbit strokeWidth={1.8} aria-hidden="true" />,
  navigationLabel = "Main navigation",
  className,
  ...props
}: LandingHeaderProps) {
  return (
    <header {...props} className={cn("landing-header", className)}>
      <a className="header-brand" href={brand.href} aria-label={brand.homeLabel ?? `${brand.label} home`}>
        {logo}
        <span>{brand.label}</span>
      </a>
      <nav className="header-nav" aria-label={navigationLabel}>
        {links.map((link) => (
          <a key={`${link.href}-${link.label}`} href={link.href}>{link.label}</a>
        ))}
      </nav>
      {action && (
        <div className="header-actions">
          <LandingAction className="header-action" href={action.href} label={action.label} variant="outline" size="sm" />
        </div>
      )}
    </header>
  )
}
