import assert from "node:assert/strict"
import path from "node:path"
import { fileURLToPath } from "node:url"
import { test } from "node:test"
import { createElement } from "react"
import { renderToStaticMarkup } from "react-dom/server"
import { createServer } from "vite"
import { CampaignShowcase } from "ui-framework"

const appDirectory = path.dirname(fileURLToPath(import.meta.url))

async function renderLanding() {
  const server = await createServer({
    root: appDirectory,
    configFile: path.join(appDirectory, "vite.config.ts"),
    logLevel: "silent",
    server: { middlewareMode: true },
  })

  try {
    const { App } = await server.ssrLoadModule("/src/App.tsx")
    return renderToStaticMarkup(createElement(App))
  } finally {
    await server.close()
  }
}

test("landing separates AI ideas from other exploratory concepts", async () => {
  // act
  const html = await renderLanding()

  // assert
  assert.match(html, /id="exploring"/)
  assert.match(html, /id="ai"/)
  assert.ok(html.indexOf("A spark for your backstory") > html.indexOf('id="ai"'))
  assert.ok(html.indexOf("Loot worth the detour") < html.indexOf('id="ai"'))
})

test("landing includes an explicitly fictional campaign preview", async () => {
  // act
  const html = await renderLanding()

  // assert
  assert.match(html, /id="campaigns"/)
  assert.match(html, /Fictional campaigns/i)
})

test("landing in-page links resolve to existing destinations", async () => {
  // act
  const html = await renderLanding()

  // assert
  const ids = new Set([...html.matchAll(/\bid="([^"]+)"/g)].map((match) => match[1]))
  const fragments = [...html.matchAll(/\bhref="#([^"]+)"/g)].map((match) => match[1])
  assert.deepEqual([...new Set(fragments.filter((fragment) => !ids.has(fragment)))], [])
})

test("campaign previews with fewer than three entries render without duplicate cards or IDs", () => {
  // arrange
  const campaigns = ["First", "Second"].map((name) => ({
    name, setting: "Example", description: "A fictional story.", image: "/example.jpg",
    players: [], dungeonMasters: [],
  }))

  // act
  for (const count of [1, 2]) {
    const html = renderToStaticMarkup(createElement(CampaignShowcase, { campaigns: campaigns.slice(0, count) }))
    const ids = [...html.matchAll(/\bid="([^"]+)"/g)].map((match) => match[1])

    // assert
    assert.equal((html.match(/<article\b/g) ?? []).length, count)
    assert.equal(new Set(ids).size, ids.length)
  }
})
