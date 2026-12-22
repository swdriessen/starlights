import { useEffect, useRef, useState } from "react"
import { Code, Eye, Monitor, Moon, Smartphone, Sun } from "lucide-react"
import { Button, Tabs, TabsContent, TabsList, TabsTrigger, ToggleGroup, ToggleGroupItem, useTheme } from "ui-framework"

export function ComponentPreview({ id, title, source }: { id: string; title: string; source: string }) {
  const [viewport, setViewport] = useState<"desktop" | "mobile">(() => matchMedia("(max-width: 767px)").matches ? "mobile" : "desktop")
  const { setTheme } = useTheme()

  return (
    <Tabs defaultValue="preview" className="gap-0 overflow-hidden rounded-xl border">
      <div className="flex flex-wrap items-center justify-between gap-3 border-b bg-background p-4">
        <TabsList aria-label="Example view">
          <TabsTrigger value="preview" data-value="preview"><Eye data-icon="inline-start" />Preview</TabsTrigger>
          <TabsTrigger value="code" data-value="code"><Code data-icon="inline-start" />Code</TabsTrigger>
        </TabsList>
        <div className="flex items-center gap-2">
          <Button variant="outline" size="icon" aria-label="Toggle theme" onClick={() => setTheme(document.documentElement.classList.contains("dark") ? "light" : "dark")}>
            <Sun className="hidden dark:block" />
            <Moon className="dark:hidden" />
          </Button>
          <ToggleGroup
            aria-label="Preview width"
            variant="outline"
            spacing={0}
            value={[viewport]}
            onValueChange={(values) => {
              const next = values[0]
              if (next === "desktop" || next === "mobile") setViewport(next)
            }}
          >
            <ToggleGroupItem value="desktop" aria-label="Desktop preview"><Monitor /></ToggleGroupItem>
            <ToggleGroupItem value="mobile" aria-label="Mobile preview"><Smartphone /></ToggleGroupItem>
          </ToggleGroup>
        </div>
      </div>
      <TabsContent value="preview" className="min-w-0">
        <div className="showcase-preview-canvas overflow-auto bg-muted p-4 sm:p-6" data-viewport={viewport}>
          <PreviewFrame id={id} title={title} viewport={viewport} />
        </div>
      </TabsContent>
      <TabsContent value="code" className="min-w-0">
        <pre className="max-h-[42rem] overflow-auto bg-background p-6 text-xs leading-6"><code>{source}</code></pre>
      </TabsContent>
    </Tabs>
  )
}

function PreviewFrame({ id, title, viewport }: { id: string; title: string; viewport: "desktop" | "mobile" }) {
  const [height, setHeight] = useState(240)
  const observer = useRef<ResizeObserver | null>(null)

  useEffect(() => () => observer.current?.disconnect(), [])

  return (
    <iframe
      title={`${title} preview`}
      src={`?preview=${encodeURIComponent(id)}`}
      className="mx-auto block box-content w-full min-w-[1024px] rounded-lg border bg-background data-[viewport=mobile]:w-[390px] data-[viewport=mobile]:max-w-[calc(100%_-_2px)] data-[viewport=mobile]:min-w-0"
      data-viewport={viewport}
      style={{ height }}
      onLoad={(event) => {
        observer.current?.disconnect()
        const root = event.currentTarget.contentDocument?.getElementById("root")
        if (!root) throw new Error("Showcase preview document did not load")
        observer.current = new ResizeObserver(() => setHeight(Math.max(240, Math.ceil(root.getBoundingClientRect().height))))
        observer.current.observe(root)
      }}
    />
  )
}
