import type { ComponentPropsWithoutRef } from "react"
import { ArrowRight } from "lucide-react"
import { buttonVariants } from "../ui/button"
import { cn } from "../../lib/utils"
import "./landing-action.css"

export type LandingActionProps = Omit<ComponentPropsWithoutRef<"a">, "children"> & {
  href: string
  label: string
  variant?: "outline" | "solid"
  size?: "sm" | "default"
}

export function LandingAction({ label, variant = "solid", size = "default", className, ...props }: LandingActionProps) {
  return (
    <a
      {...props}
      className={cn(buttonVariants({ variant: variant === "outline" ? "outline" : "default", size: "lg" }), "landing-action", className)}
      data-variant={variant}
      data-size={size}
    >
      <span className="landing-action-label">{label}</span>
      <ArrowRight data-icon="inline-end" aria-hidden="true" />
    </a>
  )
}
