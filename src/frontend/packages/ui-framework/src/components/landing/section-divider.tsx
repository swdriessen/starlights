import type { ComponentPropsWithoutRef } from "react"
import { Orbit } from "lucide-react"
import { Separator } from "../ui/separator"
import { cn } from "../../lib/utils"
import "./section-divider.css"

export type SectionDividerProps = ComponentPropsWithoutRef<"div">

export function SectionDivider({ className, ...props }: SectionDividerProps) {
  return (
    <div {...props} className={cn("section-divider", className)} aria-hidden="true">
      <Separator className="section-divider-line" />
      <Orbit strokeWidth={1.8} aria-hidden="true" />
      <Separator className="section-divider-line" />
    </div>
  )
}
