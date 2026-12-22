import React, { act } from "react";
import { createRoot, type Root } from "react-dom/client";
import { QueryClient, QueryClientProvider } from "@tanstack/react-query";
import { createMemoryRouter, RouterProvider } from "react-router-dom";
import { ThemeProvider } from "@starlights/ui-framework/theme-provider";
import "../src/index.css";

type TestBuild = {
  characterId: string;
  name: string;
  revision: number;
  acceptedRevision: number;
  buildComplete: boolean;
  sheetReady: boolean;
  status: "pending" | "ready" | "failed";
  failure: string | null;
  content: { rulesetId: string; packId: string; packVersion: string; characterElementId: string };
  selections: unknown[];
  abilities: unknown[];
  equipmentClaims: unknown[];
  ownedItems: unknown[];
  abilityInputOptions: number[];
  abilityGeneration: {
    method: "standard-array" | "physical-dice";
    rolls: unknown[];
    pointsSpent: null;
    pointsRemaining: null;
  };
  stages: unknown[];
  sources: unknown[];
  characterOptionGroups: unknown[];
  retainedAnswers: unknown[];
  completionIssues: unknown[];
  readinessIssues: unknown[];
  sheet: {
    statistics: { id: string; name: string; value: number | null; sources: string[]; issues: unknown[] }[];
    attacks: unknown[];
    entries: unknown[];
    gold: number;
  } | null;
  navigation: {
    lastStageId: string;
    lastStageStatus: string;
    details: { concept: string | null; appearance: null; personality: null; backstory: null };
  };
  armorId: string | null;
  weaponId: null;
};

const characterId = "overview-lifecycle-character";
const directBuildId = "direct-f04-character";
const result = document.getElementById("test-result")!;
const app = document.getElementById("app")!;
const observedErrors: string[] = [];

window.addEventListener("error", (event) => observedErrors.push(event.message));
window.addEventListener("unhandledrejection", (event) => observedErrors.push(String(event.reason)));

const jsonResponse = (data: unknown, status = 200) => new Response(JSON.stringify(data), {
  status,
  headers: { "content-type": "application/json" },
});

function makeBuild(
  id: string,
  { buildComplete = false, revision = 1, name = "Mira", concept = "Original concept", status = "ready" }: {
    buildComplete?: boolean;
    revision?: number;
    name?: string;
    concept?: string;
    status?: "pending" | "ready" | "failed";
  } = {},
): TestBuild {
  return {
    characterId: id,
    name,
    revision,
    acceptedRevision: revision,
    buildComplete,
    sheetReady: status === "ready",
    status,
    failure: status === "failed" ? "Fixture calculation failed." : null,
    content: {
      rulesetId: "DND5E5",
      packId: "srd-reference",
      packVersion: "0.2.0",
      characterElementId: "reference:character",
    },
    selections: [],
    abilities: [],
    equipmentClaims: [],
    ownedItems: [],
    abilityInputOptions: [],
    abilityGeneration: { method: "standard-array", rolls: [], pointsSpent: null, pointsRemaining: null },
    stages: [{
      id: "opaque-concept-stage",
      label: "Concept",
      state: "incomplete",
      reasons: [],
      sections: [{
        id: "opaque-details-section",
        kind: "details",
        decisionIds: [],
        abilityIds: [],
        offerIds: [],
      }],
    }],
    sources: [],
    characterOptionGroups: [],
    retainedAnswers: [],
    completionIssues: [],
    readinessIssues: [],
    sheet: status === "ready" ? {
      statistics: [{ id: "stale-test-stat", name: `SHEET FOR REVISION ${revision}`, value: revision, sources: [], issues: [] }],
      attacks: [],
      entries: [],
      gold: 0,
    } : null,
    navigation: {
      lastStageId: "opaque-concept-stage",
      lastStageStatus: "available",
      details: { concept, appearance: null, personality: null, backstory: null },
    },
    armorId: null,
    weaponId: null,
  };
}

const state = {
  calls: [] as { path: string; method: string }[],
  unexpectedRequests: [] as string[],
  characterReads: [] as string[],
  characterFailures: new Map<string, number>(),
  characterConflicts: new Map<string, { contentType: string; body: unknown }[]>(),
  characterBuildSupport: new Map<string, boolean>(),
  collection: [] as { characterId: string; name: string; rulesetId: string | null; buildSupported: boolean }[],
  builds: new Map<string, TestBuild>([
    [directBuildId, makeBuild(directBuildId)],
    [characterId, makeBuild(characterId)],
  ]),
  buildFailures: new Map<string, number>(),
  buildConflicts: new Map<string, { contentType: string; body: unknown }[]>(),
  edits: [] as { path: string; body: Record<string, unknown> }[],
  heldEdits: [] as { resolve: (response: Response) => void; body: Record<string, unknown> }[],
};

