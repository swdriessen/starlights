import { Badge } from "../ui/badge"
import { cn } from "../../lib/utils"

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
