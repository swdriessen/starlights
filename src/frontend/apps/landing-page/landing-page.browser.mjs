// Run in the landing page's browser console at desktop width with motion enabled:
// await (await import("/landing-page.browser.mjs")).verifyLandingVisualRegressions()
export async function verifyLandingVisualRegressions() {
  await document.fonts.ready
  await verifyBadgeAlignment()
  await verifyCampaignTransitions()
  return ["Status lettering is vertically centered", "Campaign edges fade in both directions"]
}

export async function verifyBadgeAlignment() {
  // arrange
  const badges = [...document.querySelectorAll(".status-badge")]
  if (badges.length === 0) throw new Error("No status badges found")
  const context = document.createElement("canvas").getContext("2d")
  if (!context) throw new Error("Canvas text metrics are unavailable")

  for (const badge of badges) {
    const label = badge.querySelector("span")
    if (!label) throw new Error("Status badge has no label")
    const baselineMarker = document.createElement("i")
    baselineMarker.style.cssText = "display:inline-block;width:0;height:0;padding:0;margin:0;vertical-align:baseline"

    // act
    label.append(baselineMarker)
    try {
      context.font = getComputedStyle(badge).font
      const metrics = context.measureText(label.textContent.toUpperCase())
      const baseline = baselineMarker.getBoundingClientRect().top
      const inkCenter = baseline + (metrics.actualBoundingBoxDescent - metrics.actualBoundingBoxAscent) / 2
      const bounds = badge.getBoundingClientRect()
      const offset = inkCenter - (bounds.top + bounds.height / 2)

      // assert
      if (Math.abs(offset) > 0.75) {
        throw new Error(`"${label.textContent}" lettering is ${offset.toFixed(2)}px from vertical center`)
      }
    } finally {
      baselineMarker.remove()
    }
  }
}

export async function verifyCampaignTransitions() {
  // arrange
  if (matchMedia("(prefers-reduced-motion: reduce)").matches || innerWidth <= 760) {
    throw new Error("Campaign transition check requires desktop width and motion enabled")
  }
  const carousel = document.querySelector(".approved-campaign-carousel")
  if (!carousel) throw new Error("No campaign carousel found")
  carousel.scrollIntoView({ behavior: "instant", block: "center" })
  const controls = carousel.parentElement.querySelector(".approved-campaign-controls")
  const frame = () => new Promise(requestAnimationFrame)

  for (const direction of ["Next campaigns", "Previous campaigns"]) {
    const button = controls?.querySelector(`button[aria-label="${direction}"]`)
    if (!button) throw new Error(`Missing ${direction} control`)
    await Promise.all(carousel.getAnimations({ subtree: true }).map((animation) => animation.finished))

    // act
    button.click()
    await frame()
    const animations = carousel.getAnimations({ subtree: true })
      .filter((animation) => animation.effect.target.matches(".approved-campaign-card"))
    const fading = animations.filter((animation) => animation.effect.getKeyframes().some((keyframe) => keyframe.opacity === "0"))
    const moving = animations.filter((animation) => animation.effect.getKeyframes().some((keyframe) => keyframe.transform))

    // assert
    if (fading.length !== 1 || moving.length !== 2) {
      throw new Error(`${direction}: expected two moving cards and one fading edge, got ${moving.length} moving and ${fading.length} fading`)
    }
    if (fading[0].effect.getTiming().duration !== 300 || moving.some((animation) => animation.effect.getTiming().duration !== 450)) {
      throw new Error(`${direction}: transition durations differ from v4`)
    }
  }
}