function characterDetails(id: string) {
  return {
    characterId: id,
    name: "Mira",
    rulesetId: "DND5E5",
    content: { packId: "srd-reference", packVersion: "0.2.0", characterElementId: "reference:character" },
    buildSupported: state.characterBuildSupport.get(id) ?? true,
  };
}

const mockFetch: typeof fetch = async (input, init) => {
  const url = new URL(typeof input === "string" ? input : input instanceof Request ? input.url : String(input), location.href);
  const method = (init?.method ?? (input instanceof Request ? input.method : "GET")).toUpperCase();
  state.calls.push({ path: url.pathname, method });

  if (method === "GET" && url.pathname === "/api/identity/antiforgery")
    return jsonResponse({ headerName: "X-CSRF", requestToken: "isolated-test-token" });
  if (url.pathname.includes("/notifications")) return new Response("Not found", { status: 404 });

  if (method === "GET" && url.pathname === "/api/characters")
    return jsonResponse({ characters: state.collection, nextOffset: null });

  const capabilitiesMatch = url.pathname.match(/^\/api\/characters\/([^/]+)\/build\/capabilities$/);
  if (method === "GET" && capabilitiesMatch) {
    const id = decodeURIComponent(capabilitiesMatch[1]);
    const build = state.builds.get(id) ?? makeBuild(id);
    return jsonResponse({ revision: build.revision, content: build.content, capabilities: [] });
  }

  const buildMatch = url.pathname.match(/^\/api\/characters\/([^/]+)\/build$/);
  if (method === "GET" && buildMatch) {
    const id = decodeURIComponent(buildMatch[1]);
    const conflicts = state.buildConflicts.get(id);
    if (conflicts?.length) {
      const conflict = conflicts.shift()!;
      return new Response(JSON.stringify(conflict.body), { status: 409, headers: { "content-type": conflict.contentType } });
    }
    const failures = state.buildFailures.get(id) ?? 0;
    if (failures > 0) {
      state.buildFailures.set(id, failures - 1);
      return jsonResponse({ title: "Temporary refresh failure" }, 500);
    }
    return jsonResponse(state.builds.get(id) ?? makeBuild(id));
  }

  const characterMatch = url.pathname.match(/^\/api\/characters\/([^/]+)$/);
  if (method === "GET" && characterMatch) {
    const id = decodeURIComponent(characterMatch[1]);
    const conflicts = state.characterConflicts.get(id);
    if (conflicts?.length) {
      const conflict = conflicts.shift()!;
      return new Response(JSON.stringify(conflict.body), { status: 409, headers: { "content-type": conflict.contentType } });
    }
    const failures = state.characterFailures.get(id) ?? 0;
    if (failures > 0) {
      state.characterFailures.set(id, failures - 1);
      return jsonResponse({ title: "Temporary Character details failure" }, 500);
    }
    state.characterReads.push(id);
    return jsonResponse({ character: characterDetails(id) });
  }

  if (method === "POST" && /^\/api\/characters\/[^/]+\/[^/]+$/.test(url.pathname)) {
    const body = JSON.parse(String(init?.body ?? (input instanceof Request ? await input.clone().text() : ""))) as Record<string, unknown>;
    state.edits.push({ path: url.pathname, body });
    return new Promise<Response>((resolve) => state.heldEdits.push({ resolve, body }));
  }

  state.unexpectedRequests.push(`${method} ${url.href}`);
  return new Response("Unexpected isolated test request", { status: 404 });
};

globalThis.fetch = mockFetch;

const { characterBuildKey } = await import("../src/features/characters/character-build-api");
const { characterKey } = await import("../src/features/characters/characters-api");
const { characterRoutes } = await import("../src/features/characters/character-routes");

function invariant(value: unknown, message: string): asserts value {
  if (!value) throw new Error(message);
}

function textIncludes(text: string): boolean {
  return document.body.textContent?.includes(text) ?? false;
}

async function waitFor(condition: () => boolean, message: string, timeout = 5_000) {
  const started = Date.now();
  while (!condition()) {
    if (Date.now() - started > timeout) throw new Error(
      `Timed out: ${message}; requests=${JSON.stringify(state.calls)}; browserErrors=${observedErrors.join(" | ")}`,
    );
    await new Promise((resolve) => setTimeout(resolve, 20));
  }
}

async function mount(path: string) {
  const queryClient = new QueryClient({
    defaultOptions: { queries: { retry: false, staleTime: 0, refetchOnWindowFocus: false } },
  });
  const router = createMemoryRouter(characterRoutes, { initialEntries: [path] });
  const root: Root = createRoot(app);
  await act(async () => {
    root.render(<QueryClientProvider client={queryClient}>
      <ThemeProvider defaultTheme="dark" storageKey="starlights-mounted-test">
        <RouterProvider router={router} />
      </ThemeProvider>
    </QueryClientProvider>);
  });
  return {
    queryClient,
    router,
    async unmount() {
      await act(async () => root.unmount());
      router.dispose();
      queryClient.clear();
      app.replaceChildren();
    },
  };
}

