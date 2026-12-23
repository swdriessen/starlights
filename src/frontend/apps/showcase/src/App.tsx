import { ButtonShowcase } from "./showcases/button"
import { CheckboxShowcase } from "./showcases/checkbox"
import { IconButtonShowcase } from "./showcases/icon-button"
import { TypographyShowcase } from "./showcases/typography"
import { AbilitiesExample } from "./showcases/components/abilities-example"
import { CharacterOverviewExample } from "./showcases/components/character/character-overview-example"
import { CharacterLineupExample } from "./showcases/components/character/character-lineup-example"
import { CharacterSplitExample } from "./showcases/components/character/character-split-example"
import HeroPage from "./pages/hero-page"
import {
  LandingHeaderPage,
  LandingActionPage,
  SectionDividerPage,
  StatusBadgePage,
  ThemeTogglePage,
  ToolsShowcasePage,
  ExploringShowcasePage,
  AdventureCalloutPage,
  AdventureCalloutCampaignPage,
  CampaignShowcasePage,
  LandingFooterPage,
} from "./pages/component-pages"
import { useEffect, useState, type ReactNode } from "react"
import { ArrowLeft, ArrowRight } from "lucide-react"
import {
  Badge,
  Button,
  Sidebar,
  SidebarContent,
  SidebarGroup,
  SidebarGroupLabel,
  SidebarHeader,
  SidebarInset,
  SidebarMenu,
  SidebarMenuButton,
  SidebarMenuItem,
  SidebarProvider,
  SidebarTrigger,
  useSidebar,
} from "ui-framework"
import { ComponentPreview } from "./components/component-preview"
import landingSource from "./pages/component-pages.tsx?raw"
import heroSource from "./pages/hero-page.tsx?raw"
import buttonSource from "./showcases/button.tsx?raw"
import checkboxSource from "./showcases/checkbox.tsx?raw"
import iconButtonSource from "./showcases/icon-button.tsx?raw"
import typographySource from "./showcases/typography.tsx?raw"
import abilitiesSource from "./showcases/components/abilities-example.tsx?raw"
import characterSource from "./showcases/components/character/character-overview-example.tsx?raw"
import characterLineupSource from "./showcases/components/character/character-lineup-example.tsx?raw"
import characterSplitSource from "./showcases/components/character/character-split-example.tsx?raw"

type ShowcaseSection = {
  id: string
  label: string
  description: string
  group: "Landing page" | "Character builder" | "Core components"
  source: string
  render: () => ReactNode
  variants?: { id: string; label: string; source: string; render: () => ReactNode }[]
}

function landingExampleSource(name: string) {
  const source = landingSource.replaceAll("\r\n", "\n")
  const start = source.indexOf(`export function ${name}(`)
  if (start < 0) throw new Error(`Missing showcase example source: ${name}`)
  const end = source.indexOf("\nexport function ", start + 1)
  const imports = source.slice(0, source.indexOf("\n\n"))
  return `${imports}\n\n${source.slice(start, end < 0 ? undefined : end).trim()}`
}

