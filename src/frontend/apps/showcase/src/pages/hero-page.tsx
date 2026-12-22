import { LandingHero } from "ui-framework"

export default function HeroPage() {
  return (
    <div className="landing-showcase-preview overflow-hidden rounded-lg">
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
    </div>
  )
}
