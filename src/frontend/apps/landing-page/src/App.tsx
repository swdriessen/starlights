import { LandingSection } from "./components/approved/landing-section/landing-section"
import { AdventureCallout, CampaignShowcase, ExploringShowcase, LandingFooter, LandingHeader, LandingHero, SectionDivider, ToolsShowcase } from "ui-framework"

export function App() {
  const characterBuilderUrl =
    import.meta.env.VITE_CHARACTER_BUILDER_URL || "http://localhost:55052"
  const showcaseUrl = import.meta.env.VITE_SHOWCASE_URL || "http://localhost:55054"
  const players = [
    { name: "Mara", image: "/images/npc-healer.png" },
    { name: "Tarin", image: "/images/character-origins.jpg" },
    { name: "Ivo", image: "/images/bastions.png" },
    { name: "Nessa", image: "/images/campaign-ledger.jpg" },
  ]

  return (
    <div className="landing-page" id="home">
      <LandingHeader
        brand={{ label: "Starlights", href: "#home" }}
        links={[
          { label: "Getting Started", href: "#tools" },
          { label: "Beyond", href: "#exploring" },
          { label: "Campaigns", href: "#campaigns" },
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
                href: "#campaigns",
                linkLabel: "Explore campaign previews",
                statusLabel: "Planned",
                status: "planned",
              },
              {
                title: "Find your way to play",
                description:
                  "Support for multiple rulesets, so your group can use the system that fits its next adventure.",
                image: "/images/rulesets.jpeg",
                href: "#exploring",
                linkLabel: "Explore future ideas",
                statusLabel: "Planned",
                status: "planned",
              },
            ]}
          />
        </LandingSection>
        <div className="landing-callout-wrap">
          <AdventureCallout
            title={<>Every adventure<br /><em>starts somewhere.</em></>}
            description="Imagine the hero you will bring to the table. Our character builder is in development, ready to explore as it takes shape."
            image="/images/paladin-fights-dragon.webp"
            action={{ href: characterBuilderUrl, label: "Explore the character builder" }}
          />
        </div>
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
            ]}
          />
        </LandingSection>
        <LandingSection id="ai">
          <ExploringShowcase
            title={<>A spark of <em>possibility.</em></>}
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
        <SectionDivider />
        <LandingSection id="campaigns">
          <div className="landing-campaign-wrap">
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
        </LandingSection>
      </main>
      <LandingFooter
        brand={{ label: "Starlights", href: "#home" }}
        description="A tabletop toolset taking shape, beginning with character building."
        signoff="Made for your table."
        groups={[
          { title: "Explore", links: [{ label: "The tools", href: "#tools" }, { label: "Future ideas", href: "#exploring" }, { label: "AI possibilities", href: "#ai" }] },
          { title: "Discover", links: [{ label: "Campaign previews", href: "#campaigns" }, { label: "Character builder", href: characterBuilderUrl }] },
          { title: "For creators", links: [{ label: "Component showcase", href: showcaseUrl }] },
        ]}
        bottomText="Starlights is a work in progress."
        backToTop={{ label: "Back to top", href: "#home" }}
      />
    </div>
  )
}

export default App