const showcaseSections: ShowcaseSection[] = [
  {
    id: "hero",
    label: "LandingHero",
    description: "Full-viewport artwork and title treatment.",
    group: "Landing page",
    render: () => <HeroPage />,
    source: heroSource,
  },
  {
    id: "landing-header",
    label: "LandingHeader",
    description: "Navigation and primary action over the hero.",
    group: "Landing page",
    render: () => <LandingHeaderPage />,
    source: landingExampleSource("LandingHeaderPage"),
  },
  {
    id: "landing-action",
    label: "LandingAction",
    description: "Outline and solid landing actions with centered labels.",
    group: "Landing page",
    render: () => <LandingActionPage />,
    source: landingExampleSource("LandingActionPage"),
  },
  {
    id: "tools",
    label: "ToolsShowcase",
    description: "Featured and planned tool cards.",
    group: "Landing page",
    render: () => <ToolsShowcasePage />,
    source: landingExampleSource("ToolsShowcasePage"),
  },
  {
    id: "exploring",
    label: "ExploringShowcase",
    description: "Exploratory concept cards with status badges.",
    group: "Landing page",
    render: () => <ExploringShowcasePage />,
    source: landingExampleSource("ExploringShowcasePage"),
  },
  {
    id: "adventure-callout",
    label: "AdventureCallout",
    description: "Centered cinematic call to action.",
    group: "Landing page",
    render: () => <AdventureCalloutPage />,
    source: landingExampleSource("AdventureCalloutPage"),
    variants: [
      {
        id: "campaign",
        label: "Campaign",
        source: landingExampleSource("AdventureCalloutCampaignPage"),
        render: () => <AdventureCalloutCampaignPage />,
      },
    ],
  },
  {
    id: "campaign-showcase",
    label: "CampaignShowcase",
    description: "Interactive campaign preview carousel.",
    group: "Landing page",
    render: () => <CampaignShowcasePage />,
    source: landingExampleSource("CampaignShowcasePage"),
  },
  {
    id: "landing-footer",
    label: "LandingFooter",
    description: "Responsive footer and navigation.",
    group: "Landing page",
    render: () => <LandingFooterPage />,
    source: landingExampleSource("LandingFooterPage"),
  },
  {
    id: "status-badge",
    label: "StatusBadge",
    description: "Development, planned, exploring and AI statuses.",
    group: "Landing page",
    render: () => <StatusBadgePage />,
    source: landingExampleSource("StatusBadgePage"),
  },
  {
    id: "section-divider",
    label: "SectionDivider",
    description: "Gold Orbit icon separated by fine rules.",
    group: "Landing page",
    render: () => <SectionDividerPage />,
    source: landingExampleSource("SectionDividerPage"),
  },
  {
    id: "button",
    label: "Button",
    description: "Primary, outline, ghost and destructive actions.",
    group: "Core components",
    render: () => <ButtonShowcase />,
    source: buttonSource,
  },
  {
    id: "checkbox",
    label: "Checkbox",
    description: "Checkbox states and field layouts.",
    group: "Core components",
    render: () => <CheckboxShowcase />,
    source: checkboxSource,
  },
  {
    id: "icon-button",
    label: "Icon Button",
    description: "Icon-led actions and icon-only sizes.",
    group: "Core components",
    render: () => <IconButtonShowcase />,
    source: iconButtonSource,
  },
  {
    id: "typography",
    label: "Typography",
    description: "Headings, paragraphs and supporting text.",
    group: "Core components",
    render: () => <TypographyShowcase />,
    source: typographySource,
  },
  {
    id: "theme",
    label: "Theme Toggle",
    description: "Light and dark theme control.",
    group: "Core components",
    render: () => <ThemeTogglePage />,
    source: landingExampleSource("ThemeTogglePage"),
  },
  {
    id: "abilities",
    label: "Abilities",
    description: "Character ability scores and modifiers.",
    group: "Character builder",
    render: () => <AbilitiesExample />,
    source: abilitiesSource,
  },
  {
    id: "character-grid",
    label: "Character Grid",
    description: "Character collection cards and actions.",
    group: "Character builder",
    render: () => <CharacterOverviewExample />,
    source: characterSource,
    variants: [{
      id: "lineup",
      label: "Full-width character lineup",
      render: () => <CharacterLineupExample />,
      source: characterLineupSource,
    }, {
      id: "split",
      label: "Split character cards",
      render: () => <CharacterSplitExample />,
      source: characterSplitSource,
    }],
  },
]

