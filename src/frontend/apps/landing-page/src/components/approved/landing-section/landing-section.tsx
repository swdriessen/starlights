import type { ComponentPropsWithoutRef } from "react"
import { cn } from "ui-framework"
import "./landing-section.css"

export type LandingSectionProps = ComponentPropsWithoutRef<"section">

export function LandingSection({ className, ...props }: LandingSectionProps) {
  return <section {...props} className={cn("approved-landing-section", className)} />
}
