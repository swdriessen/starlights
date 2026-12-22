import type { ComponentPropsWithoutRef, ReactNode } from "react"
import { cn } from "../../lib/utils"
import { LandingAction } from "./landing-action"
import { StarMark } from "./star-mark"
import "./landing-header.css"

export type LandingHeaderProps = Omit<ComponentPropsWithoutRef<"header">, "children"> & {
  brand: { label: string; href: string; homeLabel?: string }
  links: readonly { label: string; href: string }[]
  action: { label: string; href: string }
  logo?: ReactNode
  navigationLabel?: string
}

export function LandingHeader({
  brand,
  links,
  action,
  logo = <StarMark />,
  navigationLabel = "Main navigation",
  className,
  ...props
}: LandingHeaderProps) {
  return (
    <header {...props} className={cn("approved-landing-header", className)}>
      <a className="approved-header-brand" href={brand.href} aria-label={brand.homeLabel ?? `${brand.label} home`}>
        {logo}
        <span>{brand.label}</span>
      </a>
      <nav className="approved-header-nav" aria-label={navigationLabel}>
        {links.map((link) => (
          <a key={`${link.href}-${link.label}`} href={link.href}>{link.label}</a>
        ))}
      </nav>
      <div className="approved-header-actions">
        <LandingAction className="approved-header-action" href={action.href} label={action.label} variant="outline" size="sm" />
      </div>
    </header>
  )
}
