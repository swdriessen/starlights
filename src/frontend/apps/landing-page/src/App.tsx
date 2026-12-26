import {
  ExploringShowcase,
  LandingFooter,
  LandingHeader,
  LandingHero,
  ToolsShowcase,
} from "ui-framework"
import { LandingSection } from "./components/landing-section/landing-section"

export function App() {
  const characterBuilderUrl =
    import.meta.env.VITE_CHARACTER_BUILDER_URL || "/builder/"
  const showcaseUrl =
    import.meta.env.VITE_SHOWCASE_URL || "http://localhost:55054"
  return (
    <div className="landing-page" id="home">
      <LandingHeader
        brand={{ label: "Project Starlights", href: "#home" }}
        links={[
          { label: "Getting Started", href: "#tools" },
          { label: "Exploring", href: "#exploring" },
          { label: "Sign in", href: "/account/sign-in" },
          { label: "Register", href: "/account/register" },
        ]}
      />
      <main>
        <LandingHero
          image="/images/landing-page.webp"
          imagePosition="center 42%"
          eyebrow="Project Starlights"
          title="A tabletop role-playing"
          accent="toolset"
          description="Project Starlights is a work-in-progress online toolset for tabletop role-playing games."
          action={{ href: "#tools", label: "Get Started" }}
        />
        <LandingSection id="tools">
          <ToolsShowcase
            className="landing-tools-showcase"
            title={
              <>
                Your table. <em>Your story.</em>
              </>
            }
            description="Dream up your next hero and discover tools taking shape for adventures to come. The character builder is in development; more possibilities are planned."
            featured={{
              title: "Bring your hero to life",
              description:
                "A character builder to take your adventurer from first concept to the details that make them yours.",
              image:
                "/images/the-sorcerer-delina-manipulates-wild-magic-to-create-unpredictable-wonders-by-winsu-tan.avif",
              href: characterBuilderUrl,
              linkLabel: "Open Character Builder",
              statusLabel: "In development",
              status: "development",
            }}
            items={[
              {
                title: "Keep the party together",
                description:
                  "A campaign manager for your party, session notes, and the story so far.",
                image: "/images/campaign-ledger.jpg",
                href: "#exploring",
                linkLabel: "Explore Future Ideas",
                statusLabel: "Planned",
                status: "planned",
              },
              {
                title: "Find your way to play",
                description:
                  "Support for multiple rulesets, so your group can use the system that fits its next adventure.",
                image: "/images/rulesets.jpeg",
                href: "#exploring",
                linkLabel: "Explore Future Ideas",
                statusLabel: "Planned",
                status: "planned",
              },
            ]}
          />
        </LandingSection>
        <LandingSection id="exploring">
          <ExploringShowcase
            title={
              <>
                Beyond <em>the character sheet.</em>
              </>
            }
            description="Unexpected treasure, thriving strongholds, and memorable encounters. More possibilities for your table, still being explored."
            statusLabel="Exploring"
            items={[
              {
                title: "Loot worth the detour",
                description:
                  "A random loot generator concept for coins, curious treasures, and rewards that make the next discovery feel special.",
                image: "/images/loot-worth-the-detour.avif",
                imagePosition: "50% 50%",
              },
              {
                title: "Strongholds with a life of their own",
                description:
                  "An idea for managing strongholds, from facilities and hirelings to the turns that bring each place to life.",
                image: "/images/strongholds.png",
              },
              {
                title: "Build the next close call",
                description:
                  "An encounter builder concept for choosing foes, shaping the challenge, and giving every clash a place in your story.",
                image: "/images/encounters.png",
              },
              {
                title: "Keep the story between sessions",
                description:
                  "An idea for session notes that help a party remember clues, unfinished business, and favorite moments.",
                image: "/images/session-notes.jpg",
              },
              {
                title: "People worth remembering",
                description:
                  "A way to explore keeping track of the allies, rivals, and curious characters a party meets along the way.",
                image: "/images/npc-healer.png",
              },
              {
                title: "Every place has a story",
                description:
                  "A location inspiration concept for imagining welcoming havens, strange rooms, and places with secrets.",
                image: "/images/magnificent-mansion.png",
              },
            ]}
          />
        </LandingSection>
        <LandingSection id="ai">
          <ExploringShowcase
            title={
              <>
                A spark of <em>possibility.</em>
              </>
            }
            description="From a first idea to a remembered adventure, explore how AI could support your creativity at the table."
            statusLabel="Exploring"
            items={[
              {
                title: "A spark for your backstory",
                description:
                  "Explore AI-assisted prompts for a character's history, connections, and unanswered questions.",
                image: "/images/story-backstory.jpeg",
                aiLabel: "AI",
              },
              {
                title: "Meet someone unexpected",
                description:
                  "Explore AI-assisted ideas for distinctive NPCs, their motivations, and the secrets they might keep.",
                image: "/images/npc-healer.png",
                aiLabel: "AI",
              },
              {
                title: "Set the scene",
                description:
                  "An AI inspiration concept for describing the places, atmosphere, and details of your next scene.",
                image: "/images/scene-exandria.jpg",
                aiLabel: "AI",
              },
              {
                title: "Creating homebrew content",
                description:
                  "Explore AI-assisted ways to shape new rules, classes, items, and other content for your table.",
                image: "/images/enchanted-items.png",
                aiLabel: "AI",
              },
              {
                title: "Importing legacy content",
                description:
                  "Explore AI-assisted conversion of existing character and campaign material into Starlights.",
                image: "/images/character-origins.jpg",
                aiLabel: "AI",
              },
            ]}
          />
        </LandingSection>
      </main>
      <LandingFooter
        brand={{ label: "Project Starlights", href: "#home" }}
        description="A tabletop toolset taking shape, beginning with character building."
        signoff="Made for your table."
        groups={[
          {
            title: "Explore",
            links: [
              { label: "The Tools", href: "#tools" },
              { label: "Future Ideas", href: "#exploring" },
              { label: "AI Possibilities", href: "#ai" },
            ],
          },
          {
            title: "Discover",
            links: [
              { label: "Character Builder", href: characterBuilderUrl },
              { label: "Aurora", href: "https://aurorabuilder.com" },
            ],
          },
          {
            title: "For Developers",
            links: [
              { label: "Component Showcase", href: showcaseUrl },
              { label: "GitHub", href: "https://github.com/swdriessen/starlights" },
            ],
          },
        ]}
        bottomText="Starlights is a work in progress."
        backToTop={{ label: "", href: "#home" }}
      />
    </div>
  )
}

export default App
