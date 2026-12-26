// Run in the landing page's browser console at desktop width with motion enabled:
// await (await import("/landing-page.browser.mjs")).verifyLandingVisualRegressions()
export async function verifyLandingVisualRegressions() {
  await document.fonts.ready
  await verifyBadgeAlignment()
  await verifyLandingActionAlignment()
  await verifyCampaignTooltips()
  await verifyCampaignTransitions()
  return ["Status lettering is vertically centered", "Landing actions are vertically centered", "Campaign tooltips are consistently light and readable", "Campaign edges fade in both directions"]
}

export async function verifyCampaignTooltips() {
  // arrange
  const triggers = [...document.querySelectorAll('[data-featured="true"] .approved-campaign-player')]
  if (triggers.length === 0) throw new Error("No campaign portraits found")
  const context = document.createElement("canvas").getContext("2d", { willReadFrequently: true })
  if (!context) throw new Error("Canvas color sampling is unavailable")
  const luminance = (color) => {
    context.fillStyle = color
    context.fillRect(0, 0, 1, 1)
    const linear = [...context.getImageData(0, 0, 1, 1).data].slice(0, 3).map((value) => {
      const channel = value / 255
      return channel <= 0.04045 ? channel / 12.92 : ((channel + 0.055) / 1.055) ** 2.4
    })
    return linear[0] * 0.2126 + linear[1] * 0.7152 + linear[2] * 0.0722
  }
  const dismiss = () => document.dispatchEvent(new KeyboardEvent("keydown", { key: "Escape", bubbles: true }))
  const frame = () => new Promise(requestAnimationFrame)
  let appearance

  try {
    for (const trigger of triggers) {
      dismiss()
      await frame()
      trigger.scrollIntoView({ behavior: "instant", block: "center" })
      // act
      trigger.click()
      let tooltip
      for (let attempt = 0; attempt < 60; attempt++) {
        await frame()
        tooltip = document.getElementById(trigger.getAttribute("aria-describedby"))
        if (tooltip?.hasAttribute("data-open") && !tooltip.hasAttribute("data-starting-style")) break
      }
      if (!tooltip?.hasAttribute("data-open")) throw new Error(`No tooltip for ${trigger.ariaLabel}`)
      await frame()
      await Promise.all(tooltip.getAnimations().map((animation) => animation.finished))
      const style = getComputedStyle(tooltip)
      const background = luminance(style.backgroundColor)
      // assert
      if (background < 0.75) throw new Error(`${trigger.ariaLabel}: campaign tooltip is not light`)
      const roster = [...tooltip.querySelectorAll(".approved-campaign-roster-member")]
      const entries = (roster.length > 0 ? roster : [tooltip]).map((entry) => entry.querySelector(".approved-campaign-tooltip-copy"))
      const expectedRole = trigger.closest('[data-role="dungeon-masters"]') ? "Dungeon master" : "Party member"
      if (entries.some((entry) => !entry?.firstElementChild?.textContent.trim() || entry.lastElementChild?.textContent !== expectedRole)) {
        throw new Error(`${trigger.ariaLabel}: tooltip is missing its name or role text`)
      }
      for (const label of tooltip.querySelectorAll(".approved-campaign-tooltip-copy > span")) {
        const foreground = luminance(getComputedStyle(label).color)
        const contrast = (background + 0.05) / (foreground + 0.05)
        if (contrast < 4.5) throw new Error(`${trigger.ariaLabel}: tooltip text contrast is ${contrast.toFixed(2)}:1`)
      }
      const current = [style.backgroundColor, style.color, style.padding, style.borderRadius, style.fontFamily].join("|")
      if (appearance && current !== appearance) throw new Error("Party and DM tooltip styling differs")
      appearance = current
      const arrow = tooltip.querySelector('[aria-hidden="true"]')
      if (!arrow || getComputedStyle(arrow).backgroundColor !== style.backgroundColor) {
        throw new Error(`${trigger.ariaLabel}: tooltip arrow does not match the surface`)
      }
      if (tooltip.dataset.align !== "center" || tooltip.dataset.side !== "top") {
        throw new Error(`${trigger.ariaLabel}: tooltip is not centered above its portrait`)
      }
      const bounds = tooltip.getBoundingClientRect()
      const portrait = trigger.getBoundingClientRect()
      if (Math.abs(bounds.left + bounds.width / 2 - (portrait.left + portrait.width / 2)) > 1 || bounds.bottom > portrait.top) {
        throw new Error(`${trigger.ariaLabel}: rendered tooltip is not aligned above its portrait`)
      }
    }
  } finally {
    dismiss()
    await frame()
  }
}

export async function verifyBadgeAlignment() {
  // arrange
  const badges = [...document.querySelectorAll(".status-badge")]
  if (badges.length === 0) throw new Error("No status badges found")
  for (const badge of badges) assertLabelCentered(badge)
}

export async function verifyLandingActionAlignment() {
  // arrange
  await document.fonts.ready
  const actions = [...document.querySelectorAll(".approved-header-action, .adventure-callout-action")]
  if (actions.length !== 2) throw new Error("Expected header and adventure actions")

  for (const action of actions) {
    // act
    assertLabelCentered(action)
    const icon = action.querySelector("svg")?.getBoundingClientRect()
    const bounds = action.getBoundingClientRect()

    // assert
    if (!icon || Math.abs(icon.top + icon.height / 2 - (bounds.top + bounds.height / 2)) > 0.75) {
      throw new Error(`"${action.textContent}" icon is not vertically centered`)
    }
    if (bounds.height < 42) throw new Error("Landing action is smaller than its touch target")
  }
}

function assertLabelCentered(control) {
  const context = document.createElement("canvas").getContext("2d")
  if (!context) throw new Error("Canvas text metrics are unavailable")
  const label = control.querySelector("span")
  if (!label) throw new Error("Control has no label")
  const markers = [document.createElement("i"), document.createElement("i")]
  for (const marker of markers) {
    marker.style.cssText = "display:inline-block;width:0;height:0;padding:0;margin:0;vertical-align:baseline"
  }

  // act
  label.prepend(markers[0])
  label.append(markers[1])
  try {
    context.font = getComputedStyle(control).font
    const metrics = context.measureText(label.textContent.toUpperCase())
    const inkTop = markers[0].getBoundingClientRect().top - metrics.actualBoundingBoxAscent
    const inkBottom = markers[1].getBoundingClientRect().top + metrics.actualBoundingBoxDescent
    const inkCenter = (inkTop + inkBottom) / 2
    const bounds = control.getBoundingClientRect()
    const offset = inkCenter - (bounds.top + bounds.height / 2)

    // assert
    if (Math.abs(offset) > 0.75) {
      throw new Error(`"${label.textContent}" lettering is ${offset.toFixed(2)}px from vertical center`)
    }
  } finally {
    markers.forEach((marker) => marker.remove())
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