function setField(selector: string, value: string) {
  const element = document.querySelector<HTMLInputElement | HTMLTextAreaElement>(selector);
  invariant(element, `Expected input ${selector} to be mounted.`);
  const prototype = element instanceof HTMLTextAreaElement ? HTMLTextAreaElement.prototype : HTMLInputElement.prototype;
  Object.getOwnPropertyDescriptor(prototype, "value")!.set!.call(element, value);
  element.dispatchEvent(new InputEvent("input", { bubbles: true, inputType: "insertText", data: value }));
}

function buttonNamed(name: string) {
  return [...document.querySelectorAll("button")].find((button) => button.textContent?.trim() === name);
}

async function runDefenseStyleScenario() {
  // Mocked response/interaction contract only. The backend tests own the real calculation.
  const id = "authored-defense-ui";
  const fighter = "srd521:character:authored-fighter/class/srd521:class:fighter";
  const style = `${fighter}/fighting-style`;
  const equipment = `${fighter}/equipment`;
  const defense = "srd521:fighting-style:defense";
  const packageA = "srd521:fighter-package:a";
  const armor = `${equipment}/item-0`;
  function snapshot(phase: number): TestBuild {
    const build = makeBuild(id, { revision: phase + 1 });
    build.content = { rulesetId: "DND5E5", packId: "srd-5.2.1-fighter-authored",
      packVersion: "1.2.0", characterElementId: "srd521:character:authored-fighter" };
    build.navigation.lastStageId = "defense-fixture";
    const selection = (selectionId: string, name: string, optionId: string, optionName: string, selected: boolean) => ({
      id: selectionId, name, count: 1, answers: selected ? [optionId] : [], originId: fighter,
      stageId: "defense-fixture", required: true, recordedCount: selected ? 1 : 0,
      remainingCount: selected ? 0 : 1, excessCount: 0, recordedAnswers: [],
      options: [{ id: optionId, name: optionName, description: null, sourceId: "source:srd-5.2.1",
        eligibility: { state: "eligible", reasons: [] }, decisions: [], mechanics: [] }],
    });
    build.selections = [
      selection(style, "Fighting Style", defense, "Defense", phase >= 1),
      selection(equipment, "Fighter equipment", packageA, "Fighter package A", phase >= 2),
    ];
    build.stages = [{ id: "defense-fixture", label: "Class and equipment fixture", state: "incomplete", reasons: [],
      sections: [
        { id: "choices", kind: "selections", decisionIds: [style, equipment], abilityIds: [], offerIds: [] },
        { id: "equipment", kind: "equipment", decisionIds: [], abilityIds: [], offerIds: [] },
      ] }];
    build.equipmentClaims = [{ selectionId: equipment, name: "Fighter equipment", claimed: phase >= 3 }];
    build.ownedItems = phase >= 3 && phase < 6
      ? [{ id: armor, name: "Chain Mail", quantity: 1, canWear: true, canWield: false }] : [];
    build.armorId = phase === 4 || phase === 6 ? armor : null;
    build.sheet!.statistics = [{ id: "armor-class", name: "Armor Class", value: phase === 4 ? 17 : 12,
      sources: phase === 4 ? ["Chain Mail 16", `${style}/${defense}/armor`] : ["unarmored"], issues: [] }];
    if (phase === 6) {
      build.sheetReady = false;
      build.sheet = null;
      build.readinessIssues = [{ code: "calculation.unresolved", message: "Armor Class cannot be calculated.",
        subject: { kind: "statistic", id: "armor-class", originId: null },
        dependencies: [{ kind: "statistic", id: "invalid.input", originId: null }] }];
    }
    return build;
  }
  function armorValue() {
    return [...document.querySelectorAll("dt")].find((dt) => dt.textContent === "Armor Class")
      ?.nextElementSibling?.textContent;
  }
  state.builds.set(id, snapshot(0));
  let mounted = await mount(`/characters/${id}/build`);
  await waitFor(() => Boolean(document.querySelector('[aria-label="Choose Defense for Fighting Style"]')),
    "generic Defense candidate is selectable");
  invariant(armorValue() === "12", "The unarmored fixture did not render AC 12.");
  invariant(document.querySelector<HTMLSelectElement>("#equipped-armor")?.options.length === 1,
    "Unclaimed armor was offered for wearing.");
  async function accept(phase: number, path: string, body: Record<string, unknown>, action: () => void) {
    const count = state.heldEdits.length;
    await act(async () => action());
    await waitFor(() => state.heldEdits.length === count + 1, `Defense fixture ${path} submission`);
    const sent = state.edits.at(-1)!;
    invariant(sent.path === `/api/characters/${id}/${path}`, `Unexpected Defense edit route: ${sent.path}`);
    for (const [key, value] of Object.entries({ expectedRevision: phase, ...body }))
      invariant(JSON.stringify(sent.body[key]) === JSON.stringify(value), `Incorrect Defense request field ${key}`);
    invariant(typeof sent.body.operationId === "string", "The generic edit omitted its operation identity.");
    const next = snapshot(phase);
    state.builds.set(id, next);
    await act(async () => state.heldEdits[count].resolve(jsonResponse(next)));
    await waitFor(() => textIncludes(`Revision ${phase + 1}`) && !textIncludes("Saving changes..."),
      `Defense fixture accepts revision ${phase + 1}`);
  }
  await accept(1, "choices", { selectionId: style, answers: [defense] }, () =>
    document.querySelector<HTMLButtonElement>('[aria-label="Choose Defense for Fighting Style"]')!.click());
  invariant(armorValue() === "12", "Selecting Defense invented an unarmored bonus.");
  await accept(2, "choices", { selectionId: equipment, answers: [packageA] }, () =>
    document.querySelector<HTMLButtonElement>('[aria-label="Choose Fighter package A for Fighter equipment"]')!.click());
  await accept(3, "equipment-claims", { selectionId: equipment }, () => buttonNamed("Claim package")!.click());
  invariant(armorValue() === "12", "Claiming armor silently equipped it.");
  function wear(value: string) {
    const select = document.querySelector<HTMLSelectElement>("#equipped-armor")!;
    select.value = value;
    select.dispatchEvent(new Event("change", { bubbles: true }));
  }
  await accept(4, "equipment", { armorId: armor, weaponId: null }, () => wear(armor));
  invariant(armorValue() === "17" && textIncludes(`${style}/${defense}/armor`),
    "The accepted armored result or its Defense provenance was not displayed.");
  await mounted.unmount();
  mounted = await mount(`/characters/${id}/build`);
  await waitFor(() => armorValue() === "17", "mocked reopen renders the accepted armored snapshot");
  await accept(5, "equipment", { armorId: null, weaponId: null }, () => wear(""));
  invariant(armorValue() === "12" && !textIncludes(`${style}/${defense}/armor`),
    "Removing armor retained the Defense bonus.");
  state.builds.set(id, snapshot(6));
  await act(async () => { await mounted.queryClient.refetchQueries({ queryKey: characterBuildKey(id), exact: true }); });
  await waitFor(() => textIncludes("Armor Class cannot be calculated."), "stale armor readiness issue is visible");
  invariant(armorValue() === undefined && !textIncludes("Chain Mail 16"),
    "The UI presented fabricated or stale Armor Class after an unresolved response.");
  await mounted.unmount();
}

