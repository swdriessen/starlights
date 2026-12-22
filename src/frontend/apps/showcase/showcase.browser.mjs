// Run in the showcase browser console:
// await (await import("/showcase.browser.mjs")).verifyShowcaseWorkbench()
export async function verifyShowcaseWorkbench() {
  if (innerWidth < 768) throw new Error("Run the workbench check at desktop width")

  // arrange
  location.hash = "landing-header"
  await waitFor(() => document.querySelector("h1")?.textContent === "LandingHeader", "Header example did not load")

  // act
  click('button[aria-label="Mobile preview"]')
  const preview = () => document.querySelector('iframe[title="LandingHeader preview"]')
  await waitFor(() => preview()?.contentWindow?.innerWidth === 390 && preview()?.contentDocument?.querySelector(".approved-header-nav"), "Mobile preview did not load at 390px")

  // assert
  const mobile = preview().contentWindow
  if (mobile.getComputedStyle(mobile.document.querySelector(".approved-header-nav")).display !== "none") {
    throw new Error("Mobile preview does not exercise the component's media queries")
  }
  const padding = Number.parseFloat(mobile.getComputedStyle(mobile.document.querySelector(".showcase-preview-document")).paddingLeft)
  if (padding < 16) throw new Error("Component preview lacks edge padding")

  // act
  click('button[aria-label="Desktop preview"]')
  await waitFor(() => preview()?.dataset.viewport === "desktop" && preview()?.contentWindow?.innerWidth > 390, "Desktop preview did not resize to the available width")
  const desktop = preview().contentWindow
  const hidden = desktop.getComputedStyle(desktop.document.querySelector(".approved-header-nav")).display === "none"
  if (hidden !== desktop.matchMedia("(max-width: 760px)").matches) {
    throw new Error("Full-width preview is not using its actual viewport media queries")
  }
  click('[role="tab"][data-value="code"]')
  await waitFor(() => document.querySelector('pre code')?.textContent.includes("LandingHeader"), "Code tab did not show the selected example")
  if (document.querySelector("pre code").textContent.includes("export function LandingFooterPage")) {
    throw new Error("Code tab includes unrelated component examples")
  }
  click('[role="tab"][data-value="preview"]')
  await waitFor(() => preview()?.contentDocument?.querySelector(".approved-header-nav"), "Preview tab did not restore the example")
  const initialTheme = document.documentElement.classList.contains("dark") ? "dark" : "light"
  click('button[aria-label="Toggle theme"]')
  await waitFor(() => !document.documentElement.classList.contains(initialTheme) && preview()?.contentDocument?.documentElement.classList.contains(initialTheme === "dark" ? "light" : "dark"), "Theme did not synchronize with the preview document")
  click('button[aria-label="Toggle theme"]')

  const sidebar = document.querySelector('[data-slot="sidebar"][data-state]')
  if (!sidebar) throw new Error("Missing desktop sidebar")
  const state = sidebar.dataset.state
  click('button[data-slot="sidebar-trigger"]')
  await waitFor(() => sidebar.dataset.state !== state, "Sidebar did not collapse")
  click('button[data-slot="sidebar-trigger"]')
  if (document.documentElement.scrollWidth > innerWidth) throw new Error("Preview widened the showcase page")
  return ["Preview/code tabs", "Real desktop/mobile media queries", "Preview padding", "Synchronized theme", "Collapsible sidebar"]
}

