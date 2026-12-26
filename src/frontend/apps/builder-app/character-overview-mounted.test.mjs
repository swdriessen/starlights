import assert from "node:assert/strict";
import { spawn } from "node:child_process";
import { access, mkdtemp, readdir, rm } from "node:fs/promises";
import os from "node:os";
import path from "node:path";
import { fileURLToPath } from "node:url";
import { test } from "node:test";
import { createServer } from "vite";
import { createElement } from "react";
import { renderToStaticMarkup } from "react-dom/server";

const appDirectory = path.dirname(fileURLToPath(import.meta.url));

async function findChromium() {
  const roots = [
    process.env.PLAYWRIGHT_BROWSERS_PATH,
    process.env.LOCALAPPDATA ? path.join(process.env.LOCALAPPDATA, "ms-playwright") : null,
    path.join(os.homedir(), "AppData", "Local", "ms-playwright"),
  ].filter((value) => typeof value === "string");

  for (const root of roots) {
    let entries;
    try { entries = await readdir(root); } catch { continue; }
    const versions = entries.filter((entry) => /^chromium-\d+$/.test(entry))
      .sort((left, right) => Number(right.slice("chromium-".length)) - Number(left.slice("chromium-".length)));
    for (const version of versions) {
      for (const relative of ["chrome-win64/chrome.exe", "chrome-win/chrome.exe"]) {
        const candidate = path.join(root, version, relative);
        try {
          await access(candidate);
          return candidate;
        } catch { /* Try the next locally installed browser revision. */ }
      }
    }
  }
  return null;
}

const chromium = await findChromium();

test("physical dice shows resolved base separately from an unassigned input", async () => {
  const server = await createServer({
    configFile: path.join(appDirectory, "vite.config.ts"),
    logLevel: "silent",
    server: { middlewareMode: true },
  });
  try {
    const { CharacterAbilities } = await server.ssrLoadModule("/src/features/characters/character-abilities.tsx");
    const saved = {
      abilityGeneration: { method: "physical-dice", rolls: [] },
      abilityInputOptions: [3, 18],
      abilities: [{ id: "strength", name: "Strength", input: null, baseScore: 0,
        ordinaryScore: null, maximum: 20, score: null, modifier: null,
        isFallback: true, issue: "missing", sources: [] }],
    };
    const output = renderToStaticMarkup(createElement(CharacterAbilities, {
      saved, inputs: {}, edit: () => {}, unsaved: false, generationPending: false,
    }));
    assert.match(output, /Base score: 0/);
    assert.match(output, /Saved input: missing/);
  } finally {
    await server.close();
  }
});

test("generic sheet renders attacks", async () => {
  const server = await createServer({
    configFile: path.join(appDirectory, "vite.config.ts"),
    logLevel: "silent",
    server: { middlewareMode: true },
  });
  try {
    const { CompletedSheet } = await server.ssrLoadModule("/src/features/characters/character-overview-page.tsx");
    const build = { revision: 1, sheetReady: true, sheet: { statistics: [], entries: [], gold: 0,
      attacks: [{ name: "Greatsword", toHit: 5, damage: "2d6+3 slashing", mastery: "Graze" }] } };
    const output = renderToStaticMarkup(createElement(CompletedSheet, { build }));
    assert.match(output, /Greatsword.*Graze/);
  } finally {
    await server.close();
  }
});

test("mounted Character overview preserves edits and checks generic Defense choice, claim, wear and unresolved results",
  { skip: chromium ? false : "No existing local Chromium browser is installed; no download attempted." }, async () => {
    const profile = await mkdtemp(path.join(os.tmpdir(), "starlights-local-004-c6-overview-"));
    const server = await createServer({
      configFile: path.join(appDirectory, "vite.config.ts"),
      logLevel: "silent",
      server: { host: "127.0.0.1", port: 0, strictPort: true, open: false, hmr: false },
    });

    try {
      await server.listen();
      const address = server.httpServer.address();
      assert.ok(address && typeof address === "object", "Vite did not bind the isolated loopback server.");
      const url = `http://127.0.0.1:${address.port}/builder/test/overview-lifecycle.html`;
      const browserProcess = spawn(chromium, [
        "--headless=new",
        "--no-sandbox",
        "--disable-gpu",
        "--disable-background-networking",
        "--disable-component-update",
        "--disable-default-apps",
        "--disable-extensions",
        "--disable-sync",
        "--no-first-run",
        "--no-default-browser-check",
        "--window-size=390,844",
        "--virtual-time-budget=20000",
        `--user-data-dir=${profile}`,
        "--dump-dom",
        url,
      ], { windowsHide: true });
      const browser = await new Promise((resolve, reject) => {
          let stdout = "";
          let stderr = "";
          const timeout = setTimeout(() => {
            browserProcess.kill();
            reject(new Error(`Chromium exceeded 90 seconds.\n${stderr}\n${stdout.slice(-8_000)}`));
          }, 90_000);
          browserProcess.stdout.setEncoding("utf8");
          browserProcess.stderr.setEncoding("utf8");
          browserProcess.stdout.on("data", (chunk) => { stdout += chunk; });
          browserProcess.stderr.on("data", (chunk) => { stderr += chunk; });
          browserProcess.once("error", (error) => {
            clearTimeout(timeout);
            reject(error);
          });
          browserProcess.once("close", (code, signal) => {
            clearTimeout(timeout);
            resolve({ code, signal, stdout, stderr });
          });
      });

      assert.equal(browser.code, 0, `Chromium exited unexpectedly (signal: ${browser.signal}).\n${browser.stderr}`);
      assert.match(browser.stdout, /id="test-result" data-status="passed"/, browser.stdout.slice(-8_000));
      assert.doesNotMatch(browser.stdout, /id="test-result" data-status="failed"/, browser.stdout.slice(-8_000));
    } finally {
      await server.close();
      await rm(profile, { recursive: true, force: true });
    }
  });
