import { ArrowUp } from "lucide-react"
import { buttonVariants } from "../ui/button"
import { StarMark } from "./star-mark"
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
    <footer className="approved-landing-footer">
      <div className="approved-footer-wrap">
        <div className="approved-footer-grid">
          <div className="approved-footer-intro">
            <a className="approved-footer-brand" href={brand.href}><StarMark /><span>{brand.label}</span></a>
            <p>{description}</p>
            <span className="approved-footer-signoff">{signoff}</span>
          </div>
          {groups.map((group) => (
            <nav className="approved-footer-column" aria-label={group.title} key={group.title}>
              <h3>{group.title}</h3>
              {group.links.map((link) => <a key={`${link.href}-${link.label}`} href={link.href}>{link.label}</a>)}
            </nav>
          ))}
        </div>
        <div className="approved-footer-bottom">
          <p>{bottomText}</p>
          <a href={backToTop.href} className={buttonVariants({ variant: "outline", className: "approved-footer-top" })}>
            <span>{backToTop.label}</span><ArrowUp data-icon="inline-end" />
          </a>
        </div>
      </div>
    </footer>
  )
}