async function runPhysicalDiceScenario() {
  const id = "physical-dice-base-score";
  const build = makeBuild(id);
  build.abilityGeneration = { method: "physical-dice", rolls: [], pointsSpent: null, pointsRemaining: null };
  build.abilityInputOptions = Array.from({ length: 16 }, (_, index) => index + 3);
  build.abilities = ["Strength", "Dexterity"].map((name) => ({
    id: name.toLowerCase(), name, input: null, baseScore: 0, score: 0, modifier: -5,
    ordinaryScore: 0, maximum: 20, isFallback: true, issue: "Required ability assignment is missing.",
    sources: [], issues: [],
  }));
  build.navigation.lastStageId = "abilities-fixture";
  build.stages = [{ id: "abilities-fixture", label: "Abilities", state: "incomplete", reasons: [],
    sections: [{ id: "abilities", kind: "abilities", decisionIds: [],
      abilityIds: ["strength", "dexterity"], offerIds: [] }] }];
  state.builds.set(id, build);
  const heldCount = state.heldEdits.length;
  const mounted = await mount(`/characters/${id}/build`);
  await waitFor(() => Boolean(document.querySelector("#ability-strength")), "physical dice editor mounts");
  invariant(textIncludes("Saved input: missing; Base score: 0"), "Unassigned base score was not displayed separately.");
  invariant(document.querySelector<HTMLInputElement>("#ability-dexterity")?.value === "",
    "A fallback was inserted into an unassigned input.");
  await act(async () => setField("#ability-strength", "12"));
  await waitFor(() => state.heldEdits.length === heldCount + 1, "physical dice assignment is sent");
  const sent = state.edits.at(-1)!;
  invariant(sent.path === `/api/characters/${id}/ability-scores`, "Unexpected physical dice edit route.");
  invariant(JSON.stringify(sent.body.inputs) === JSON.stringify({ strength: 12 }),
    "The draft submitted fallback values as recorded assignments.");
  state.heldEdits[heldCount].resolve(jsonResponse(build));
  await mounted.unmount();
}

function conflictProblem(kind: "recognized" | "unknown") {
  return kind === "recognized" ? {
    code: "character.content-unavailable",
    type: "urn:starlights:character:content-unavailable",
    title: "Pinned content unavailable",
    status: 409,
    detail: "The pinned content cannot be checked.",
  } : {
    code: "character.future-conflict",
    type: "urn:starlights:character:future-conflict",
    title: "Conflict",
    status: 409,
    detail: "The conflict kind is not recognized.",
  };
}

