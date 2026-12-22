import { AdventureCallout, Badge, Button, CampaignShowcase, ExploringShowcase, LandingAction, LandingFooter, LandingHeader, SectionDivider, StatusBadge, ToolsShowcase, useTheme } from "ui-framework"
import { Moon, Sun } from "lucide-react"
import type { ReactNode } from "react"

export function LandingHeaderPage() {
  return (
    <ComponentPage title="LandingHeader" description="Page-header navigation for overlays and full-width landing sections.">
      <div className="landing-showcase-preview relative h-24 overflow-hidden rounded-lg">
        <LandingHeader
          brand={{ label: "Starlights", href: "#preview" }}
          links={[
            { label: "Getting Started", href: "#preview" },
            { label: "Beyond", href: "#preview" },
          ]}
          action={{ label: "Explore", href: "#preview" }}
        />
      </div>
    </ComponentPage>
  )
}

export function LandingActionPage() {
  return (
    <ComponentPage title="LandingAction" description="Shared landing links with outline and solid variants, centered lettering and a trailing arrow. Use the small size for header navigation.">
      <div className="landing-showcase-preview flex flex-col gap-6 rounded-lg p-6">
        <div className="flex flex-wrap items-center gap-4">
          <LandingAction href="#landing-action" label="Explore" variant="outline" size="sm" />
          <LandingAction href="#landing-action" label="Explore" size="sm" />
        </div>
        <div className="flex flex-wrap items-center gap-4">
          <LandingAction href="#landing-action" label="Explore the character builder" variant="outline" />
          <LandingAction href="#landing-action" label="Explore the character builder" />
        </div>
        <div className="w-44">
          <LandingAction href="#landing-action" label="Explore the character builder" />
        </div>
      </div>
    </ComponentPage>
  )
}

export function StatusBadgePage() {
  return (
    <ComponentPage title="StatusBadge" description="Concise status labels for development and roadmap states.">
      <div className="flex flex-wrap gap-3">
        <StatusBadge status="development" label="In development" />
        <StatusBadge status="planned" label="Planned" />
        <StatusBadge status="exploring" label="Exploring" />
        <StatusBadge status="ai" label="AI" />
      </div>
    </ComponentPage>
  )
}

export function SectionDividerPage() {
  return (
    <ComponentPage title="SectionDivider" description="A decorative separator using a shared star mark and fine rules.">
      <SectionDivider className="my-8" />
    </ComponentPage>
  )
}

export function ThemeTogglePage() {
  const { theme, setTheme } = useTheme()
  const nextTheme = theme === "dark" ? "light" : "dark"

  return (
    <ComponentPage title="Theme Toggle" description="Switches the framework theme through the shared ThemeProvider.">
      <div className="flex items-center gap-3">
        <Button
          variant="outline"
          onClick={() => setTheme(nextTheme)}
        >
          {nextTheme === "dark" ? <Moon /> : <Sun />}
          Use {nextTheme} theme
        </Button>
        <Badge variant="outline">Current: {theme}</Badge>
      </div>
    </ComponentPage>
  )
}

export function ToolsShowcasePage() {
  return (
    <ComponentPage title="ToolsShowcase" description="A featured tool card paired with a stacked list of planned tools.">
      <div className="landing-showcase-preview overflow-hidden rounded-lg py-12">
        <ToolsShowcase
          title={<>Your table. <em>Your story.</em></>}
          description="Character building first, with campaign management and multiple rulesets planned. These tools are not available yet."
          featured={{
            title: "Bring your hero to life",
            description: "A character builder to take your adventurer from first concept to the details that make them yours.",
            image: "/images/landing-page.webp",
            href: "#preview",
            linkLabel: "Character Builder Roadmap",
            statusLabel: "In development",
            status: "development",
          }}
          items={[
            {
              title: "Keep the party together",
              description: "A campaign manager for your party, session notes, and the story so far.",
              image: "/images/drow.jpg",
              href: "#preview",
              linkLabel: "Campaign Manager Roadmap",
              statusLabel: "Planned",
              status: "planned",
            },
            {
              title: "Find your way to play",
              description: "Support for multiple rulesets, so your group can use the system that fits its next adventure.",
              image: "/images/compendium.jpeg",
              href: "#preview",
              linkLabel: "Rulesets Roadmap",
              statusLabel: "Planned",
              status: "planned",
            },
          ]}
        />
      </div>
    </ComponentPage>
  )
}

