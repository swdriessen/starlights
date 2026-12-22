import { useState } from "react"
import { Code, Eye, Monitor, Moon, Smartphone, Sun } from "lucide-react"
import { Button, Tabs, TabsContent, TabsList, TabsTrigger, ToggleGroup, ToggleGroupItem, useTheme } from "ui-framework"

export function ComponentPreview({ id, title, source, variant }: { id: string; title: string; source: string; variant?: string }) {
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
        <div className="showcase-preview-canvas bg-muted p-4 sm:p-6" data-viewport={viewport}>
          <iframe
            title={`${title} preview`}
            src={`?preview=${encodeURIComponent(id)}${variant ? `&variant=${encodeURIComponent(variant)}` : ""}`}
            className="mx-auto block box-content h-[800px] w-[calc(100%_-_2px)] min-w-0 rounded-lg border bg-background data-[viewport=mobile]:h-[844px] data-[viewport=mobile]:max-w-[390px]"
            data-viewport={viewport}
          />
        </div>
      </TabsContent>
      <TabsContent value="code" className="min-w-0">
        <pre className="max-h-[42rem] overflow-auto bg-background p-6 text-xs leading-6"><code>{source}</code></pre>
      </TabsContent>
    </Tabs>
  )
}
