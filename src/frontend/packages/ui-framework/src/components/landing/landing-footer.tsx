import { ArrowUp, Orbit } from "lucide-react"
import { buttonVariants } from "../ui/button"
import "./landing-footer.css"

export type LandingFooterProps = {
  brand: { label: string; href: string }
  description: string
  signoff: string
  groups: readonly { title: string; links: readonly { label: string; href: string }[] }[]
  bottomText: string
  backToTop: { label: string; href: string }
}

export function LandingFooter({ brand, description, signoff, groups, bottomText, backToTop }: LandingFooterProps) {
  return (
    <footer className="landing-footer">
      <div className="footer-wrap">
        <div className="footer-grid">
          <div className="footer-intro">
            <a className="footer-brand" href={brand.href}><Orbit size={22} strokeWidth={1.8} aria-hidden="true" /><span>{brand.label}</span></a>
            <p>{description}</p>
            <span className="footer-signoff">{signoff}</span>
          </div>
          {groups.map((group) => (
            <nav className="footer-column" aria-label={group.title} key={group.title}>
              <h3>{group.title}</h3>
              {group.links.map((link) => <a key={`${link.href}-${link.label}`} href={link.href}>{link.label}</a>)}
            </nav>
          ))}
        </div>
        <div className="footer-bottom">
          <p>{bottomText}</p>
          <a href={backToTop.href} className={buttonVariants({ variant: "outline", className: "footer-top" })}>
            {backToTop.label && <span>{backToTop.label}</span>}<ArrowUp data-icon="inline-end" />
          </a>
        </div>
      </div>
    </footer>
  )
}
