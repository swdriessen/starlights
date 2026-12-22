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
  await waitFor(() => preview()?.contentWindow?.innerWidth >= 1024, "Desktop preview did not resize")
  const desktop = preview().contentWindow
  if (desktop.getComputedStyle(desktop.document.querySelector(".approved-header-nav")).display === "none") {
    throw new Error("Desktop preview is still using mobile media queries")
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
