import type { ComponentPropsWithoutRef } from "react"
import { Separator } from "../ui/separator"
import { cn } from "../../lib/utils"
import { StarMark } from "./star-mark"
import "./section-divider.css"

export type SectionDividerProps = ComponentPropsWithoutRef<"div">

export function SectionDivider({ className, ...props }: SectionDividerProps) {
  return (
    <div {...props} className={cn("approved-section-divider", className)} aria-hidden="true">
      <Separator className="approved-section-divider-line" />
      <StarMark />
      <Separator className="approved-section-divider-line" />
    </div>
  )
}
