export function StarMark({ className = "" }: { className?: string }) {
  return (
    <svg className={className} viewBox="0 0 40 40" fill="none" aria-hidden="true">
      <path d="M20 1.5 23.6 16.4 38.5 20l-14.9 3.6L20 38.5l-3.6-14.9L1.5 20l14.9-3.6L20 1.5Z" fill="currentColor" />
      <circle cx="20" cy="20" r="3" fill="var(--background, oklch(0.175 0.012 285))" />
    </svg>
  )
}
