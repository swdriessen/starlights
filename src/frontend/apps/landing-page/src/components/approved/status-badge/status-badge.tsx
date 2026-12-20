import { Badge, cn } from "ui-framework"
import "./status-badge.css"

export type StatusBadgeProps = {
  label: string
  status: "development" | "planned" | "exploring" | "ai"
  className?: string
}

export function StatusBadge({ label, status, className }: StatusBadgeProps) {
  return (
    <Badge variant="outline" className={cn("status-badge", className)} data-status={status}>
      <span>{label}</span>
    </Badge>
  )
}
