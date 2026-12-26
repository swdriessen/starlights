import { HeartIcon, Trash2Icon } from "lucide-react"
import type { ReactNode } from "react"

import {
  AlertDialog,
  AlertDialogAction,
  AlertDialogCancel,
  AlertDialogContent,
  AlertDialogDescription,
  AlertDialogFooter,
  AlertDialogHeader,
  AlertDialogTitle,
} from "@/components/ui/alert-dialog"
import { Button } from "@/components/ui/button"
import {
  Tooltip,
  TooltipContent,
  TooltipTrigger,
} from "@/components/ui/tooltip"
import { cn } from "@/lib/utils"
import type { CharacterCardData, CharacterCardSize } from "./use-character-cards"

const buttonSizes = {
  sm: { text: "sm", icon: "icon-sm" },
  md: { text: "default", icon: "icon" },
  lg: { text: "lg", icon: "icon-lg" },
} as const

export function CharacterHeartButton({
  name,
  isHearted,
  isVisible,
  onToggle,
  className,
}: {
  name: string
  isHearted: boolean
  isVisible: boolean
  onToggle: () => void
  className?: string
}) {
  return (
    <Button
      size="icon"
      variant="ghost"
      aria-label={`Favorite ${name}`}
      aria-pressed={isHearted}
      className={cn(
        "transition-all duration-300",
        isHearted || isVisible
          ? "translate-y-0 opacity-100"
          : "pointer-events-none -translate-y-2 opacity-0",
        className
      )}
      onClick={onToggle}
    >
      <HeartIcon
        className={cn(
          "size-5 transition-colors duration-200",
          isHearted
            ? "fill-red-500 text-red-500"
            : "fill-transparent text-red-400"
        )}
      />
    </Button>
  )
}

const statLayouts = {
  columns: { list: "flex-wrap gap-x-4", item: "flex-col", value: "text-sm" },
  inline: {
    list: "flex-wrap gap-x-2.5",
    item: "items-baseline gap-1",
    value: "text-xs",
  },
  rows: {
    list: "flex-col gap-1",
    item: "items-baseline justify-between gap-2",
    value: "text-sm leading-tight",
  },
} as const

export function CharacterStats({
  stats,
  layout,
}: {
  stats: CharacterCardData["stats"]
  layout: keyof typeof statLayouts
}) {
  if (!stats?.length) return null
  const styles = statLayouts[layout]

  return (
    <dl className={cn("flex", styles.list)}>
      {stats.map((stat) => (
        <div key={stat.label} className={cn("flex", styles.item)}>
          <dt className="text-xs text-muted-foreground">{stat.label}</dt>
          <dd className={cn("font-bold tabular-nums", styles.value)}>
            {stat.value}
          </dd>
        </div>
      ))}
    </dl>
  )
}

export function CharacterActions({
  name,
  label,
  icon,
  variant = "default",
  size,
  isStacked = false,
  onOpen,
  onDelete,
}: {
  name: string
  label: string
  icon?: ReactNode
  variant?: "default" | "outline"
  size: CharacterCardSize
  isStacked?: boolean
  onOpen: () => void
  onDelete: () => void
}) {
  const { text, icon: iconSize } = buttonSizes[size]

  return (
    <div
      className={cn(
        "pointer-events-auto flex",
        isStacked ? "flex-col gap-1.5" : "gap-2"
      )}
    >
      <Button
        size={text}
        variant={variant}
        className={isStacked ? "w-full" : "flex-1"}
        aria-label={`${label} ${name}`}
        onClick={onOpen}
      >
        {icon}
        {/* Overpass capitals sit 0.1em above the middle of their line box. */}
        <span className="relative top-[0.1em]">{label}</span>
      </Button>
      <Tooltip>
        <TooltipTrigger
          render={
            <Button
              size={iconSize}
              variant="destructive"
              className={isStacked ? "w-full" : undefined}
              aria-label="Delete Character"
              onClick={onDelete}
            />
          }
        >
          <Trash2Icon />
        </TooltipTrigger>
        <TooltipContent side="top">Delete Character</TooltipContent>
      </Tooltip>
    </div>
  )
}

export function CharacterDeleteDialog({
  name,
  isOpen,
  onClose,
  onDelete,
}: {
  name: string
  isOpen: boolean
  onClose: () => void
  onDelete: () => void
}) {
  return (
    <AlertDialog open={isOpen} onOpenChange={(open) => !open && onClose()}>
      <AlertDialogContent>
        <AlertDialogHeader>
          <AlertDialogTitle>Delete Character</AlertDialogTitle>
          <AlertDialogDescription>
            Are you sure you want to delete <strong>{name}</strong>?
            This action cannot be undone.
          </AlertDialogDescription>
        </AlertDialogHeader>
        <AlertDialogFooter>
          <AlertDialogCancel variant="outline" size="default">
            Cancel
          </AlertDialogCancel>
          <AlertDialogAction
            variant="destructive"
            size="default"
            onClick={onDelete}
          >
            Delete
          </AlertDialogAction>
        </AlertDialogFooter>
      </AlertDialogContent>
    </AlertDialog>
  )
}
