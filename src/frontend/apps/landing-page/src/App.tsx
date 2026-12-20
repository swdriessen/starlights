import { ApprovedSectionDivider } from "./components/approved/section-divider/section-divider"
import { LandingHeader } from "./components/approved/landing-header/landing-header"
import { LandingHero } from "./components/approved/landing-hero/landing-hero"
import { StatusBadge } from "./components/approved/status-badge/status-badge"

export function App() {
  return (
    <div className="landing-page" id="home">
      <LandingHeader
        brand={{ label: "Starlights", href: "#home" }}
        links={[{ label: "Project status", href: "#project-status" }]}
        action={{ label: "Project status", href: "#project-status" }}
      />
      <main>
        <LandingHero
          eyebrow="Project Starlights"
          title="A tabletop role-playing"
          accent="toolset"
          description="Starlights is a work-in-progress online toolset for tabletop role-playing games. Its initial focus is a D&D 5e5 character builder based on SRD 5.2.1 content."
          action={{ href: "#project-status", label: "Project status" }}
        />
        <ApprovedSectionDivider />
        <section className="landing-project-status" id="project-status" aria-labelledby="project-status-title">
          <div className="landing-project-status-copy">
            <StatusBadge label="In development" status="development" />
            <h2 id="project-status-title">The first development focus</h2>
            <p>
              A web-based D&D 5e5 character builder using SRD 5.2.1 content is the initial product focus.
              Starlights is a work in progress; this page does not announce feature availability.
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
