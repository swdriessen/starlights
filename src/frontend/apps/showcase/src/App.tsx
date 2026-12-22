import { ButtonShowcase } from "./showcases/button"
import { CheckboxShowcase } from "./showcases/checkbox"
import { IconButtonShowcase } from "./showcases/icon-button"
import { TypographyShowcase } from "./showcases/typography"
import { AbilitiesExample } from "./showcases/components/abilities-example"
import { CharacterOverviewExample } from "./showcases/components/character-overview-example"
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
  CampaignShowcasePage,
  LandingFooterPage,
} from "./pages/component-pages"
import { useEffect, useState, type ReactNode } from "react"
import { ArrowLeft, ArrowRight, Moon, Sun } from "lucide-react"
import { Badge, Button, NativeSelect, NativeSelectOption, useTheme } from "ui-framework"

type ShowcaseSection = {
  id: string
  label: string
  description: string
  group: "Landing page" | "Character builder" | "Core components"
  render: () => ReactNode
}

const showcaseSections: ShowcaseSection[] = [
  {
    id: "hero",
    label: "LandingHero",
    description: "Full-viewport artwork and title treatment.",
    group: "Landing page",
    render: () => <HeroPage />,
  },
  {
    id: "landing-header",
    label: "LandingHeader",
    description: "Navigation and primary action over the hero.",
    group: "Landing page",
    render: () => <LandingHeaderPage />,
  },
  {
    id: "landing-action",
    label: "LandingAction",
    description: "Outline and solid landing actions with centered labels.",
    group: "Landing page",
    render: () => <LandingActionPage />,
  },
  {
    id: "tools",
    label: "ToolsShowcase",
    description: "Featured and planned tool cards.",
    group: "Landing page",
    render: () => <ToolsShowcasePage />,
  },
  {
    id: "exploring",
    label: "ExploringShowcase",
    description: "Exploratory concept cards with status badges.",
    group: "Landing page",
    render: () => <ExploringShowcasePage />,
  },
  {
    id: "adventure-callout",
    label: "AdventureCallout",
    description: "Centered cinematic call to action.",
    group: "Landing page",
    render: () => <AdventureCalloutPage />,
  },
  {
    id: "campaign-showcase",
    label: "CampaignShowcase",
    description: "Interactive campaign preview carousel.",
    group: "Landing page",
    render: () => <CampaignShowcasePage />,
  },
  {
    id: "landing-footer",
    label: "LandingFooter",
    description: "Responsive footer and navigation.",
    group: "Landing page",
    render: () => <LandingFooterPage />,
  },
  {
    id: "status-badge",
    label: "StatusBadge",
    description: "Development, planned, exploring and AI statuses.",
    group: "Landing page",
    render: () => <StatusBadgePage />,
  },
  {
    id: "section-divider",
    label: "SectionDivider",
    description: "Gold star mark separated by fine rules.",
    group: "Landing page",
    render: () => <SectionDividerPage />,
  },
  {
    id: "button",
    label: "Button",
    description: "Primary, outline, ghost and destructive actions.",
    group: "Core components",
    render: () => <ButtonShowcase />,
  },
  {
    id: "checkbox",
    label: "Checkbox",
    description: "Checkbox states and field layouts.",
    group: "Core components",
    render: () => <CheckboxShowcase />,
  },
  {
    id: "icon-button",
    label: "Icon Button",
    description: "Icon-led actions and icon-only sizes.",
    group: "Core components",
    render: () => <IconButtonShowcase />,
  },
  {
    id: "typography",
    label: "Typography",
    description: "Headings, paragraphs and supporting text.",
    group: "Core components",
    render: () => <TypographyShowcase />,
  },
  {
    id: "theme",
    label: "Theme Toggle",
    description: "Light and dark theme control.",
    group: "Core components",
    render: () => <ThemeTogglePage />,
  },
  {
    id: "abilities",
    label: "Abilities",
    description: "Character ability scores and modifiers.",
    group: "Character builder",
    render: () => <AbilitiesExample />,
  },
  {
    id: "character-grid",
    label: "Character Grid",
    description: "Character collection cards and actions.",
    group: "Character builder",
    render: () => <CharacterOverviewExample />,
  },
]

export function App() {
  const [activeId, setActiveId] = useState(() => window.location.hash.slice(1) || "hero")
  const { theme, setTheme } = useTheme()

  useEffect(() => {
    const handleHashChange = () => setActiveId(window.location.hash.slice(1) || "hero")
    window.addEventListener("hashchange", handleHashChange)
    return () => window.removeEventListener("hashchange", handleHashChange)
  }, [])

  const activeIndex = Math.max(0, showcaseSections.findIndex((section) => section.id === activeId))
  const active = showcaseSections[activeIndex] ?? showcaseSections[0]

  const navigate = (id: string) => {
    window.location.hash = id
  }

  const groups = ["Landing page", "Character builder", "Core components"] as const

  return (
    <div className="grid min-h-svh grid-cols-1 lg:grid-cols-[260px_minmax(0,1fr)]">
      <aside className="sticky top-0 hidden h-svh border-r border-border/80 bg-card/40 p-4 lg:block">
        <div className="mb-6 flex items-center justify-between px-2">
          <span className="text-sm font-semibold">ui-framework</span>
          <Badge variant="outline">Showcase</Badge>
        </div>
        <nav className="flex h-[calc(100%-56px)] flex-col overflow-y-auto" aria-label="Component groups">
          {groups.map((group) => (
            <div className="mb-5" key={group}>
              <p className="mb-2 px-2 text-xs font-semibold tracking-wide text-muted-foreground uppercase">{group}</p>
              <div className="flex flex-col gap-1">
                {showcaseSections.filter((section) => section.group === group).map((section) => (
                  <button
                    key={section.id}
                    type="button"
                    onClick={() => navigate(section.id)}
                    className={`rounded-md px-2 py-2 text-left text-sm transition-colors ${
                      section.id === active.id
                        ? "bg-accent text-accent-foreground"
                        : "text-muted-foreground hover:bg-muted hover:text-foreground"
                    }`}
                  >
                    {section.label}
                  </button>
                ))}
              </div>
            </div>
          ))}
        </nav>
      </aside>

      <main className="min-w-0">
        <header className="sticky top-0 z-20 flex h-14 items-center justify-between border-b border-border/80 bg-background/95 px-6 backdrop-blur">
          <div className="hidden min-w-0 lg:block">
            <p className="truncate text-sm font-medium">{active.group} / {active.label}</p>
          </div>
          <NativeSelect
            className="w-[180px] lg:hidden"
            aria-label="Select component"
            value={active.id}
            onChange={(event) => navigate(event.target.value)}
          >
            {groups.map((group) => (
              <optgroup key={group} label={group}>
                {showcaseSections.filter((section) => section.group === group).map((section) => (
                  <NativeSelectOption key={section.id} value={section.id}>{section.label}</NativeSelectOption>
                ))}
              </optgroup>
            ))}
          </NativeSelect>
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
            <Button
              variant="outline"
              size="icon"
              aria-label="Toggle theme"
              onClick={() => setTheme(theme === "dark" ? "light" : "dark")}
            >
              {theme === "dark" ? <Sun /> : <Moon />}
            </Button>
          </div>
        </header>
        <div className="p-6">
          {active.render()}
        </div>
      </main>
    </div>
  )
}

export default App