async function runReadConflictScenario(
  source: "owner-details" | "build-query",
  kind: "recognized" | "unknown",
  becomesUnsupported = false,
) {
  const id = `read-conflict-${source}-${kind}`;
  state.builds.set(id, makeBuild(id));
  const conflict = { contentType: "application/problem+json", body: conflictProblem(kind) };

  const editCount = state.edits.length;
  const heldCount = state.heldEdits.length;
  const mounted = await mount(`/characters/${id}`);
  await waitFor(() => Boolean(document.querySelector("#edit-character-name")), `${source} ${kind}: mounted overview`);
  await act(async () => setField("#edit-character-name", `Active ${source} ${kind}`));
  await waitFor(() => state.heldEdits.length === heldCount + 1, `${source} ${kind}: active request sent`);
  await act(async () => setField("#character-detail-concept", `Queued ${source} ${kind}`));
  await new Promise((resolve) => setTimeout(resolve, 600));
  invariant(state.edits.length === editCount + 1, `${source} ${kind}: queued edit sent before read conflict.`);
  if (source === "owner-details") state.characterConflicts.set(id, [conflict]);
  else state.buildConflicts.set(id, [conflict]);

  const queryKey = source === "owner-details" ? characterKey(id) : characterBuildKey(id);
  await act(async () => { await mounted.queryClient.refetchQueries({ queryKey, exact: true }); });
  await waitFor(() => textIncludes("Queued edits paused"), `${source} ${kind}: read conflict pauses writes`);
  invariant(document.querySelector<HTMLInputElement>("#edit-character-name")?.value === `Active ${source} ${kind}`,
    `${source} ${kind}: active input was lost.`);
  invariant(textIncludes(`Queued ${source} ${kind}`), `${source} ${kind}: queued input was lost.`);
  invariant(textIncludes("Guided Character build"), `${source} ${kind}: conflict unmounted the editor.`);
  invariant(!textIncludes("SHEET FOR REVISION 1"), `${source} ${kind}: stale sheet remained visible.`);
  invariant(!textIncludes("Reload latest and reapply my input"),
    `${source} ${kind}: the UI offered reapplication before safe recovery.`);

  state.heldEdits[heldCount].resolve(jsonResponse(makeBuild(id, {
    revision: 2, name: `Active ${source} ${kind}`,
  })));
  await waitFor(() => textIncludes("Queued edits paused") && !textIncludes("Saving changes..."),
    `${source} ${kind}: active result settles while queue is paused`);
  await new Promise((resolve) => setTimeout(resolve, 650));
  invariant(state.edits.length === editCount + 1,
    `${source} ${kind}: queued operation started automatically after active completion.`);
  invariant((document.querySelector<HTMLTextAreaElement>("#character-detail-concept")?.value) === `Queued ${source} ${kind}`,
    `${source} ${kind}: queued draft was lost after active completion.`);

  const checkButton = buttonNamed("Check saved state");
  invariant(checkButton, `${source} ${kind}: explicit safe read action is missing.`);
  if (becomesUnsupported) state.characterBuildSupport.set(id, false);
  await act(async () => {
    checkButton.click();
    await new Promise((resolve) => setTimeout(resolve, 80));
  });
  if (becomesUnsupported) {
    await waitFor(() => textIncludes("Queued edits paused") && !buttonNamed("Resume queued edits"),
      `${source} ${kind}: unsupported owner read does not open the queue`);
    await new Promise((resolve) => setTimeout(resolve, 650));
    invariant(state.edits.length === editCount + 1,
      `${source} ${kind}: unsupported recovery sent the queued operation.`);
    invariant(document.querySelector<HTMLTextAreaElement>("#character-detail-concept")?.value === `Queued ${source} ${kind}`,
      `${source} ${kind}: unsupported recovery discarded queued intent.`);
    const discardButton = buttonNamed("Discard my unsaved input");
    invariant(discardButton && !discardButton.disabled, `${source} ${kind}: safe explicit discard is unavailable.`);
    await act(async () => discardButton.click());
    await waitFor(() => textIncludes("Character overview") && !textIncludes("Guided Character build"),
      `${source} ${kind}: overview transitions only after explicit discard`);
    invariant(state.edits.length === editCount + 1, `${source} ${kind}: discard caused an edit submission.`);
    await mounted.unmount();
    return;
  }
  await waitFor(() => textIncludes("Saved state checked / queued edits paused"),
    `${source} ${kind}: explicit read successfully recovers the gate`);
  await new Promise((resolve) => setTimeout(resolve, 650));
  invariant(state.edits.length === editCount + 1,
    `${source} ${kind}: successful read automatically reapplied or sent queued intent.`);

  const resumeButton = buttonNamed("Resume queued edits");
  invariant(resumeButton, `${source} ${kind}: explicit queue continuation is missing.`);
  await act(async () => resumeButton.click());
  await waitFor(() => state.heldEdits.length === heldCount + 2,
    `${source} ${kind}: explicit resume sends the retained queued edit`);
  invariant(state.edits.length === editCount + 2, `${source} ${kind}: resuming sent an unexpected number of edits.`);
  invariant(state.edits[editCount + 1].body.expectedRevision === 2,
    `${source} ${kind}: resumed queued edit was not based on the active operation's accepted revision.`);
  invariant(state.edits[editCount + 1].body.operationId !== state.edits[editCount].body.operationId,
    `${source} ${kind}: a distinct queued edit reused the active operation ID.`);
  state.heldEdits[heldCount + 1].resolve(jsonResponse(makeBuild(id, {
    revision: 3, name: `Active ${source} ${kind}`, concept: `Queued ${source} ${kind}`,
  })));
  await waitFor(() => !textIncludes("Queued edits paused"), `${source} ${kind}: resumed edit completes`);
  await mounted.unmount();
}