export function App() {
  const [activeId, setActiveId] = useState(() => window.location.hash.slice(1) || "hero")
  const previewId = new URLSearchParams(window.location.search).get("preview")
  const variantId = new URLSearchParams(window.location.search).get("variant")

  useEffect(() => {
    const handleHashChange = () => {
      const id = window.location.hash.slice(1)
      if (previewId && window.parent !== window && id !== previewId && showcaseSections.some((section) => section.id === id)) {
        window.parent.location.hash = id
        return
      }
      setActiveId(id || "hero")
    }
    window.addEventListener("hashchange", handleHashChange)
    return () => window.removeEventListener("hashchange", handleHashChange)
  }, [previewId])

  const activeIndex = Math.max(0, showcaseSections.findIndex((section) => section.id === (previewId ?? activeId)))
  const active = showcaseSections[activeIndex] ?? showcaseSections[0]

  if (previewId) {
    const example = active.variants?.find((variant) => variant.id === variantId) ?? active
    return <div className="showcase-preview-document p-4 sm:p-6">{example.render()}</div>
  }

  return (
    <SidebarProvider>
      <ShowcaseShell active={active} activeIndex={activeIndex} />
    </SidebarProvider>
  )
}

function ShowcaseShell({ active, activeIndex }: { active: ShowcaseSection; activeIndex: number }) {
  const { setOpenMobile, openMobile, isMobile, open } = useSidebar()
  const navigate = (id: string) => {
    window.location.hash = id
    setOpenMobile(false)
  }

  const groups = ["Landing page", "Character builder", "Core components"] as const

  return (
    <>
      <Sidebar collapsible="offcanvas">
        <SidebarHeader className="h-16 flex-row items-center justify-between px-4">
          <span className="text-sm font-semibold">ui-framework</span>
          <Badge variant="outline">Showcase</Badge>
        </SidebarHeader>
        <SidebarContent>
          <nav aria-label="Component groups">
            {groups.map((group) => (
              <SidebarGroup key={group}>
                <SidebarGroupLabel>{group}</SidebarGroupLabel>
                <SidebarMenu>
                  {showcaseSections.filter((section) => section.group === group).map((section) => (
                    <SidebarMenuItem key={section.id}>
                      <SidebarMenuButton
                        onClick={() => navigate(section.id)}
                        isActive={section.id === active.id}
                        aria-current={section.id === active.id ? "page" : undefined}
                      >
                        {section.label}
                      </SidebarMenuButton>
                    </SidebarMenuItem>
                  ))}
                </SidebarMenu>
              </SidebarGroup>
            ))}
          </nav>
        </SidebarContent>
      </Sidebar>

      <SidebarInset className="min-w-0">
        <header className="sticky top-0 z-20 flex h-16 items-center justify-between gap-4 border-b bg-background/95 px-4 backdrop-blur sm:px-8">
          <div className="flex min-w-0 items-center gap-3">
            <SidebarTrigger aria-label="Toggle component sidebar" aria-expanded={isMobile ? openMobile : open} />
            <p className="truncate text-xs text-muted-foreground">{active.group}<span className="hidden sm:inline"> / {active.label}</span></p>
          </div>
          <div className="flex items-center gap-2">
            <Button
              variant="outline"
              size="icon"
              aria-label="Previous component"
              disabled={activeIndex === 0}
              onClick={() => navigate(showcaseSections[activeIndex - 1].id)}
            >
              <ArrowLeft />
            </Button>
            <Button
              variant="outline"
              size="icon"
              aria-label="Next component"
              disabled={activeIndex === showcaseSections.length - 1}
              onClick={() => navigate(showcaseSections[activeIndex + 1].id)}
            >
              <ArrowRight />
            </Button>
          </div>
        </header>
        <section className="mx-auto flex w-full max-w-[1480px] flex-col gap-8 p-4 py-8 sm:p-8 lg:p-10">
          <div className="flex flex-col gap-2">
            <h1 className="text-2xl font-semibold tracking-tight">{active.label}</h1>
            <p className="text-sm text-muted-foreground">{active.description}</p>
          </div>
          <ComponentPreview key={active.id} id={active.id} title={active.label} source={active.source} />
          {active.variants?.map((variant) => (
            <div key={`${active.id}-${variant.id}`} className="flex flex-col gap-4">
              <h2 className="text-lg font-semibold">{variant.label}</h2>
              <ComponentPreview id={active.id} variant={variant.id} title={`${active.label} ${variant.label}`} source={variant.source} />
            </div>
          ))}
        </section>
      </SidebarInset>
    </>
  )
}

export default App
