import assert from "node:assert/strict";
import { createRequire } from "node:module";
import { mkdtemp, rm } from "node:fs/promises";
import os from "node:os";
import path from "node:path";
import { fileURLToPath } from "node:url";
import { createServer } from "vite";

const app = path.dirname(fileURLToPath(import.meta.url));
const { STARLIGHTS_SCHEMA_TEST_URL: backend, STARLIGHTS_SCHEMA_TEST_USERNAME: username,
  STARLIGHTS_SCHEMA_TEST_PASSWORD: password, STARLIGHTS_PLAYWRIGHT_CORE: core,
  STARLIGHTS_CHROMIUM: chromiumPath, STARLIGHTS_OTHER_USERNAME: otherUsername,
  STARLIGHTS_OTHER_PASSWORD: otherPassword } = process.env;
assert.ok(backend && username && password && core && chromiumPath && otherUsername && otherPassword);
assert.equal(new URL(backend).hostname, "127.0.0.1");
const masteryCandidate = true;
const packVersion = "1.9.0";
const packName = "SRD 5.2.1 — Human Fighter/Soldier and authored Fighter progression subset";
const referencePackVersion = packVersion;
const referencePackName = packName;
process.chdir(app);
process.env.VITE_API_BASE = backend;
const { chromium } = createRequire(import.meta.url)(core);
const cacheDir = await mkdtemp(path.join(os.tmpdir(), "starlights-fighter-vite-"));
let server;
try {
  server = await createServer({ configFile: path.join(app, "vite.config.ts"), configLoader: "runner",
    logLevel: "silent", cacheDir,
    server: { host: "127.0.0.1", port: 0, strictPort: true, open: false, hmr: false } });
} catch (error) {
  await rm(cacheDir, { recursive: true, force: true });
  throw error;
}
let browser;
const errors = [], failures = [];
const diagnostics = new Set();
const probeStarted = performance.now();
let step = "sign in and create package A";
const elapsed = () => Math.round(performance.now() - probeStarted);
const redact = (value) => String(value)
  .replaceAll(username, "[redacted]").replaceAll(password, "[redacted]")
  .replaceAll(otherUsername, "[redacted]").replaceAll(otherPassword, "[redacted]")
  .replace(/(\/characters\/)[^/?\s"]+/g, "$1{id}")
  .replace(/\b[0-9a-f]{8}-[0-9a-f-]{27,}\b/ig, "{id}")
  .replace(/\b[0-9a-f]{16,}\b/ig, "{id}");
function redactBody(value) {
  if (Array.isArray(value)) return value.map(redactBody);
  if (value && typeof value === "object") return Object.fromEntries(Object.entries(value).map(([key, item]) =>
    [key, /id$|token|password|username|cookie|authorization/i.test(key) ? "[redacted]" : redactBody(item)]));
  return typeof value === "string" ? redact(value) : value;
}
try {
  await server.listen();
  const origin = `http://127.0.0.1:${server.httpServer.address().port}`;
  browser = await chromium.launch({ executablePath: chromiumPath, headless: true,
    args: ["--disable-background-networking", "--disable-component-update", "--disable-sync",
      "--no-first-run", "--no-default-browser-check"] });
  const context = await browser.newContext();
  await context.route("**/*", async (route) => {
    const url = new URL(route.request().url());
    if (url.hostname !== "127.0.0.1" && url.hostname !== "localhost") await route.abort("blockedbyclient");
    else await route.continue();
  });
  const page = await context.newPage();
  const requests = new WeakMap();
  const mutations = [];
  let levelTenWeaponEdit = null;
  function rememberMutation(event) {
    mutations.push(event);
    if (mutations.length > 8) mutations.shift();
  }
  page.on("response", (response) => {
    const request = response.request();
    const info = requests.get(request);
    if (!info) return;
    const received = { step, atMs: elapsed(), status: response.status() };
    const optionsConflict = request.method() === "GET" && response.status() === 409
      && new URL(response.url()).pathname.endsWith("/authored-advancement/options");
    if (!optionsConflict && request.method() !== "POST") return;
    if (request.method() === "POST") rememberMutation({ ...info, ...received, phase: "response" });
    const task = (async () => {
      if (!optionsConflict) return;
      // Capture before awaiting the body so later UI actions cannot rewrite the causal context.
      const recentMutations = [...mutations];
      failures.push(`Unexpected options 409: ${info.path}`);
      let body;
      try {
        const text = await response.text();
        try { body = redactBody(JSON.parse(text)); } catch { body = redact(text); }
      } catch { body = "[response body unavailable]"; }
      console.log(`Options 409 probe: ${JSON.stringify({
        request: info, response: received, durationMs: received.atMs - info.atMs,
        problemCode: body?.code ?? body?.extensions?.code ?? null, body, recentMutations
      })}`);
    })().catch(() => failures.push("Options 409 diagnostic capture failed"));
    diagnostics.add(task);
    void task.finally(() => diagnostics.delete(task));
  });
  let signedIn = false;
  let checkingRejection = false;
  page.on("pageerror", (error) => errors.push(error.message));
  page.on("console", (message) => {
    if (message.type() === "error" && !(checkingRejection && (message.text().includes("400") || message.text().includes("409")))
      && !(!signedIn && message.text().includes("401")
      && message.location().url.endsWith("/api/identity/session"))
      && !message.text().includes("ERR_BLOCKED_BY_CLIENT")) {
      const location = message.location().url;
      const path = location ? new URL(location).pathname.replace(
        /[0-9a-f]{8}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{12}/ig, "{id}") : "";
      errors.push(`${message.text()} (${path})`);
    }
  });
  page.on("request", (request) => {
    const url = new URL(request.url());
    if (url.pathname.startsWith("/api/characters")) {
      const body = request.method() === "POST" ? request.postDataJSON() : null;
      const info = { path: redact(url.pathname), method: request.method(), step, atMs: elapsed(),
        expectedRevision: url.searchParams.get("expectedRevision") ?? body?.expectedRevision ?? null,
        targetLevel: url.searchParams.get("targetLevel") ?? body?.targetLevel ?? null };
      requests.set(request, info);
      if (request.method() === "POST") rememberMutation({ ...info, phase: "request" });
      if (levelTenWeaponEdit && url.pathname.startsWith(levelTenWeaponEdit.characterPath)) {
        if (request.method() === "GET" && url.pathname.endsWith("/authored-advancement/options")
          && url.searchParams.get("targetLevel") === "10") levelTenWeaponEdit.options.push(info);
        if (request.method() === "POST" && url.pathname.endsWith("/authored-wield"))
          levelTenWeaponEdit.saves.push(info);
      }
    }
    if (new URL(request.url()).pathname.endsWith("/advancement/build")
      && !new URL(request.url()).pathname.endsWith("/authored-advancement/build"))
      failures.push(`Unexpected retired advancement request: ${request.method()} ${request.url()}`);
  });
  page.on("requestfailed", (request) => {
    const reason = request.failure()?.errorText ?? "";
    if (!reason.includes("ERR_BLOCKED_BY_CLIENT") && !reason.includes("ERR_ABORTED"))
      failures.push(`${request.method()} ${request.url()}: ${reason}`);
  });
  await page.goto(origin, { waitUntil: "domcontentloaded" });
  await page.getByLabel("Username").fill(username);
  await page.getByLabel("Password").fill(password);
  const login = page.waitForResponse((response) =>
    new URL(response.url()).pathname === "/api/identity/session" && response.status() === 200);
  await page.getByRole("button", { name: "Sign in", exact: true }).click();
  await login;
  signedIn = true;
  await page.goto(`${origin}/characters/create`, { waitUntil: "domcontentloaded" });
  await page.getByLabel("Character name").fill("Authored Fighter");
  const pack = page.locator("#character-ruleset option").filter({ hasText: `${packName} v${packVersion}` });
  await pack.waitFor({ state: "attached" });
  await page.locator("#character-ruleset").selectOption(await pack.getAttribute("value"));
  const creation = page.waitForResponse((response) =>
    response.request().method() === "POST" && new URL(response.url()).pathname === "/api/characters");
  await page.getByRole("button", { name: "Create character", exact: true }).click();
  const created = await creation;
  assert.equal(created.status(), 201, await created.text());
  const { id } = await created.json();
  const anonymous = await browser.newContext();
  const anonymousRead = await anonymous.request.get(new URL(`/api/characters/${id}/build`, backend).href);
  assert.equal(anonymousRead.status(), 401);
  await anonymous.close();
  const other = await browser.newContext();
  const otherPage = await other.newPage();
  await otherPage.goto(origin, { waitUntil: "domcontentloaded" });
  await otherPage.getByLabel("Username").fill(otherUsername);
  await otherPage.getByLabel("Password").fill(otherPassword);
  const otherLogin = otherPage.waitForResponse((response) =>
    new URL(response.url()).pathname === "/api/identity/session" && response.status() === 200);
  await otherPage.getByRole("button", { name: "Sign in", exact: true }).click();
  await otherLogin;
  const nonOwner = await otherPage.evaluate(async (id) => {
    const response = await fetch(`/api/characters/${id}/authored-advancement/build`);
    return response.status;
  }, id);
  assert.equal(nonOwner, 404);
  await other.close();
  async function post(suffix, body) {
    return page.evaluate(async ({ id, suffix, body }) => {
      const token = await (await fetch("/api/identity/antiforgery")).json();
      const response = await fetch(`/api/characters/${id}/${suffix}`, { method: "POST",
        headers: { "Content-Type": "application/json", [token.headerName]: token.requestToken },
        body: JSON.stringify(body) });
      if (!response.ok) throw new Error(`${suffix}: ${response.status} ${await response.text()}`);
      return response.json();
    }, { id, suffix, body });
  }
  async function read(suffix) {
    return page.evaluate(async ({ id, suffix }) => {
      const response = await fetch(`/api/characters/${id}/${suffix}`);
      if (!response.ok) throw new Error(`${suffix}: ${response.status} ${await response.text()}`);
      return response.json();
    }, { id, suffix });
  }
  async function readFor(characterId, suffix) {
    return page.evaluate(async ({ characterId, suffix }) => {
      const response = await fetch(`/api/characters/${characterId}/${suffix}`);
      if (!response.ok) throw new Error(`${suffix}: ${response.status} ${await response.text()}`);
      return response.json();
    }, { characterId, suffix });
  }
  async function postFor(characterId, suffix, body) {
    const build = await readFor(characterId, "build");
    return page.evaluate(async ({ characterId, suffix, body, revision }) => {
      const token = await (await fetch("/api/identity/antiforgery")).json();
      const response = await fetch(`/api/characters/${characterId}/${suffix}`, { method: "POST",
        headers: { "Content-Type": "application/json", [token.headerName]: token.requestToken },
        body: JSON.stringify({ ...body, expectedRevision: revision, operationId: body.operationId ?? crypto.randomUUID() }) });
      if (!response.ok) throw new Error(`${suffix}: ${response.status} ${await response.text()}`);
      return response.json();
    }, { characterId, suffix, body, revision: build.revision });
  }
  async function chooseFor(characterId, suffix, ...answers) {
    const build = await readFor(characterId, "build");
    const matches = build.selections.filter((selection) => selection.id.endsWith(suffix));
    assert.equal(matches.length, 1, `Expected one ${suffix} selection for ${characterId}`);
    return postFor(characterId, "choices", { selectionId: matches[0].id, answers });
  }
  async function chooseHumanSoldier(characterId) {
    await chooseFor(characterId, "/background", "srd521:background:soldier");
    await chooseFor(characterId, "/size", "srd521:size:medium");
    await chooseFor(characterId, "/ability-increases", "srd521:soldier-increases:str-con");
    await chooseFor(characterId, "/skills", "srd521:skill:insight", "srd521:skill:survival");
    await chooseFor(characterId, "/skillful", "srd521:skill:perception");
    await chooseFor(characterId, "/gaming-set", "srd521:gaming-set:dice");
    await chooseFor(characterId, "/versatile", "srd521:origin-feat:alert");
    await chooseFor(characterId, "/languages", "srd521:language:dwarvish", "srd521:language:elvish");
    await chooseFor(characterId, "/background/srd521:background:soldier/equipment", "srd521:soldier-package:a");
  }
  async function openWeapons(characterId) {
    await page.goto(`${origin}/characters/${characterId}/build`, { waitUntil: "domcontentloaded" });
    await page.getByRole("button", { name: /^Class\s/ }).first().click();
    try { await page.getByRole("heading", { name: "Wielded weapons" }).waitFor({ timeout: 30000 }); }
    catch { throw new Error(`Missing weapon editor: ${await page.locator("body").innerText()}`); }
  }
  // Selects explicit item/use/hand choices in the real editor and saves the complete allocation set.
  async function allocate(characterId, picks) {
    for (const [item, option] of picks) {
      const select = page.getByLabel(item, { exact: true });
      await select.waitFor();
      await page.waitForFunction((element) => !element.disabled, await select.elementHandle());
      await select.selectOption({ label: option });
    }
    const button = page.getByRole("button", { name: "Save wielded weapons" });
    try { await page.waitForFunction((element) => !element.disabled, await button.elementHandle(), { timeout: 15000 }); }
    catch { throw new Error(`Weapon save unavailable: ${await page.locator("body").innerText()}`); }
    const started = Date.now();
    const saved = page.waitForResponse((response) => response.request().method() === "POST"
      && new URL(response.url()).pathname === `/api/characters/${characterId}/authored-wield`, { timeout: 120000 });
    await button.click();
    const response = await saved;
    console.log(`Weapon allocation saved in ${Date.now() - started} ms`);
    assert.equal(response.status(), 200, await response.text());
    assert.equal(response.request().postDataJSON().expectedContent.packVersion, packVersion);
    return response.json();
  }
  async function chooseStyle(characterId, container, style) {
    const saved = page.waitForResponse((response) => response.request().method() === "POST"
      && new URL(response.url()).pathname === `/api/characters/${characterId}/choices`);
    await container.getByRole("button", { name: new RegExp(`^Choose ${style} for `) }).click();
    assert.equal((await saved).status(), 200);
  }
  function attackOf(view, name) {
    const matches = view.attacks.filter((item) => item.name === name);
    assert.equal(matches.length, 1, `${name}: ${JSON.stringify(view)}`);
    return matches[0];
  }
  step = "package A abilities, class, skills and masteries";
  await post("ability-generation", { expectedRevision: 0, operationId: crypto.randomUUID(),
    method: "physical-dice", confirmReplacement: true });
  await post("ability-scores", { expectedRevision: 1, operationId: crypto.randomUUID(),
    inputs: { strength: 13, dexterity: 13, constitution: 14, intelligence: 12, wisdom: 10, charisma: 8 } });
  await page.goto(`${origin}/characters/${id}`, { waitUntil: "domcontentloaded" });
  await page.getByRole("button", { name: /^Class\s/ }).first().click();
  const chosen = page.waitForResponse((response) => response.request().method() === "POST"
    && new URL(response.url()).pathname === `/api/characters/${id}/choices`);
  await page.getByRole("button", { name: /^Choose Fighter for / }).click();
  assert.equal((await chosen).status(), 200);
  await chooseHumanSoldier(id);
  if (masteryCandidate) {
    for (const mastery of ["Spear — Sap", "Maul — Topple", "Greatclub — Push"]) {
      const saved = page.waitForResponse((response) => response.request().method() === "POST"
        && new URL(response.url()).pathname === `/api/characters/${id}/choices`);
      await page.getByRole("button", { name: new RegExp(`^Choose ${mastery} for `) }).click();
      assert.equal((await saved).status(), 200);
    }
    await page.reload({ waitUntil: "domcontentloaded" });
    await page.getByRole("button", { name: /^Class\s/ }).first().click();
    const initialMastery = (await read("build")).selections.find((item) => item.id.endsWith("/weapon-masteries"));
    assert.equal(initialMastery.count, 3);
    assert.deepEqual(initialMastery.answers, ["srd521:mastery:spear", "srd521:mastery:maul", "srd521:mastery:greatclub"]);
    assert.equal((await read("build")).ownedItems.length, 0);
    const sheet = (await read("build")).sheet;
    assert.equal(sheet.statistics.find((item) => item.id === "strength.save")?.value, 4);
    assert.equal(sheet.statistics.find((item) => item.id === "constitution.save")?.value, 4);
    assert.deepEqual((await read("build")).sheet.attacks, []);
  }
  step = "package A style, equipment claim and wear";
  for (const choice of ["Defense", "Fighter package A"]) {
    if (choice === "Fighter package A") {
      await page.getByRole("button", { name: /^Equipment\s/ }).first().click();
    }
    const button = page.getByRole("button", { name: new RegExp(`^Choose ${choice} for `) });
    try { await button.waitFor({ timeout: 10000 }); }
    catch { throw new Error(`Missing ${choice}: ${await page.locator("body").innerText()}`); }
    const saved = page.waitForResponse((response) => response.request().method() === "POST"
      && new URL(response.url()).pathname === `/api/characters/${id}/choices`);
    await button.click();
    const response = await saved;
    assert.equal(response.status(), 200);
    if (choice === "Defense") {
      const request = response.request().postDataJSON();
      const accepted = await response.json();
      const replay = await post("choices", request);
      assert.equal(replay.acceptedRevision, accepted.acceptedRevision);
      assert.equal((await read("build")).revision, accepted.revision);
    }
  }
  const soldierPackage = (await readFor(id, "build")).selections.find((item) =>
    item.id.endsWith("/background/srd521:background:soldier/equipment"));
  await postFor(id, "equipment-claims", { selectionId: soldierPackage.id });
  await page.goto(`${origin}/characters/${id}/build`, { waitUntil: "domcontentloaded" });
  await page.getByRole("button", { name: /^Equipment\s/ }).first().click();
  try { await page.getByRole("button", { name: "Claim package" }).waitFor({ timeout: 10000 }); }
  catch { throw new Error(`Missing claim: ${await page.locator("body").innerText()}`); }
  const claimed = page.waitForResponse((response) => response.request().method() === "POST"
    && new URL(response.url()).pathname === `/api/characters/${id}/equipment-claims`);
  await page.getByRole("button", { name: "Claim package" }).click();
  assert.equal((await claimed).status(), 200);
  const equipped = page.waitForResponse((response) => response.request().method() === "POST"
    && new URL(response.url()).pathname === `/api/characters/${id}/equipment`);
  await page.getByLabel("Wear armor").selectOption({ label: "Chain Mail" });
  assert.equal((await equipped).status(), 200);
  await page.goto(`${origin}/characters/${id}/build`, { waitUntil: "domcontentloaded" });
  await page.getByRole("button", { name: /^Class\s/ }).first().click();
  const level = page.getByLabel("Target level");
  await level.waitFor();
  assert.equal((await read("build")).selections.some((item) => item.id.endsWith("/subclass")), false);
  step = "advance to 3 and choose Champion";
  await level.selectOption("3");
  await page.getByText("Level 3 gain (d10)").waitFor();
  const levelSaved = page.waitForResponse((response) => response.request().method() === "POST"
    && new URL(response.url()).pathname === `/api/characters/${id}/authored-advancement/gains`);
  await page.getByRole("button", { name: "Review level change" }).click();
  assert.equal((await levelSaved).status(), 200);
  const champion = page.getByRole("button", { name: /^Choose Champion for / });
  await champion.waitFor();
  const championSaved = page.waitForResponse((response) => response.request().method() === "POST"
    && new URL(response.url()).pathname === `/api/characters/${id}/choices`);
  await champion.click();
  assert.equal((await championSaved).status(), 200);
  // Wait for the accepted selection revision to settle before editing the next level.
  await page.reload({ waitUntil: "domcontentloaded" });
  await page.getByRole("button", { name: /^Class\s/ }).first().click();
  await page.getByLabel("Target level").waitFor();
  step = "advance to 5 and reopen";
  const levelFiveSaved = page.waitForResponse((response) => response.request().method() === "POST"
    && new URL(response.url()).pathname === `/api/characters/${id}/authored-advancement/gains`, { timeout: 120000 });
  await page.getByLabel("Target level").selectOption("5");
  await page.getByText("Level 5 gain (d10)").waitFor();
  const reviewLevelFive = page.getByRole("button", { name: "Review level change" });
  if (await reviewLevelFive.isDisabled()) {
    throw new Error(`Level 5 review disabled: ${await page.locator("body").innerText()}`);
  }
  await reviewLevelFive.click();
  try { assert.equal((await levelFiveSaved).status(), 200); }
  catch (error) {
    throw new Error(`Level 5 submission missing at ${step}; recent mutations: ${JSON.stringify(mutations)}`, { cause: error });
  }
  await page.goto(`${origin}/characters/${id}/build`, { waitUntil: "domcontentloaded" });
  await page.getByRole("button", { name: /^Class\s/ }).first().click();
  await page.getByLabel("Target level").waitFor();
  const reopened = await read("build");
  assert.equal(reopened.content.packId, "srd-5.2.1-fighter-authored");
  assert.equal(reopened.content.packVersion, packVersion);
  assert.equal(reopened.sheetReady, true);
  if (masteryCandidate) {
    assert.equal(reopened.sheet.statistics.find((item) => item.id === "strength.save")?.value, 5);
    assert.equal(reopened.sheet.statistics.find((item) => item.id === "constitution.save")?.value, 5);
  }
  assert.deepEqual(reopened.selections.find((item) => item.id.endsWith("/skills")).answers,
    ["srd521:skill:insight", "srd521:skill:survival"]);
  for (const id of ["insight-proficiency-contribution", "survival-proficiency-contribution", "second-wind-maximum-uses"]) {
    assert.equal(reopened.sheet.statistics.find((item) => item.id === id)?.value, 3);
  }
  assert.ok(reopened.sheet.statistics.some((item) => item.name === "insight proficiency contribution"));
  const displayedInsight = page.getByText("insight proficiency contribution", { exact: true });
  await displayedInsight.waitFor();
  assert.equal(await displayedInsight.locator("..").locator("dd").first().innerText(), "3");
  assert.equal(reopened.selections.find((item) => item.id.endsWith("/subclass")).answers[0], "srd521:subclass:champion");
  assert.ok(reopened.sheet.entries.some((item) => item.name === "Improved Critical"));
  assert.equal((await read("authored-advancement/build")).hitPoints, 44);
  assert.equal(reopened.sheet.statistics.find((item) => item.id === "attack-action-attacks")?.value, 2);
  assert.ok(reopened.sheet.entries.some((item) => item.name === "Extra Attack"));
  assert.ok(reopened.selections.some((item) => item.id.endsWith("/feat-4") && item.answers.length === 0));
  assert.equal(reopened.sheet.statistics.find((item) => item.id === "armor-class")?.value, 17);
  assert.ok(reopened.ownedItems.some((item) => item.name === "Chain Mail" && item.id === reopened.armorId));
  assert.equal(reopened.selections.find((item) => item.id.endsWith("/fighting-style")).answers[0],
    "srd521:fighting-style:defense");
  if (masteryCandidate) {
    assert.equal(reopened.selections.find((item) => item.id.endsWith("/weapon-masteries")).count, 4);
    const fourthMastery = page.waitForResponse((response) => response.request().method() === "POST"
      && new URL(response.url()).pathname === `/api/characters/${id}/choices`);
    await page.getByRole("button", { name: /^Choose Flail — Sap for / }).click();
    assert.equal((await fourthMastery).status(), 200);
    await page.reload({ waitUntil: "domcontentloaded" });
    await page.getByRole("button", { name: /^Class\s/ }).first().click();
    assert.equal((await read("build")).selections.find((item) => item.id.endsWith("/weapon-masteries")).answers.length, 4);
  }
  step = "level 4 feat and ability improvements";
  const featSaved = page.waitForResponse((response) => response.request().method() === "POST"
    && new URL(response.url()).pathname === `/api/characters/${id}/choices`);
  await page.getByRole("button", { name: /^Choose Ability Score Improvement for / }).click();
  assert.equal((await featSaved).status(), 200);
  const improvements = page.getByRole("heading", { name: "Ability score improvements" }).locator("../../..");
  async function waitForNumericEditor(origin) {
    try {
      await improvements.getByRole("button", { name: "Retry pending ability decision" }).waitFor({ state: "hidden", timeout: 30000 });
      await improvements.locator("section").filter({ hasText: origin }).locator("select:not(:disabled)").first().waitFor({ timeout: 30000 });
    } catch { throw new Error(`Numeric editor did not become available: ${await page.locator("body").innerText()}`); }
  }
  try { await improvements.getByLabel("Ability 1").waitFor({ timeout: 10000 }); }
  catch { throw new Error(`Missing numeric editor; ${await page.locator("body").innerText()}; numeric=${JSON.stringify(await read("numeric-feat-decisions"))}`); }
  await improvements.getByLabel("Ability 1").selectOption({ label: "Strength" });
  const asiSaved = page.waitForResponse((response) => response.request().method() === "POST"
    && new URL(response.url()).pathname === `/api/characters/${id}/numeric-feat-decisions`);
  await improvements.getByRole("button", { name: "Save ability improvement" }).click();
  assert.equal((await asiSaved).status(), 200);
  await waitForNumericEditor("/feat-4/");
  await page.reload({ waitUntil: "domcontentloaded" });
  await page.getByRole("button", { name: /^Class\s/ }).first().click();
  assert.equal((await read("build")).abilities.find((item) => item.id === "strength").score, 17);
  await improvements.getByLabel("Increase option").selectOption("1");
  await improvements.getByLabel("Ability 1").selectOption({ label: "Strength" });
  await improvements.getByLabel("Ability 2").selectOption({ label: "Constitution" });
  const splitSaved = page.waitForResponse((response) => response.request().method() === "POST"
    && new URL(response.url()).pathname === `/api/characters/${id}/numeric-feat-decisions`);
  await improvements.getByRole("button", { name: "Save ability improvement" }).click();
  assert.equal((await splitSaved).status(), 200);
  await waitForNumericEditor("/feat-4/");
  await page.reload({ waitUntil: "domcontentloaded" });
  await page.getByRole("button", { name: /^Class\s/ }).first().click();
  const splitBuild = await read("build");
  assert.equal(splitBuild.abilities.find((item) => item.id === "strength").score, 16);
  assert.equal(splitBuild.abilities.find((item) => item.id === "constitution").score, 16);
  assert.equal((await read("authored-advancement/build")).hitPoints, 49);
  step = "intentional missing-token and stale-choice rejection";
  checkingRejection = true;
  const rejected = await page.evaluate(async ({ id, revision }) => {
    const body = { expectedRevision: revision, operationId: crypto.randomUUID(),
      selectionId: "invalid-selection", answers: [] };
    const noToken = await fetch(`/api/characters/${id}/choices`, { method: "POST",
      headers: { "Content-Type": "application/json" }, body: JSON.stringify(body) });
    const token = await (await fetch("/api/identity/antiforgery")).json();
    const stale = await fetch(`/api/characters/${id}/choices`, { method: "POST",
      headers: { "Content-Type": "application/json", [token.headerName]: token.requestToken },
      body: JSON.stringify({ ...body, expectedRevision: 0 }) });
    return { noToken: noToken.status, stale: stale.status, problem: await stale.json() };
  }, { id, revision: reopened.revision });
  checkingRejection = false;
  assert.ok([400, 403].includes(rejected.noToken));
  assert.equal(rejected.stale, 409);
  assert.equal((await read("build")).revision, splitBuild.revision);
  step = "lower to 2";
  const lowered = page.waitForResponse((response) => response.request().method() === "POST"
    && new URL(response.url()).pathname === `/api/characters/${id}/authored-advancement/gains`);
  await page.getByLabel("Target level").selectOption("2");
  await page.getByRole("button", { name: "Review level change" }).click();
  assert.equal((await lowered).status(), 200);
  const after = await read("build");
  if (masteryCandidate) {
    const excess = after.selections.find((item) => item.id.endsWith("/weapon-masteries"));
    assert.equal(excess.count, 3);
    assert.equal(excess.answers.length, 4);
    assert.ok(excess.recordedAnswers.every((item) => item.state === "invalid"));
    assert.equal(after.buildComplete, false);
    assert.ok(!after.sheet?.entries.some((item) =>
      ["Spear — Sap", "Maul — Topple", "Greatclub — Push", "Flail — Sap"].includes(item.name)));
  }
  assert.equal(after.selections.some((item) => item.id.endsWith("/subclass")), false);
  assert.ok(after.retainedAnswers.some((item) => item.answerId === "srd521:subclass:champion"));
  assert.equal((await read("authored-advancement/build")).hitPoints, 20);
  step = "restore to 5";
  const raised = page.waitForResponse((response) => response.request().method() === "POST"
    && new URL(response.url()).pathname === `/api/characters/${id}/authored-advancement/gains`, { timeout: 120000 });
  await page.getByLabel("Target level").selectOption("5");
  await page.getByRole("button", { name: "Review level change" }).click();
  try { assert.equal((await raised).status(), 200); }
  catch (error) {
    throw new Error(`Level 5 restore failed at ${step}; recent mutations: ${JSON.stringify(mutations)}; request failures: ${JSON.stringify(failures)}`, { cause: error });
  }
  const restored = await read("build");
  if (masteryCandidate) {
    const restoredMastery = restored.selections.find((item) => item.id.endsWith("/weapon-masteries"));
    assert.equal(restoredMastery.count, 4);
    assert.equal(restoredMastery.answers.length, 4);
    assert.ok(restoredMastery.recordedAnswers.every((item) => item.state === "active"));
    for (const name of ["Spear — Sap", "Maul — Topple", "Greatclub — Push", "Flail — Sap"]) {
      assert.ok(restored.sheet.entries.some((item) => item.name === name));
    }
  }
  assert.deepEqual(restored.selections.find((item) => item.id.endsWith("/skills")).answers,
    ["srd521:skill:insight", "srd521:skill:survival"]);
  assert.equal(restored.selections.find((item) => item.id.endsWith("/subclass")).answers[0], "srd521:subclass:champion");
  assert.equal((await read("authored-advancement/build")).hitPoints, 49);
  step = "advance to 6 and second ability improvement";
  const levelSixSaved = page.waitForResponse((response) => response.request().method() === "POST"
    && new URL(response.url()).pathname === `/api/characters/${id}/authored-advancement/gains`, { timeout: 90000 });
  await page.getByLabel("Target level").selectOption("6");
  await page.getByText("Level 6 gain (d10)").waitFor();
  await page.getByRole("button", { name: "Review level change" }).click();
  assert.equal((await levelSixSaved).status(), 200);
  await page.goto(`${origin}/characters/${id}/build`, { waitUntil: "domcontentloaded" });
  await page.getByRole("button", { name: /^Class\s/ }).first().click();
  const featSix = page.getByText("srd521:character:authored-fighter/class/srd521:class:fighter/feat-6", { exact: true })
    .locator("../../..");
  const featSixSaved = page.waitForResponse((response) => response.request().method() === "POST"
    && new URL(response.url()).pathname === `/api/characters/${id}/choices`);
  await featSix.getByRole("button", { name: /^Choose Ability Score Improvement for / }).click();
  assert.equal((await featSixSaved).status(), 200);
  const second = improvements.locator("section").filter({ hasText: "/feat-6/" });
  await second.getByLabel("Ability 1").selectOption({ label: "Strength" });
  const secondSaved = page.waitForResponse((response) => response.request().method() === "POST"
    && new URL(response.url()).pathname === `/api/characters/${id}/numeric-feat-decisions`);
  await second.getByRole("button", { name: "Save ability improvement" }).click();
  assert.equal((await secondSaved).status(), 200);
  await waitForNumericEditor("/feat-6/");
  await page.reload({ waitUntil: "domcontentloaded" });
  await page.getByRole("button", { name: /^Class\s/ }).first().click();
  const twice = await read("build");
  assert.equal(twice.abilities.find((item) => item.id === "strength").score, 18);
  assert.equal(twice.abilities.find((item) => item.id === "constitution").score, 16);
  assert.equal((await read("authored-advancement/build")).hitPoints, 58);
  step = "advance to 10 and reopen";
  const levelTenSaved = page.waitForResponse((response) => response.request().method() === "POST"
    && new URL(response.url()).pathname === `/api/characters/${id}/authored-advancement/gains`, { timeout: 90000 });
  await page.getByLabel("Target level").selectOption("10");
  await page.getByText("Level 10 gain (d10)").waitFor();
  await page.getByRole("button", { name: "Review level change" }).click();
  assert.equal((await levelTenSaved).status(), 200);
  await page.goto(`${origin}/characters/${id}/build`, { waitUntil: "domcontentloaded" });
  const levelTen = await read("build");
  assert.equal((await read("authored-advancement/build")).hitPoints, 94);
  assert.equal(levelTen.sheet.statistics.find((item) => item.id === "proficiency-bonus")?.value, 4);
  assert.equal(levelTen.sheet.statistics.find((item) => item.id === "second-wind-maximum-uses")?.value, 4);
  assert.equal(levelTen.sheet.statistics.find((item) => item.id === "indomitable-maximum-uses")?.value, 1);
  if (masteryCandidate) {
    assert.equal(levelTen.sheet.statistics.find((item) => item.id === "strength.save")?.value, 8);
    assert.equal(levelTen.sheet.statistics.find((item) => item.id === "constitution.save")?.value, 7);
  }
  assert.ok(levelTen.sheet.entries.some((item) => item.name === "Heroic Warrior"));
  assert.deepEqual(levelTen.sheet.attacks, []);
  assert.ok(levelTen.selections.some((item) => item.id.endsWith("/additional-style") && item.answers.length === 0));
  assert.deepEqual(levelTen.selections.find((item) => item.id.endsWith("/skills")).answers,
    ["srd521:skill:insight", "srd521:skill:survival"]);
  assert.equal(levelTen.selections.find((item) => item.id.endsWith("/fighting-style")).answers[0],
    "srd521:fighting-style:defense");
  assert.equal(levelTen.sheet.statistics.find((item) => item.id === "armor-class")?.value, 17);
  if (masteryCandidate) {
    // Champion's additional style; Great Weapon Fighting is only a conditional two-handed alternative.
    step = "package A level 10 styles and weapons";
    await openWeapons(id);
    const initialWield = await read("authored-wield");
    assert.equal(initialWield.content.packVersion, packVersion);
    assert.deepEqual(initialWield.allocations, []);
    assert.deepEqual(initialWield.attacks, []);
    const additionalId = levelTen.selections.find((item) => item.id.endsWith("/additional-style")).id;
    const additional = page.getByText(additionalId, { exact: true }).locator("../../..");
    await chooseStyle(id, additional, "Great Weapon Fighting");
    // Observe editor mount, both weapon saves and readback, including successful redundant GETs.
    levelTenWeaponEdit = { characterPath: `/api/characters/${id}/`, options: [], saves: [] };
    await openWeapons(id);
    assert.equal(await page.getByLabel("Target level").inputValue(), "10");
    assert.deepEqual((await read("build")).selections.find((item) => item.id === additionalId).answers,
      ["srd521:fighting-style:great-weapon-fighting"]);
    const flail = attackOf((await allocate(id, [["Flail", "Melee · left-hand"]])).build, "Flail");
    assert.equal(flail.state, "resolved");
    assert.equal(flail.toHit, 8);
    assert.equal(flail.damage, "1d8+4 bludgeoning");
    assert.deepEqual(flail.alternatives, []);
    await page.getByText("Attack 8 · 1d8+4 bludgeoning").waitFor();
    await allocate(id, [["Flail", "Not wielded"], ["Greatsword", "Melee (two hands) · left-hand, right-hand"]]);
    await page.getByText("Attack 8 · 2d6+4 slashing").waitFor();
    await openWeapons(id);
    await page.getByText("Attack 8 · 2d6+4 slashing").waitFor();
    await page.getByText("Two-handed melee use: Treat each qualifying damage die roll of 1 or 2 as 3.").waitFor();
    const greatView = await read("authored-wield");
    assert.equal(greatView.allocations.length, 1);
    assert.deepEqual(greatView.allocations[0].handIds, ["left-hand", "right-hand"]);
    assert.equal(greatView.allocations[0].valid, true);
    const greatsword = attackOf(greatView, "Greatsword");
    assert.equal(greatsword.state, "resolved");
    assert.equal(greatsword.toHit, 8);
    assert.equal(greatsword.damage, "2d6+4 slashing");
    assert.deepEqual(greatsword.alternatives.map((item) => [item.kind, item.condition]),
      [["damage-die-minimum", "Two-handed melee use"]]);
    assert.ok(greatsword.alternatives[0].source.includes("great-weapon-fighting"), greatsword.alternatives[0].source);
    const readStarted = Date.now();
    const greatBuild = await read("build");
    console.log(`Level 10 build read in ${Date.now() - readStarted} ms`);
    assert.deepEqual(greatBuild.sheet.attacks, []);
    assert.equal(greatBuild.weaponId, null);
    assert.equal(greatBuild.sheet.statistics.find((item) => item.id === "armor-class")?.value, 17);
    assert.equal(levelTenWeaponEdit.saves.length, 2, "The regression must exercise both level-10 weapon edits");
    assert.deepEqual(levelTenWeaponEdit.options, [],
      "Unchanged-level options must come from the revision-matched build, not a GET during level-10 weapon editing");
    console.log(`Level 10 weapon options regression passed: 2 wield POSTs (expected revisions ${
      levelTenWeaponEdit.saves.map((item) => item.expectedRevision).join(", ")}), 0 unchanged-level options GETs`);
    levelTenWeaponEdit = null;
    step = "package B create, abilities, class, style and equipment";
    await page.goto(`${origin}/characters/create`, { waitUntil: "domcontentloaded" });
    await page.getByLabel("Character name").fill("Package B Fighter");
    const option = page.locator("#character-ruleset option").filter({ hasText: `${packName} v${packVersion}` });
    await option.waitFor({ state: "attached" });
    await page.locator("#character-ruleset").selectOption(await option.getAttribute("value"));
    const createdB = page.waitForResponse((response) =>
      response.request().method() === "POST" && new URL(response.url()).pathname === "/api/characters");
    await page.getByRole("button", { name: "Create character", exact: true }).click();
    const responseB = await createdB;
    assert.equal(responseB.status(), 201);
    const { id: idB } = await responseB.json();
    await page.evaluate(async (characterId) => {
      for (const [suffix, body] of [
        ["ability-generation", { expectedRevision: 0, operationId: crypto.randomUUID(),
          method: "physical-dice", confirmReplacement: true }],
        ["ability-scores", { expectedRevision: 1, operationId: crypto.randomUUID(),
          inputs: { strength: 13, dexterity: 13, constitution: 14, intelligence: 12, wisdom: 10, charisma: 8 } }]
      ]) {
        const token = await (await fetch("/api/identity/antiforgery")).json();
        const response = await fetch(`/api/characters/${characterId}/${suffix}`, {
          method: "POST", headers: { "Content-Type": "application/json", [token.headerName]: token.requestToken },
          body: JSON.stringify(body)
        });
        if (!response.ok) throw new Error(`${suffix}: ${response.status}`);
      }
    }, idB);
    await page.goto(`${origin}/characters/${idB}`, { waitUntil: "domcontentloaded" });
    await page.getByRole("button", { name: /^Class\s/ }).first().click();
    const classB = page.waitForResponse((response) => response.request().method() === "POST"
      && new URL(response.url()).pathname === `/api/characters/${idB}/choices`);
    await page.getByRole("button", { name: /^Choose Fighter for / }).click();
    assert.equal((await classB).status(), 200);
    await chooseHumanSoldier(idB);
    const styleB = page.waitForResponse((response) => response.request().method() === "POST"
      && new URL(response.url()).pathname === `/api/characters/${idB}/choices`);
    await page.getByRole("button", { name: /^Choose Defense for / }).click();
    assert.equal((await styleB).status(), 200);
    await page.getByRole("button", { name: /^Equipment\s/ }).first().click();
    const chosenB = page.waitForResponse((response) => response.request().method() === "POST"
      && new URL(response.url()).pathname === `/api/characters/${idB}/choices`);
    await page.getByRole("button", { name: /^Choose Fighter package B for / }).click();
    assert.equal((await chosenB).status(), 200);
    const soldierB = (await readFor(idB, "build")).selections.find((item) =>
      item.id.endsWith("/background/srd521:background:soldier/equipment"));
    await postFor(idB, "equipment-claims", { selectionId: soldierB.id });
    await page.goto(`${origin}/characters/${idB}/build`, { waitUntil: "domcontentloaded" });
    await page.getByRole("button", { name: /^Equipment\s/ }).first().click();
    const claimedB = page.waitForResponse((response) => response.request().method() === "POST"
      && new URL(response.url()).pathname === `/api/characters/${idB}/equipment-claims`);
    await page.getByRole("button", { name: "Claim package" }).click();
    assert.equal((await claimedB).status(), 200);
    const wornB = page.waitForResponse((response) => response.request().method() === "POST"
      && new URL(response.url()).pathname === `/api/characters/${idB}/equipment`);
    await page.getByLabel("Wear armor").selectOption({ label: "Studded Leather Armor" });
    assert.equal((await wornB).status(), 200);
    await page.reload({ waitUntil: "domcontentloaded" });
    const reopenedB = await page.evaluate(async (characterId) => {
      const response = await fetch(`/api/characters/${characterId}/build`);
      assertResponse(response);
      return response.json();
      function assertResponse(value) { if (!value.ok) throw new Error(`Build: ${value.status}`); }
    }, idB);
    for (const name of ["Studded Leather Armor", "Scimitar", "Shortsword", "Longbow", "Quiver", "Dungeoneer's Pack"]) {
      assert.ok(reopenedB.ownedItems.some((item) => item.name === name), `Missing ${name}`);
    }
    assert.equal(reopenedB.ownedItems.find((item) => item.name === "Arrows")?.quantity, 20);
    assert.equal(reopenedB.sheet?.gold, 25);
    assert.equal(reopenedB.armorId, reopenedB.ownedItems.find((item) => item.name === "Studded Leather Armor")?.id);
    assert.equal(reopenedB.sheet.statistics.find((item) => item.id === "armor-class")?.value, 14);
    assert.equal(reopenedB.weaponId, null);
    // Package B: explicit Longbow allocation with Archery, then paired Light weapons with Two-Weapon Fighting.
    step = "package B Archery and paired Light weapons";
    await openWeapons(idB);
    const emptyB = await readFor(idB, "authored-wield");
    assert.deepEqual(emptyB.allocations, []);
    const longbowOffer = emptyB.offers.find((offer) => offer.ownedItemId
      === reopenedB.ownedItems.find((item) => item.name === "Longbow").id);
    assert.equal(longbowOffer.state, "available");
    assert.deepEqual(longbowOffer.uses.map((use) => use.handSets), [[["left-hand", "right-hand"]]]);
    await chooseStyle(idB, page, "Archery");
    await openWeapons(idB);
    await allocate(idB, [["Longbow", "Ranged · left-hand, right-hand"]]);
    const longbow = attackOf(await readFor(idB, "authored-wield"), "Longbow");
    assert.equal(longbow.state, "resolved", JSON.stringify(longbow));
    assert.equal(longbow.toHit, 5, JSON.stringify(longbow));
    assert.equal(longbow.damage, "1d8+1 piercing", JSON.stringify(longbow));
    try { await page.getByText("Attack 5 · 1d8+1 piercing").waitFor(); }
    catch (error) {
      throw new Error(`Longbow result was not rendered; API result: ${JSON.stringify(longbow)}; page: ${await page.locator("body").innerText()}`, { cause: error });
    }
    await openWeapons(idB);
    await page.getByText("Attack 5 · 1d8+1 piercing").waitFor();
    const reopenedLongbow = attackOf(await readFor(idB, "authored-wield"), "Longbow");
    assert.equal(reopenedLongbow.state, "resolved");
    assert.equal(reopenedLongbow.toHit, 5);
    assert.equal(reopenedLongbow.damage, "1d8+1 piercing");
    assert.deepEqual(longbow.alternatives, []);
    assert.equal(await page.getByLabel("Longbow", { exact: true }).locator("option:checked").innerText(),
      "Ranged · left-hand, right-hand");
    const archeryBuild = await readFor(idB, "build");
    assert.deepEqual(archeryBuild.selections.find((item) => item.id.endsWith("/fighting-style")).answers,
      ["srd521:fighting-style:archery"]);
    assert.equal(archeryBuild.sheet.statistics.find((item) => item.id === "armor-class")?.value, 13);
    await chooseStyle(idB, page, "Two-Weapon Fighting");
    await openWeapons(idB);
    const lonelyBow = attackOf(await readFor(idB, "authored-wield"), "Longbow");
    assert.equal(lonelyBow.toHit, 3);
    assert.deepEqual(lonelyBow.alternatives, []);
    await allocate(idB, [["Longbow", "Not wielded"], ["Scimitar", "Melee · left-hand"],
      ["Shortsword", "Melee · right-hand"]]);
    await page.getByText("Attack 4 · 1d6+2 slashing").waitFor();
    await openWeapons(idB);
    await page.getByText("Attack 4 · 1d6+2 piercing").waitFor();
    assert.equal(await page.getByText("Eligible Light-weapon extra attack:").count(), 2);
    const pairView = await readFor(idB, "authored-wield");
    assert.equal(pairView.allocations.length, 2);
    assert.ok(pairView.allocations.every((item) => item.valid && item.handIds.length === 1));
    for (const [name, damage] of [["Scimitar", "1d6+2 slashing"], ["Shortsword", "1d6+2 piercing"]]) {
      const attack = attackOf(pairView, name);
      assert.equal(attack.state, "resolved");
      assert.equal(attack.toHit, 4);
      assert.equal(attack.damage, damage);
      assert.deepEqual(attack.alternatives.map((item) => item.kind), ["light-extra-attack"]);
      assert.ok(attack.alternatives[0].source.includes("two-weapon-fighting"), attack.alternatives[0].source);
    }
    const pairBuild = await readFor(idB, "build");
    assert.deepEqual(pairBuild.selections.find((item) => item.id.endsWith("/fighting-style")).answers,
      ["srd521:fighting-style:two-weapon-fighting"]);
    assert.equal(pairBuild.armorId, reopenedB.armorId);
    assert.equal(pairBuild.weaponId, null);
    assert.deepEqual(pairBuild.sheet.attacks, []);
  }
  step = "create and complete the Human Fighter/Soldier reference build";
  await page.goto(`${origin}/characters/create`, { waitUntil: "domcontentloaded" });
  await page.getByLabel("Character name").fill("Mira Reference");
  const referencePack = page.locator("#character-ruleset option")
    .filter({ hasText: `${referencePackName} v${referencePackVersion}` });
  await referencePack.waitFor({ state: "attached" });
  await page.locator("#character-ruleset").selectOption(await referencePack.getAttribute("value"));
  const referenceCreated = page.waitForResponse((response) =>
    response.request().method() === "POST" && new URL(response.url()).pathname === "/api/characters");
  await page.getByRole("button", { name: "Create character", exact: true }).click();
  const referenceResponse = await referenceCreated;
  assert.equal(referenceResponse.status(), 201, await referenceResponse.text());
  const { id: referenceId } = await referenceResponse.json();
  await postFor(referenceId, "ability-generation", { method: "physical-dice", confirmReplacement: true });
  await postFor(referenceId, "ability-scores", {
    inputs: { strength: 15, dexterity: 14, constitution: 13, intelligence: 8, wisdom: 10, charisma: 12 }
  });
  await chooseFor(referenceId, "/class", "srd521:class:fighter");
  await chooseFor(referenceId, "/background", "srd521:background:soldier");
  await chooseFor(referenceId, "/size", "srd521:size:medium");
  await chooseFor(referenceId, "/ability-increases", "srd521:soldier-increases:str-con");
  await chooseFor(referenceId, "/skills", "srd521:skill:insight", "srd521:skill:survival");
  await chooseFor(referenceId, "/skillful", "srd521:skill:perception");
  await chooseFor(referenceId, "/gaming-set", "srd521:gaming-set:dice");
  await chooseFor(referenceId, "/versatile", "srd521:origin-feat:alert");
  await chooseFor(referenceId, "/fighting-style", "srd521:fighting-style:defense");
  await chooseFor(referenceId, "/weapon-masteries",
    "srd521:mastery:greatsword", "srd521:mastery:flail", "srd521:mastery:javelin");
  await chooseFor(referenceId, "/languages", "srd521:language:dwarvish", "srd521:language:elvish");
  await chooseFor(referenceId, "/background/srd521:background:soldier/equipment", "srd521:soldier-package:a");
  await chooseFor(referenceId, "/class/srd521:class:fighter/equipment", "srd521:fighter-package:a");
  const referenceBuild = await readFor(referenceId, "build");
  for (const selection of referenceBuild.selections.filter((item) => item.id.endsWith("/equipment"))) {
    await postFor(referenceId, "equipment-claims", { selectionId: selection.id });
  }
  const claimedReference = await readFor(referenceId, "build");
  const referenceArmor = claimedReference.ownedItems.find((item) => item.name === "Chain Mail");
  const referenceGreatsword = claimedReference.ownedItems.find((item) => item.name === "Greatsword");
  assert.ok(referenceArmor);
  assert.ok(referenceGreatsword);
  await postFor(referenceId, "equipment", { armorId: referenceArmor.id, weaponId: null });
  await postFor(referenceId, "authored-wield", {
    expectedContent: { packId: "srd-5.2.1-fighter-authored", packVersion: referencePackVersion,
      characterElementId: "srd521:character:authored-fighter" },
    allocations: [{ ownedItemId: referenceGreatsword.id, useId: "melee", handIds: ["left-hand", "right-hand"] }]
  });
  const persistedReference = await readFor(referenceId, "build");
  assert.equal(persistedReference.content.packVersion, referencePackVersion);
  assert.equal(persistedReference.buildComplete, true);
  assert.equal(persistedReference.sheetReady, true);
  assert.deepEqual(persistedReference.abilities.map((ability) => ability.score), [17, 14, 14, 8, 10, 12]);
  for (const [statistic, value] of [["athletics", 5], ["intimidation", 3], ["insight", 2],
    ["survival", 2], ["perception", 2], ["passive-perception", 12], ["armor-class", 17]]) {
    assert.equal(persistedReference.sheet.statistics.find((item) => item.id === statistic)?.value, value, statistic);
  }
  assert.equal(persistedReference.sheet.gold, 18);
  await openWeapons(referenceId);
  await page.getByText("Attack 5 · 2d6+3 slashing").waitFor();
  const referenceWeapons = await readFor(referenceId, "authored-wield");
  assert.equal(attackOf(referenceWeapons, "Greatsword").state, "resolved");
  assert.equal(attackOf(referenceWeapons, "Greatsword").toHit, 5);
  assert.equal(attackOf(referenceWeapons, "Greatsword").damage, "2d6+3 slashing");
  await Promise.all([...diagnostics]);
  assert.deepEqual(errors, []);
  assert.deepEqual(failures, []);
  console.log("Authored Fighter browser journey passed");
} finally {
  try {
    await Promise.all([...diagnostics]);
    await browser?.close();
    await server.close();
  } finally {
    await rm(cacheDir, { recursive: true, force: true });
  }
}
