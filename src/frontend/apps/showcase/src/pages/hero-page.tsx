import { Badge, Card, CardContent, CardHeader, CardTitle, LandingHero, Separator } from "ui-framework"

const usageExample = `<LandingHero
  image="/images/landing-page.webp"
  imagePosition="center 42%"
  eyebrow="Project Starlights"
  title="A tabletop role-playing"
  accent="toolset"
  description="Starlights is a work-in-progress tabletop role-playing toolset."
  action={{ href: "#tools", label: "Explore toolset" }}
/>`

export default function HeroPage() {
  return (
    <main className="mx-auto flex min-h-svh w-full max-w-[1180px] flex-col gap-8 px-5 py-8 sm:px-8">
      <header className="flex flex-col gap-3">
        <div className="flex items-center gap-3">
          <Badge variant="outline">ui-framework</Badge>
          <Badge variant="outline">Landing</Badge>
        </div>
        <h1 className="text-3xl font-semibold tracking-tight">LandingHero</h1>
        <p className="max-w-2xl text-sm leading-6 text-muted-foreground">
          A full-width landing hero with artwork, restrained overlays, title treatment and an anchor action.
        </p>
      </header>

      <Card className="landing-showcase-preview overflow-hidden p-0">
        <CardHeader className="border-b border-border/80">
          <CardTitle className="text-sm">Preview</CardTitle>
        </CardHeader>
        <CardContent className="p-0">
          <LandingHero
            className="landing-hero-demo"
            image="/images/landing-page.webp"
            imagePosition="center 42%"
            eyebrow="Project Starlights"
            title="A tabletop role-playing"
            accent="toolset"
            description="Starlights is a work-in-progress online toolset for tabletop role-playing games."
            action={{ href: "#preview", label: "Explore toolset" }}
          />
        </CardContent>
      </Card>

      <div className="grid gap-6 lg:grid-cols-[minmax(0,1fr)_280px]">
        <Card>
          <CardHeader>
            <CardTitle>Usage</CardTitle>
          </CardHeader>
          <CardContent>
            <pre className="overflow-x-auto rounded-lg border border-border/80 bg-muted p-4 text-xs leading-6">
              <code>{usageExample}</code>
            </pre>
          </CardContent>
        </Card>

        <Card>
          <CardHeader>
            <CardTitle>Props</CardTitle>
          </CardHeader>
          <CardContent className="flex flex-col gap-3 text-sm">
            <div><strong className="block">eyebrow</strong><span className="text-muted-foreground">string</span></div>
            <Separator />
            <div><strong className="block">title / accent</strong><span className="text-muted-foreground">ReactNode</span></div>
            <Separator />
            <div><strong className="block">image</strong><span className="text-muted-foreground">string</span></div>
            <Separator />
            <div><strong className="block">action</strong><span className="text-muted-foreground">{"{ href, label }"}</span></div>
            <Separator />
            <div><strong className="block">transition</strong><span className="text-muted-foreground">sweep | angle | fade</span></div>
          </CardContent>
        </Card>
      </div>
    </main>
  )
}
