import { LandingSection } from "./components/approved/landing-section/landing-section"
import { ExploringShowcase, LandingHeader, LandingHero, StatusBadge, ToolsShowcase } from "ui-framework"

export function App() {
  const characterBuilderUrl =
    import.meta.env.VITE_CHARACTER_BUILDER_URL || "http://localhost:55052"

  return (
    <div className="landing-page" id="home">
      <LandingHeader
        brand={{ label: "Starlights", href: "#home" }}
        links={[
          { label: "Getting Started", href: "#tools" },
          { label: "Beyond", href: "#exploring" },
          { label: "Roadmap", href: "#roadmap" },
        ]}
        action={{ label: "Explore", href: "#tools" }}
      />
      <main>
        <LandingHero
          image="/images/landing-page.webp"
          imagePosition="center 42%"
          eyebrow="Project Starlights"
          title="A tabletop role-playing"
          accent="toolset"
          description="Starlights is a work-in-progress online toolset for tabletop role-playing games. Its initial focus is a D&D 5e5 character builder based on SRD 5.2.1 content."
          action={{ href: "#tools", label: "Explore Toolset" }}
        />
        <LandingSection id="tools">
          <ToolsShowcase
            className="landing-tools-showcase"
            title={
              <>
                Your table. <em>Your story.</em>
              </>
            }
            description="Character building first, with campaign management and multiple rulesets planned. These tools are not available yet."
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
                href: "#project-status",
                linkLabel: "Campaign Manager Roadmap",
                statusLabel: "Planned",
                status: "planned",
              },
              {
                title: "Find your way to play",
                description:
                  "Support for multiple rulesets, so your group can use the system that fits its next adventure.",
                image: "/images/rulesets.jpeg",
                href: "#project-status",
                linkLabel: "Rulesets Roadmap",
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
            description="Unexpected treasure, thriving Bastions, and memorable encounters. More possibilities for your table, still being explored."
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
                title: "Bastions with a life of their own",
                description:
                  "An idea for managing D&D Bastions, from facilities and hirelings to the turns that bring your stronghold to life.",
                image: "/images/bastions.png",
              },
              {
                title: "Build the next close call",
                description:
                  "An encounter builder concept for choosing foes, shaping the challenge, and giving every clash a place in your story.",
                image: "/images/encounters.png",
              },
              {
                title: "Spells at your fingertips",
                description:
                  "A spellbook concept for keeping magical options organized and ready for the moments that matter.",
                image: "/images/spells.png",
                imagePosition: "65% 50%",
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
              {
                title: "Objects with a spark",
                description:
                  "An idea for collecting unusual items and imagining the little histories that make each one memorable.",
                image: "/images/enchanted-items.png",
              },
              {
                title: "Where your hero began",
                description:
                  "A backstory prompt concept for finding the people, places, and decisions that shaped a character.",
                image: "/images/character-origins.jpg",
              },
              {
                title: "A spark for your backstory",
                description:
                  "Explore AI-assisted prompts for a character's history, connections, and unanswered questions.",
                image: "/images/story-backstory.jpeg",
                aiLabel: "AI",
              },
              {
                title: "Remember the last session",
                description:
                  "An idea for using AI to help turn your own session notes into a recap for the party to review.",
                image: "/images/session-recap.jpg",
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
                title: "Find a rule together",
                description:
                  "Explore an AI-assisted way to navigate your selected rules and surface passages for you to check.",
                image: "/images/magnificent-mansion.png",
                aiLabel: "AI",
              },
              {
                title: "The next story hook",
                description:
                  "An idea for AI-generated adventure prompts that a game master can adapt to their table.",
                image: "/images/story-hook-planescape.jpg",
                aiLabel: "AI",
              },
            ]}
          />
        </LandingSection>
        <section
          className="landing-project-status"
          id="roadmap"
          aria-labelledby="project-status-title"
        >
          <div className="landing-project-status-copy">
            <StatusBadge label="In development" status="development" />
            <h2 id="project-status-title">The first development focus</h2>
            <p>
              A web-based D&D 5e5 character builder using SRD 5.2.1 content is
              the initial product focus. Starlights is a work in progress; this
              page does not announce feature availability.
            </p>
          </div>
        </section>
      </main>
      <footer className="landing-footer">
        <span>Starlights</span>
        <span>Work in progress</span>
      </footer>
    </div>
  )
}

export default App