export function ExploringShowcasePage() {
  return (
    <ComponentPage title="ExploringShowcase" description="A responsive grid for concepts still being explored.">
      <div className="landing-showcase-preview overflow-hidden rounded-lg py-12">
        <ExploringShowcase
          title={<>Beyond <em>the character sheet.</em></>}
          description="Unexpected treasure, thriving Bastions, and memorable encounters. More possibilities for your table, still being explored."
          statusLabel="Exploring"
          items={[
            { title: "Loot worth the detour", description: "A random loot generator concept for coins, curious treasures, and rewards that make the next discovery feel special.", image: "/images/landing-page.webp" },
            { title: "Bastions with a life of their own", description: "An idea for managing D&D Bastions, from facilities and hirelings to the turns that bring your stronghold to life.", image: "/images/drow.jpg" },
            { title: "Build the next close call", description: "An encounter builder concept for choosing foes, shaping the challenge, and giving every clash a place in your story.", image: "/images/compendium.jpeg" },
            { title: "Spells at your fingertips", description: "A spellbook concept for keeping magical options organized and ready for the moments that matter.", image: "/images/landing-page.webp" },
            { title: "Keep the story between sessions", description: "An idea for session notes that help a party remember clues, unfinished business, and favorite moments.", image: "/images/drow.jpg" },
            { title: "People worth remembering", description: "A way to explore keeping track of the allies, rivals, and curious characters a party meets along the way.", image: "/images/compendium.jpeg" },
          ]}
        />
      </div>
    </ComponentPage>
  )
}

export function AdventureCalloutPage() {
  return (
    <ComponentPage title="AdventureCallout" description="A centered artwork-led call to action.">
      <div className="landing-showcase-preview">
        <AdventureCallout
          title={<>Every adventure<br /><em>starts somewhere.</em></>}
          description="Imagine the hero you will bring to the table, from their first idea to their next adventure."
          image="/images/paladin-fights-dragon.webp"
          action={{ href: "#adventure-callout", label: "Explore the character builder" }}
        />
      </div>
    </ComponentPage>
  )
}

export function CampaignShowcasePage() {
  const players = [
    { name: "Mara", image: "/images/npc-healer.png" },
    { name: "Tarin", image: "/images/character-origins.jpg" },
    { name: "Ivo", image: "/images/bastions.png" },
    { name: "Nessa", image: "/images/campaign-ledger.jpg" },
  ]
  return (
    <ComponentPage title="CampaignShowcase" description="An interactive carousel of fictional campaign previews.">
      <div className="landing-showcase-preview px-5 py-12">
        <CampaignShowcase
          heading="Campaign showcase"
          description="Imagine the stories a party might share."
          previewNote="Fictional campaigns and parties. Campaign management is planned; this is a design preview."
          campaigns={[
            { name: "The Ember Road", setting: "Highlands", description: "A scattered party follows an old road toward a forgotten beacon.", image: "/images/campaign-ledger.jpg", players, dungeonMasters: [players[0]] },
            { name: "The Quiet Citadel", setting: "Northern reaches", description: "Strange lights draw a band of companions to an abandoned stronghold.", image: "/images/bastions.png", players, dungeonMasters: [players[1]] },
            { name: "Beneath New Stars", setting: "The borderlands", description: "Four travelers look for the path home beneath an unfamiliar sky.", image: "/images/character-origins.jpg", players, dungeonMasters: [players[2]] },
          ]}
        />
      </div>
    </ComponentPage>
  )
}

export function LandingFooterPage() {
  return (
    <ComponentPage title="LandingFooter" description="A responsive footer with navigation and a return-to-top action.">
      <div className="landing-showcase-preview">
        <LandingFooter
          brand={{ label: "Starlights", href: "#landing-footer" }}
          description="A tabletop toolset taking shape, beginning with character building."
          signoff="Made for your table."
          groups={[
            { title: "Explore", links: [{ label: "Tools", href: "#tools" }, { label: "Ideas", href: "#exploring" }] },
            { title: "Components", links: [{ label: "Showcase", href: "#landing-footer" }] },
          ]}
          bottomText="Starlights is a work in progress."
          backToTop={{ label: "Back to top", href: "#landing-footer" }}
        />
      </div>
    </ComponentPage>
  )
}

function ComponentPage({ title, description, children }: { title: string; description: string; children: ReactNode }) {
  return (
    <section className="mx-auto flex w-full max-w-[1180px] flex-col gap-6">
      <header className="flex flex-col gap-2">
        <div className="flex items-center gap-2"><Badge variant="outline">ui-framework</Badge></div>
        <h1 className="text-3xl font-semibold tracking-tight">{title}</h1>
        <p className="max-w-2xl text-sm text-muted-foreground">{description}</p>
      </header>
      <div className="overflow-hidden rounded-lg border border-border/80">
        <div className="border-b border-border/80 px-4 py-3 text-sm font-medium">Preview</div>
        {children}
      </div>
    </section>
  )
}
