import type { ReactNode } from "react"

type ShowcaseContainerProps = {
  title: string
  description?: string
  children: ReactNode
}

export function ShowcaseContainer({
  children,
}: ShowcaseContainerProps) {
  return <>{children}</>
}
