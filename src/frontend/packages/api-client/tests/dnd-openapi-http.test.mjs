import assert from "node:assert/strict";
import { randomUUID } from "node:crypto";
import test from "node:test";
import Ajv2020 from "ajv/dist/2020.js";
import addFormats from "ajv-formats";

// Run against an exclusively owned CharacterBrowserFixtureTests Kestrel instance.
// The fixture creates the supplied local-only account and isolates its SQLite stores.
test("real populated DND envelopes conform to their complete emitted schema", async () => {
  const { STARLIGHTS_SCHEMA_TEST_URL: base, STARLIGHTS_SCHEMA_TEST_USERNAME: username,
    STARLIGHTS_SCHEMA_TEST_PASSWORD: password } = process.env;
  assert.ok(base && username && password, "An isolated fixture URL and its account are required");
  const cookies = new Map();
  async function request(path, init = {}) {
    const headers = new Headers(init.headers);
    if (cookies.size) headers.set("Cookie", [...cookies].map(([key, value]) => `${key}=${value}`).join("; "));
    const response = await fetch(new URL(path, base), { ...init, headers });
    for (const value of response.headers.getSetCookie()) {
      const pair = value.split(";", 1)[0];
      const separator = pair.indexOf("=");
      cookies.set(pair.slice(0, separator), pair.slice(separator + 1));
    }
    return response;
  }
  async function get(path) {
    const response = await request(path);
    assert.equal(response.status, 200, path);
    return response.json();
  }
  async function post(path, body, expected = 200) {
    const token = await get("/api/identity/antiforgery");
    const response = await request(path, {
      method: "POST",
      headers: { "Content-Type": "application/json", [token.headerName]: token.requestToken },
      body: JSON.stringify(body),
    });
    assert.equal(response.status, expected, `${path}: ${await response.clone().text()}`);
    return expected === 204 ? null : response.json();
  }

  const document = await get("/openapi/v1.json");
  const schemas = document.components.schemas;
  assert.equal(schemas.DndAdvancementResponse.properties.entries.items.$ref,
    "#/components/schemas/DndAdvancementEntry");
  assert.equal(schemas.DndPartialResults.properties.entries.items.$ref,
    "#/components/schemas/DndReminderEntry");
  const ajv = new Ajv2020({ allErrors: true, strict: false });
  addFormats(ajv);
  const validate = ajv.compile({
    $schema: "https://json-schema.org/draft/2020-12/schema",
    components: document.components,
    $ref: "#/components/schemas/DndF05BuildResponse",
  });
  function valid(envelope) {
    assert.equal(validate(envelope), true, JSON.stringify(validate.errors));
    assert.ok(envelope.advancement.entries.length > 0);
    assert.ok(envelope.partialResults.entries.length > 0);
    assert.ok(envelope.partialResults.statistics.some(item => item.semanticRole === null));
  }

  await post("/api/identity/sign-in", { username, password }, 204);
  const pin = { packId: "srd-5.2.1-f05", packVersion: "1.3.0", characterElementId: "srd521:character:default" };
  const { id } = await post("/api/characters", { rulesetId: "DND5E5", ...pin, name: "Schema fixture" }, 201);
  const prefix = `/api/characters/${id}`;
  await post(`${prefix}/ability-generation`, {
    expectedRevision: 0, operationId: randomUUID(), method: "physical-dice", confirmReplacement: true,
  });
  await post(`${prefix}/ability-scores`, {
    expectedRevision: 1, operationId: randomUUID(), inputs: { constitution: 14 },
  });
  await post(`${prefix}/choices`, {
    expectedRevision: 2, operationId: randomUUID(), selectionId: "srd521:character:default/class",
    answers: ["srd521:class:fighter"],
  });
  const initial = await get(`${prefix}/advancement/build`);
  valid(initial);
  assert.equal(initial.partialResults.calculationRevision, initial.build.revision);
  const collidedComponents = structuredClone(document.components);
  collidedComponents.schemas.DndPartialResults.properties.entries.items.$ref =
    "#/components/schemas/DndAdvancementEntry";
  const collided = ajv.compile({
    $schema: "https://json-schema.org/draft/2020-12/schema",
    components: collidedComponents,
    $ref: "#/components/schemas/DndF05BuildResponse",
  });
  assert.equal(collided(initial), false, "The original Entry collision must reject the real response");
  const entryId = initial.advancement.entries[0].entryId;
  const level = await post(`${prefix}/advancement`, {
    expectedRevision: 3, expectedContent: pin, operationId: randomUUID(), entryId, targetClassLevel: 4,
    newGains: [2, 3, 4].map(classLevel => ({ classLevel, method: "fixed" })),
  });
  valid(level);
  const featId = "srd521:general-feat:ability-score-improvement";
  const candidates = level.build.selections.filter(selection =>
    selection.options.some(option => option.id === featId));
  assert.equal(candidates.length, 1);
  const selectionId = candidates[0].id;
  await post(`${prefix}/choices`, {
    expectedRevision: 4, operationId: randomUUID(), selectionId, answers: [featId],
  });
  const missing = await get(`${prefix}/advancement/build`);
  valid(missing);
  assert.equal(missing.numericDecisions[0].state, "missing");
  assert.equal(missing.numericDecisions[0].intent, null);
  const saved = await post(`${prefix}/advancement/ability-increases`, {
    expectedRevision: 5, expectedContent: pin, operationId: randomUUID(), selectionId, featId,
    childDecisionId: "ability-increase", increases: [{ abilityId: "srd521:ability:constitution", amount: 2 }],
  });
  valid(saved);
  assert.equal(saved.numericDecisions[0].state, "valid");
  assert.equal(saved.numericDecisions[0].intent.increases[0].amount, 2);

  const wrongReminder = structuredClone(saved);
  delete wrongReminder.partialResults.entries[0].name;
  assert.equal(validate(wrongReminder), false, "A malformed reminder must fail the full envelope schema");
  const wrongAdvancement = structuredClone(saved);
  delete wrongAdvancement.advancement.entries[0].classLevel;
  assert.equal(validate(wrongAdvancement), false, "A malformed class entry must fail the full envelope schema");
  const wrongNumeric = structuredClone(saved);
  wrongNumeric.numericDecisions[0].maximum = "20";
  assert.equal(validate(wrongNumeric), false, "A quoted numeric result must fail the full envelope schema");

  const high = await post(`${prefix}/advancement`, {
    expectedRevision: 6, expectedContent: pin, operationId: randomUUID(), entryId, targetClassLevel: 19,
    newGains: Array.from({ length: 15 }, (_, index) => ({ classLevel: index + 5, method: "fixed" })),
  });
  valid(high);
  const truesight = "srd521:epic-boon:truesight";
  const opportunity = high.build.selections.find(selection =>
    selection.options.some(option => option.id === truesight && option.eligibility.state === "eligible"));
  assert.ok(opportunity);
  await post(`${prefix}/choices`, {
    expectedRevision: 7, operationId: randomUUID(), selectionId: opportunity.id, answers: [truesight],
  });
  const sensed = await get(`${prefix}/advancement/build`);
  valid(sensed);
  assert.equal(sensed.partialResults.featSenses.length, 1);
  assert.equal(sensed.partialResults.featSenses[0].rangeFeet, 60);
  assert.equal(sensed.partialResults.featSenses[0].kind, "truesight");
  assert.equal(sensed.partialResults.featSenses[0].sources.length, 1);
  const wrongSense = structuredClone(sensed);
  wrongSense.partialResults.featSenses[0].rangeFeet = "60";
  assert.equal(validate(wrongSense), false, "Quoted sense range must fail strict schema");
  const wrongKind = structuredClone(sensed);
  wrongKind.partialResults.featSenses[0].kind = "darkvision";
  assert.equal(validate(wrongKind), false, "Unknown sense kind must fail schema");
});