async function runChecks() {
  state.collection = [
    { characterId: "collection-complete", name: "Completed", rulesetId: "DND5E5", buildSupported: true },
    { characterId: "collection-incomplete", name: "In progress", rulesetId: "DND5E5", buildSupported: true },
    { characterId: "collection-failed", name: "Unavailable", rulesetId: "DND5E5", buildSupported: true },
    { characterId: "collection-legacy", name: "Legacy", rulesetId: null, buildSupported: false },
  ];
  state.builds.set("collection-complete", makeBuild("collection-complete", { buildComplete: true }));
  state.builds.set("collection-incomplete", makeBuild("collection-incomplete"));
  state.buildFailures.set("collection-failed", 1);
  const collection = await mount("/characters");
  const card = (name: string) => [...document.querySelectorAll<HTMLElement>('[data-slot="card"]')]
    .find((item) => item.querySelector("a")?.textContent === name);
  await waitFor(() => card("Completed")?.textContent?.includes("Build complete") === true
    && card("In progress")?.textContent?.includes("Build incomplete") === true
    && card("Unavailable")?.textContent?.includes("Build status unavailable") === true,
  "collection displays authoritative completion and read failures");
  invariant(card("Legacy")?.textContent?.includes("Legacy build"), "Legacy collection status changed.");
  state.builds.set("collection-complete", makeBuild("collection-complete", { buildComplete: false, revision: 2 }));
  const refreshCollection = buttonNamed("Refresh collection");
  invariant(refreshCollection, "The collection refresh action is missing.");
  await act(async () => refreshCollection.click());
  await waitFor(() => card("Completed")?.textContent?.includes("Build incomplete") === true,
    "collection refresh updates build status");
  state.buildFailures.set("collection-complete", 1);
  await act(async () => refreshCollection.click());
  await waitFor(() => card("Completed")?.textContent?.includes("Build status unavailable") === true,
    "collection hides stale status when refresh fails");
  invariant(!card("Completed")?.textContent?.includes("Build incomplete"), "A stale collection status remained visible.");
  await collection.unmount();

  // The legacy route is deliberately binding- and API-independent, including
  // when a legacy or initialized TEST/0.1.0 detail read would be unavailable.
  for (const id of ["legacy-without-binding", "initialized-test-0.1.0"]) {
    const before = state.characterReads.length;
    const mounted = await mount(`/characters/${id}/builder`);
    await waitFor(() => textIncludes(`ID: ${id}`), `legacy route renders ${id}`);
    invariant(textIncludes("This is the selection picker page placeholder."), "The original legacy page was replaced.");
    invariant(state.characterReads.length === before, "The legacy route unexpectedly required a Character API read.");
    await mounted.unmount();
  }

  // F04 editing remains directly addressable on its dedicated route, without a
  // Character details request or changing the old /builder URL.
  const directBuildReads = state.calls.filter((call) => call.path === `/api/characters/${directBuildId}/build`).length;
  const directDetailsReads = state.characterReads.length;
  const direct = await mount(`/characters/${directBuildId}/build`);
  await waitFor(() => textIncludes("Guided Character build"), "direct F04 route opens its editor");
  const buildLayout = document.querySelector<HTMLElement>("main div.grid.items-start.gap-6");
  invariant(buildLayout && window.innerWidth < 1024, "The narrow viewport or build layout is missing.");
  invariant(getComputedStyle(buildLayout).display === "grid", "Responsive build layout CSS was not applied.");
  invariant(getComputedStyle(buildLayout).gridTemplateColumns.split(" ").length === 1,
    "The build editor did not collapse to one column at a narrow viewport.");
  const detailsPanel = buildLayout.querySelector("aside");
  invariant(detailsPanel && getComputedStyle(detailsPanel).position !== "sticky",
    "The details panel should remain in document flow on a narrow viewport.");
  invariant(state.calls.filter((call) => call.path === `/api/characters/${directBuildId}/build`).length === directBuildReads + 1,
    "The direct F04 route did not read its build.");
  invariant(state.characterReads.length === directDetailsReads, "The direct F04 route added a required details read.");
  await direct.unmount();

  for (const source of ["owner-details", "build-query"] as const)
    for (const kind of ["recognized", "unknown"] as const)
      await runReadConflictScenario(source, kind);
  await runReadConflictScenario("owner-details", "recognized", true);
  state.edits.length = 0;
  state.heldEdits.length = 0;

  // Exercise the real /characters/:id overview and its mounted reliable editor.
  const mounted = await mount(`/characters/${characterId}`);
  await waitFor(() => Boolean(document.querySelector("#edit-character-name")), "incomplete overview mounts the editor");
  invariant(textIncludes("SHEET FOR REVISION 1"), "The current saved sheet was not initially rendered.");

  await act(async () => setField("#edit-character-name", "Local name draft"));
  await waitFor(() => state.heldEdits.length === 1, "first edit becomes active");
  await act(async () => setField("#character-detail-concept", "Queued concept draft"));
  await new Promise((resolve) => setTimeout(resolve, 600));
  invariant(state.edits.length === 1, "A queued edit was sent while the first operation was still active.");
  invariant((document.querySelector<HTMLInputElement>("#edit-character-name")?.value) === "Local name draft",
    "The active name draft was lost.");
  invariant((document.querySelector<HTMLTextAreaElement>("#character-detail-concept")?.value) === "Queued concept draft",
    "The queued details draft was lost.");

  // The actual owner-details query can fail while this overview owns both an
  // active mutation and queued input. Cached details must not unmount the
  // reducer or permit the old sheet to appear current.
  state.characterFailures.set(characterId, 1);
  await act(async () => {
    await mounted.queryClient.refetchQueries({ queryKey: characterKey(characterId), exact: true });
  });
  await waitFor(() => textIncludes("Character details could not be refreshed"), "owner-details refresh failure is reported");
  invariant(textIncludes("Guided Character build"), "Owner-details failure unmounted the editor.");
  invariant(textIncludes("Previous calculation hidden"), "Owner-details failure did not hide the saved sheet.");
  invariant(!textIncludes("SHEET FOR REVISION 1"), "Owner-details failure left a stale sheet visible.");
  invariant((document.querySelector<HTMLInputElement>("#edit-character-name")?.value) === "Local name draft",
    "Owner-details failure lost the active edit.");
  invariant((document.querySelector<HTMLTextAreaElement>("#character-detail-concept")?.value) === "Queued concept draft",
    "Owner-details failure lost the queued edit.");
  invariant(state.edits.length === 1, "Owner-details failure caused an unintended resubmission.");

  await act(async () => {
    await mounted.queryClient.refetchQueries({ queryKey: characterKey(characterId), exact: true });
  });
  await waitFor(() => !textIncludes("Character details could not be refreshed"), "owner-details refresh recovers");
  invariant(textIncludes("Guided Character build"), "Owner-details recovery replaced the mounted editor.");
  invariant(textIncludes("SHEET FOR REVISION 1"), "A verified build sheet did not return after owner-details recovery.");
  invariant(state.edits.length === 1, "Owner-details recovery resubmitted the active operation.");

  state.buildFailures.set(characterId, 1);
  await act(async () => {
    await mounted.queryClient.refetchQueries({ queryKey: characterBuildKey(characterId), exact: true });
  });
  await waitFor(() => textIncludes("Previous calculation hidden"), "failed background refresh hides the old sheet");
  invariant(!textIncludes("SHEET FOR REVISION 1"), "A stale sheet remained visible after the failed refresh.");
  invariant((document.querySelector<HTMLInputElement>("#edit-character-name")?.value) === "Local name draft",
    "The mounted overview discarded the active draft on background failure.");
  invariant((document.querySelector<HTMLTextAreaElement>("#character-detail-concept")?.value) === "Queued concept draft",
    "The mounted overview discarded the queued draft on background failure.");

  // An explicit refresh failure must also preserve the editor and cannot retry
  // or resubmit the active mutation.
  state.buildFailures.set(characterId, 1);
  const refreshButton = buttonNamed("Try again");
  invariant(refreshButton, "The explicit saved-state refresh action is missing.");
  await act(async () => {
    refreshButton.click();
    await new Promise((resolve) => setTimeout(resolve, 40));
  });
  await waitFor(() => textIncludes("Your input is still here."), "explicit refresh failure is reported");
  invariant(state.edits.length === 1, "An explicit read refresh resubmitted the active operation.");
  invariant(textIncludes("Previous calculation hidden"), "The prior sheet reappeared after explicit refresh failure.");

  // A cross-tab complete snapshot updates the mounted editor but cannot
  // replace it while either active or queued intent remains.
  state.builds.set(characterId, makeBuild(characterId, {
    buildComplete: true, revision: 2, name: "Remote completion",
  }));
  await act(async () => {
    await mounted.queryClient.refetchQueries({ queryKey: characterBuildKey(characterId), exact: true });
  });
  await waitFor(() => textIncludes("The latest saved build is complete"), "cross-tab completion is shown inside the editor");
  invariant(textIncludes("Guided Character build"), "The overview unmounted the editor during cross-tab completion.");
  invariant(!textIncludes("Completed Character"), "The overview transitioned before drafts resolved.");
  invariant(state.edits.length === 1, "Cross-tab completion unintentionally resubmitted an edit.");
  invariant((document.querySelector<HTMLInputElement>("#edit-character-name")?.value) === "Local name draft",
    "The active draft was lost on cross-tab completion.");
  invariant((document.querySelector<HTMLTextAreaElement>("#character-detail-concept")?.value) === "Queued concept draft",
    "The queued draft was lost on cross-tab completion.");

  state.heldEdits[0].resolve(jsonResponse(makeBuild(characterId, {
    buildComplete: true, revision: 3, name: "Local name draft",
  })));
  await waitFor(() => state.heldEdits.length === 2, "the queued edit is submitted once after the active operation resolves");
  invariant(state.edits[0].body.operationId !== state.edits[1].body.operationId,
    "Separate active and queued edits reused an operation ID.");
  invariant(state.edits[0].body.operationId === state.heldEdits[0].body.operationId,
    "The active operation identity changed.");

  state.heldEdits[1].resolve(jsonResponse(makeBuild(characterId, {
    buildComplete: true, revision: 4, name: "Local name draft", concept: "Queued concept draft", status: "pending",
  })));
  await waitFor(() => textIncludes("Completed Character"), "overview transitions after all drafts resolve");
  invariant(textIncludes("Saved revision 4") && textIncludes("Sheet not ready"),
    "The completed overview did not retain the accepted pending-calculation status.");
  invariant(!textIncludes("SHEET FOR REVISION 4"), "A sheet absent from the accepted status remained visible.");
  invariant(state.edits.length === 2, "An edit was resubmitted during the safe completion transition.");

  // A later GET at the same edit revision can carry newer calculation status.
  // Once unmounted, the editor's last snapshot must not mask that authority.
  state.builds.set(characterId, makeBuild(characterId, {
    buildComplete: true, revision: 4, name: "Local name draft", concept: "Queued concept draft",
  }));
  await act(async () => {
    await mounted.queryClient.refetchQueries({ queryKey: characterBuildKey(characterId), exact: true });
  });
  await waitFor(() => textIncludes("Calculation for saved revision 4"), "same-revision calculation status refresh is applied");
  invariant(textIncludes("SHEET FOR REVISION 4"), "The same-revision authoritative sheet was not rendered.");

  // The completed overview must follow later authoritative GETs even though
  // the editor's last published state is now unmounted and remains cached.
  state.builds.set(characterId, makeBuild(characterId, {
    buildComplete: true, revision: 5, name: "Newer completed snapshot",
  }));
  await act(async () => {
    await mounted.queryClient.refetchQueries({ queryKey: characterBuildKey(characterId), exact: true });
  });
  await waitFor(() => textIncludes("Calculation for saved revision 5"), "newer completed refetch replaces the old overview");
  invariant(textIncludes("SHEET FOR REVISION 5"), "The newer completed sheet was not rendered.");
  invariant(!textIncludes("SHEET FOR REVISION 4"), "The prior completed sheet remained current after a newer GET.");

  state.builds.set(characterId, makeBuild(characterId, {
    buildComplete: false, revision: 6, name: "Newer incomplete snapshot",
  }));
  await act(async () => {
    await mounted.queryClient.refetchQueries({ queryKey: characterBuildKey(characterId), exact: true });
  });
  await waitFor(() => textIncludes("Guided Character build") && textIncludes("Revision 6"),
    "newer incomplete refetch reopens the editor");
  invariant(!textIncludes("Completed Character"), "A prior complete overview remained after a newer incomplete GET.");
  invariant(textIncludes("SHEET FOR REVISION 6"), "The editor did not show only the newer incomplete revision's sheet.");
  invariant(!textIncludes("SHEET FOR REVISION 4"), "The prior completed sheet remained current after an incomplete GET.");

  await mounted.unmount();
  await runDefenseStyleScenario();
  await runPhysicalDiceScenario();
  const failures = observedErrors.filter((error) => !error.toLowerCase().includes("failed to start the connection"));
  invariant(failures.length === 0, `Unexpected browser errors: ${failures.join(" | ")}`);
  invariant(state.unexpectedRequests.length === 0,
    `Unexpected frontend requests escaped the isolated API fixture: ${state.unexpectedRequests.join(" | ")}`);
}

void runChecks().then(() => {
  result.dataset.status = "passed";
  result.textContent = "PASS: routes, read conflicts, reliable edits, cross-tab completion, and mocked generic Defense selection/claim/wear/remove/unresolved results.";
}, (error: unknown) => {
  result.dataset.status = "failed";
  result.textContent = error instanceof Error ? error.stack ?? error.message : String(error);
});