export async function verifyShowcaseMobileNavigation() {
  if (innerWidth >= 768) throw new Error("Run the mobile navigation check below 768px")

  // act
  click('button[data-slot="sidebar-trigger"]')
  await waitFor(() => document.querySelector('[data-slot="sidebar"][data-mobile="true"]'), "Mobile sidebar did not open")
  const checkbox = [...document.querySelectorAll('[data-slot="sidebar-menu-button"]')].find((button) => button.textContent === "Checkbox")
  if (!checkbox) throw new Error("Missing Checkbox navigation item")
  checkbox.click()

  // assert
  await waitFor(() => document.querySelector("h1")?.textContent === "Checkbox" && !document.querySelector('[data-slot="sidebar"][data-mobile="true"]'), "Selecting an example did not navigate and close the drawer")
  await waitFor(() => {
    const frame = document.querySelector("iframe")
    return frame?.dataset.viewport === "mobile"
      && frame.contentWindow.innerWidth > 0
      && frame.contentWindow.innerWidth <= 390
      && frame.contentDocument?.querySelector('[role="checkbox"]')
  }, "Narrow browsers did not default to a fitting mobile preview")
  if (document.documentElement.scrollWidth > innerWidth) throw new Error("Mobile preview widened the showcase page")
  const canvas = document.querySelector(".showcase-preview-canvas")
  if (canvas.scrollWidth > canvas.clientWidth) throw new Error("Mobile component borders do not fit inside the canvas")
  return ["Mobile navigation drawer", "Navigation closes drawer", "Contained mobile preview"]
}

export async function verifyShowcaseExampleNavigation() {
  // arrange
  location.hash = "landing-footer"
  const footerLink = () => document.querySelector('iframe[title="LandingFooter preview"]')?.contentDocument?.querySelector('a[href="#tools"]')
  await waitFor(footerLink, "Footer example did not load")

  // act
  footerLink().click()

  // assert
  await waitFor(() => location.hash === "#tools" && document.querySelector("h1")?.textContent === "ToolsShowcase", "Footer link did not select the linked showcase example")
  const previewLink = () => document.querySelector('iframe[title="ToolsShowcase preview"]')?.contentDocument?.querySelector('a[href="#preview"]')
  await waitFor(previewLink, "Tools example did not load")
  previewLink().click()
  await new Promise(requestAnimationFrame)
  await new Promise(requestAnimationFrame)
  if (location.hash !== "#tools") throw new Error("A placeholder preview link changed the selected example")
  return ["Cross-example footer navigation", "Placeholder links preserve selected example"]
}

export async function verifyShowcasePreviewFit() {
  // arrange
  location.hash = "landing-header"
  const preview = () => document.querySelector('iframe[title="LandingHeader preview"]')
  await waitFor(() => preview()?.contentDocument?.querySelector(".approved-header-nav"), "Header example did not load")

  // act
  for (const viewport of ["desktop", "mobile"]) {
    click(`button[aria-label="${viewport === "desktop" ? "Desktop" : "Mobile"} preview"]`)
    await waitFor(() => preview()?.dataset.viewport === viewport, "Preview width did not change")

    // assert
    const canvas = document.querySelector(".showcase-preview-canvas")
    if (canvas.scrollWidth > canvas.clientWidth) throw new Error(`${viewport} preview has a horizontal canvas scrollbar`)
    const root = preview().contentDocument.documentElement
    if (root.scrollWidth > root.clientWidth) throw new Error(`${viewport} preview has horizontal document overflow`)
  }
  return ["Desktop and mobile previews fit without horizontal scrolling"]
}

export async function verifyShowcasePreviewHeight() {
  // arrange
  location.hash = "status-badge"
  const preview = () => document.querySelector('iframe[title="StatusBadge preview"]')
  await waitFor(() => preview()?.contentDocument?.querySelector(".showcase-preview-document"), "Badge example did not load")
  const content = preview().contentDocument.querySelector(".showcase-preview-document")
  const fitsContent = () => Math.abs(preview().clientHeight - Math.ceil(content.getBoundingClientRect().height)) <= 1

  // assert
  await waitFor(() => fitsContent() && preview().clientHeight < 240, "Short previews must shrink to their content and padding")

  // arrange
  const expansion = content.ownerDocument.createElement("div")
  expansion.style.height = "1200px"
  content.append(expansion)

  try {
    // act
    for (const [viewport, maximum] of [["desktop", 800], ["mobile", 844]]) {
      click(`button[aria-label="${viewport === "desktop" ? "Desktop" : "Mobile"} preview"]`)

      // assert
      await waitFor(() => preview().clientHeight === maximum, `${viewport} preview did not stop at its maximum height`)
      const scrolling = preview().contentDocument.scrollingElement
      scrolling.scrollTop = 100
      if (scrolling.scrollTop === 0) throw new Error("Tall previews must remain vertically scrollable")
    }
  } finally {
    expansion.remove()
  }

  // assert
  await waitFor(fitsContent, "Preview did not shrink after its content became shorter")
  return ["Content-sized preview height", "Desktop/mobile height caps", "Scrollable overflow", "Dynamic shrinking"]
}

