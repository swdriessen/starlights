import { useEffect, useRef, useState } from "react"
import { Check, Code, CopyPlus, Eye, Monitor, Moon, Smartphone, Sun, Trash2, X, type LucideIcon } from "lucide-react"
import { Button, Tabs, TabsContent, TabsList, TabsTrigger, ToggleGroup, ToggleGroupItem, useTheme } from "ui-framework"
import { createRemovalPrompt, createVariantPrompt } from "./example-prompts"

export function ComponentPreview({ id, title, source, variant }: { id: string; title: string; source: string; variant?: string }) {
  const [viewport, setViewport] = useState<"desktop" | "mobile">(() => matchMedia("(max-width: 767px)").matches ? "mobile" : "desktop")
  const { setTheme } = useTheme()
  const example = { id, title, variant }

  return (
    <Tabs defaultValue="preview" className="gap-0 overflow-hidden rounded-xl border">
      <div className="flex flex-wrap items-center justify-between gap-3 border-b bg-background p-4">
        <TabsList aria-label="Example view">
          <TabsTrigger value="preview" data-value="preview"><Eye data-icon="inline-start" />Preview</TabsTrigger>
          <TabsTrigger value="code" data-value="code"><Code data-icon="inline-start" />Code</TabsTrigger>
        </TabsList>
        <div className="flex flex-wrap items-center gap-2">
          <CopyPromptButton label="Variant prompt" description="Copy a prompt to create a variant of this example" icon={CopyPlus} prompt={createVariantPrompt(example)} />
          <CopyPromptButton label="Removal prompt" description="Copy a prompt to remove this example" icon={Trash2} prompt={createRemovalPrompt(example)} />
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
          <PreviewFrame
            title={`${title} preview`}
            src={`?preview=${encodeURIComponent(id)}${variant ? `&variant=${encodeURIComponent(variant)}` : ""}`}
            viewport={viewport}
          />
        </div>
      </TabsContent>
      <TabsContent value="code" className="min-w-0">
        <pre className="max-h-[42rem] overflow-auto bg-background p-6 text-xs leading-6"><code>{source}</code></pre>
      </TabsContent>
    </Tabs>
  )
}

function CopyPromptButton({ label, description, icon: Icon, prompt }: { label: string; description: string; icon: LucideIcon; prompt: string }) {
  const [result, setResult] = useState<"copied" | "failed">()

  useEffect(() => {
    if (!result) return
    const timeout = setTimeout(() => setResult(undefined), 2000)
    return () => clearTimeout(timeout)
  }, [result])

  const copy = async () => {
    try {
      await navigator.clipboard.writeText(prompt)
      setResult("copied")
    } catch {
      setResult("failed")
    }
  }

  const StatusIcon = result === "copied" ? Check : result === "failed" ? X : Icon

  return (
    <>
      <Button variant="outline" title={description} onClick={copy}>
        <StatusIcon data-icon="inline-start" className={result === "failed" ? "text-destructive" : undefined} />
        {label}
      </Button>
      <span role="status" className="sr-only">
        {result === "copied" ? `${label} copied` : result === "failed" ? `${label} could not be copied` : ""}
      </span>
    </>
  )
}

function PreviewFrame({ title, src, viewport }: { title: string; src: string; viewport: "desktop" | "mobile" }) {
  const ref = useRef<HTMLIFrameElement>(null)

  useEffect(() => {
    const frame = ref.current
    if (!frame) return
    let observer: ResizeObserver | undefined
    let pending = 0
    const observeContent = () => {
      observer?.disconnect()
      const content = frame.contentDocument?.body
      if (!content) throw new Error(`Missing preview content: ${title}`)
      frame.style.height = ""
      const resize = () => {
        frame.style.height = `${Math.ceil(content.getBoundingClientRect().height)}px`
      }
      observer = new ResizeObserver(() => {
        cancelAnimationFrame(pending)
        pending = requestAnimationFrame(resize)
      })
      observer.observe(content)
      resize()
    }
    frame.addEventListener("load", observeContent)
    if (frame.contentDocument?.readyState === "complete" && frame.contentDocument.URL !== "about:blank") observeContent()
    return () => {
      frame.removeEventListener("load", observeContent)
      observer?.disconnect()
      cancelAnimationFrame(pending)
    }
  }, [src, title, viewport])

  return (
    <iframe
      ref={ref}
      title={title}
      src={src}
      className="mx-auto block box-content h-[800px] max-h-[800px] w-[calc(100%_-_2px)] min-w-0 rounded-lg border bg-background data-[viewport=mobile]:h-[844px] data-[viewport=mobile]:max-h-[844px] data-[viewport=mobile]:max-w-[390px]"
      data-viewport={viewport}
    />
  )
}
