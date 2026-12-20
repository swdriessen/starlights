import { Separator, cn } from "ui-framework"
import { StarMark } from "@/components/star-mark"
import "./section-divider.css"

export function ApprovedSectionDivider({ className }: { className?: string }) {
  return (
    <div className={cn("approved-section-divider", className)} aria-hidden="true">
      <Separator className="approved-section-divider-line" />
      <StarMark />
      <Separator className="approved-section-divider-line" />
    </div>
  )
}