export async function verifyAdventureCalloutVariants() {
  // arrange
  location.hash = "adventure-callout"
  const previews = () => [...document.querySelectorAll("iframe")]
  await waitFor(() => previews()[0]?.contentDocument?.querySelector(".adventure-callout"), "AdventureCallout example did not load")

  // assert
  if (previews().length !== 2) throw new Error("AdventureCallout needs two separate preview containers on the same page")
  await waitFor(() => previews().every((frame) => frame.contentDocument?.querySelector(".adventure-callout")), "AdventureCallout variants did not load")
  const examples = previews().map((frame) => {
    const callouts = frame.contentDocument.querySelectorAll(".adventure-callout")
    if (callouts.length !== 1) throw new Error("Each preview container must contain only its own AdventureCallout")
    return callouts[0]
  })
  if (previews()[1].getBoundingClientRect().top <= previews()[0].getBoundingClientRect().bottom) {
    throw new Error("The second preview container must be below the first")
  }
  if (examples[0].querySelector("img").getAttribute("src") === examples[1].querySelector("img").getAttribute("src")) {
    throw new Error("AdventureCallout examples reuse the same image")
  }
  for (const selector of ["h2", "p", "a"]) {
    if (examples[0].querySelector(selector).textContent === examples[1].querySelector(selector).textContent) {
      throw new Error(`AdventureCallout examples reuse the same ${selector} copy`)
    }
  }
  await Promise.all(previews().map((frame) => frame.contentDocument.fonts.ready))
  for (const example of examples) {
    const heading = example.querySelector("h2")
    const text = example.ownerDocument.createRange()
    text.selectNodeContents(heading)
    const textBounds = text.getBoundingClientRect()
    const bounds = example.getBoundingClientRect()
    if (textBounds.left < bounds.left || textBounds.right > bounds.right) {
      throw new Error("AdventureCallout heading is clipped by its container")
    }
  }
  await waitFor(() => examples.every((example) => example.querySelector("img").naturalWidth > 0), "AdventureCallout artwork did not load")

  // act
  const containers = previews().map((frame) => frame.closest('[data-slot="tabs"]'))
  const originalViewport = previews()[0].dataset.viewport
  const nextViewport = originalViewport === "mobile" ? "desktop" : "mobile"
  containers[1].querySelector(`button[aria-label="${nextViewport === "mobile" ? "Mobile" : "Desktop"} preview"]`).click()

  // assert
  await waitFor(() => previews()[1]?.dataset.viewport === nextViewport, "Second preview width did not change")
  if (previews()[0].dataset.viewport !== originalViewport) throw new Error("Variant width controls changed the first preview")

  // act
  containers[1].querySelector('[role="tab"][data-value="code"]').click()

  // assert
  await waitFor(() => containers[1].querySelector("pre code"), "Variant code tab did not open")
  const source = containers[1].querySelector("pre code").textContent
  if (!source.includes("/images/bastions.png") || source.includes("/images/paladin-fights-dragon.webp")) {
    throw new Error("Variant code must contain only its own example")
  }
  if (!containers[0].querySelector("iframe")) throw new Error("Variant code tab changed the first preview")

  // act
  containers[1].querySelector('[role="tab"][data-value="preview"]').click()
  await waitFor(() => previews()[1]?.contentDocument?.querySelector(".adventure-callout"), "Variant preview did not restore")
  return ["Separate stacked AdventureCallout previews", "Distinct artwork and copy", "Independent width and code controls"]
}

async function waitFor(predicate, message) {
  for (let attempt = 0; attempt < 180; attempt++) {
    if (predicate()) return
    await new Promise(requestAnimationFrame)
  }
  throw new Error(message)
}

function click(selector) {
  const control = document.querySelector(selector)
  if (!control) throw new Error(`Missing showcase control: ${selector}`)
  control.click()
}
