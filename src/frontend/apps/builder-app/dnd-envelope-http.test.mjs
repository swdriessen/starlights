import assert from "node:assert/strict";
import { randomUUID } from "node:crypto";
import { test } from "node:test";
import { validateDndEnvelope } from "./src/features/characters/dnd-envelope.ts";

test("validates real one-read envelopes and rejects conflicting mutations", async () => {
  const { STARLIGHTS_SCHEMA_TEST_URL: base, STARLIGHTS_SCHEMA_TEST_USERNAME: username,
    STARLIGHTS_SCHEMA_TEST_PASSWORD: password } = process.env;
  assert.ok(base && username && password, "An owned fixture and account are required");
  const cookies = new Map();
  async function request(path, init = {}) {
    const headers = new Headers(init.headers);
    if (cookies.size) headers.set("Cookie", [...cookies].map(([key, value]) => `${key}=${value}`).join("; "));
    const response = await fetch(new URL(path, base), { ...init, headers });
    for (const value of response.headers.getSetCookie()) {
      const pair = value.split(";", 1)[0], separator = pair.indexOf("=");
      cookies.set(pair.slice(0, separator), pair.slice(separator + 1));
    }
    return response;
  }
  async function get(path) {
    const response = await request(path);
    assert.equal(response.status, 200, path);
    return response.json();
  }
  async function post(path, body, status = 200) {
    const token = await get("/api/identity/antiforgery");
    const response = await request(path, {
      method: "POST", headers: { "Content-Type": "application/json", [token.headerName]: token.requestToken },
      body: JSON.stringify(body),
    });
    assert.equal(response.status, status, `${path}: ${await response.clone().text()}`);
    return status === 204 ? null : response.json();
  }
  const invalid = (source, mutation) => {
    const altered = structuredClone(source);
    mutation(altered);
    assert.throws(() => validateDndEnvelope(altered));
  };
  await post("/api/identity/sign-in", { username, password }, 204);
  const pin = { packId: "srd-5.2.1-f05", packVersion: "1.3.0", characterElementId: "srd521:character:default" };
  const { id } = await post("/api/characters", { rulesetId: "DND5E5", ...pin, name: "Validator fixture" }, 201);
  const path = `/api/characters/${id}`;
  const empty = await get(`${path}/advancement/build`);
  validateDndEnvelope(empty);
  invalid(empty, (value) => { value.partialResults.calculationRevision++; });
  invalid(empty, (value) => { delete value.partialResults.featSenses; });
  invalid(empty, (value) => { value.partialResults.featSenses = null; });
  invalid(empty, (value) => { value.advancement.extra = true; });
  invalid(empty, (value) => { value.build.status = "unexpected"; });
  invalid(empty, (value) => { value.choiceAnnotations.selections[0].optionSupports.pop(); });
  const pending = structuredClone(empty);
  pending.build.status = pending.partialResults.calculationStatus = "pending";
  pending.build.sheet = null; pending.build.sheetReady = false;
  for (const field of ["statistics", "entries", "weaponAttacks", "handIntents", "wieldOffers", "featSenses"])
    pending.partialResults[field] = null;
  validateDndEnvelope(pending);
  invalid(pending, (value) => { value.partialResults.featSenses = []; });
  await post(`${path}/ability-generation`, { expectedRevision: 0, operationId: randomUUID(),
    method: "physical-dice", confirmReplacement: true });
  await post(`${path}/ability-scores`, { expectedRevision: 1, operationId: randomUUID(), inputs: { constitution: 14 } });
  await post(`${path}/choices`, { expectedRevision: 2, operationId: randomUUID(),
    selectionId: "srd521:character:default/class", answers: ["srd521:class:fighter"] });
  const fighter = await get(`${path}/advancement/build`);
  validateDndEnvelope(fighter);
  const style = fighter.build.selections.find((selection) =>
    selection.options.some((option) => option.id === "srd521:fighting-style:two-weapon-fighting"));
  assert.ok(style, "Fighter must expose its initial Fighting Style selection");
  const styleSupport = fighter.choiceAnnotations.selections.find((selection) => selection.selectionId === style.id);
  const twoWeapon = styleSupport.optionSupports.find((option) =>
    option.optionId === "srd521:fighting-style:two-weapon-fighting").implementationSupport;
  assert.equal(twoWeapon.state, "unsupported");
  assert.ok(twoWeapon.reasons.some((reason) => reason.message.includes("Light-weapon extra-damage")));
  assert.equal(styleSupport.optionSupports.find((option) =>
    option.optionId === "srd521:fighting-style:defense").implementationSupport.state, "supported");
  await post(`${path}/choices`, { expectedRevision: fighter.build.revision, operationId: randomUUID(),
    selectionId: style.id, answers: ["srd521:fighting-style:two-weapon-fighting"] }, 409);
  const afterRejectedStyle = await get(`${path}/advancement/build`);
  validateDndEnvelope(afterRejectedStyle);
  assert.equal(afterRejectedStyle.build.revision, fighter.build.revision);
  assert.deepEqual(afterRejectedStyle.build.retainedAnswers, fighter.build.retainedAnswers);
  invalid(fighter, (value) => { value.choiceAnnotations.selections.pop(); });
  invalid(fighter, (value) => { value.advancement.gains[0].acceptedBase = null; });

  let state = fighter.build;
  for (const [suffix, answer] of [["/species", "srd521:species:human"], ["/size", "srd521:size:medium"]]) {
    const selection = state.selections.find((item) => item.id.endsWith(suffix));
    assert.ok(selection);
    state = await post(`${path}/choices`, { expectedRevision: state.revision, operationId: randomUUID(),
      selectionId: selection.id, answers: [answer] });
  }
  const equipment = state.selections.find((item) => item.id === "srd521:character:default/class/srd521:class:fighter/equipment");
  assert.ok(equipment);
  const packageOption = equipment.options.find((item) => item.id.endsWith(":a"));
  assert.ok(packageOption);
  state = await post(`${path}/choices`, { expectedRevision: state.revision, operationId: randomUUID(),
    selectionId: equipment.id, answers: [packageOption.id] });
  state = await post(`${path}/equipment-claims`, { expectedRevision: state.revision, operationId: randomUUID(),
    selectionId: equipment.id });
  const sword = state.ownedItems.find((item) => item.name === "Greatsword");
  assert.ok(sword);
  const wielded = await post(`${path}/advancement/wield`, { expectedRevision: state.revision, expectedContent: pin,
    operationId: randomUUID(), weaponOwnedItemId: sword.id, handIds: ["left", "right"] });
  validateDndEnvelope(wielded);
  assert.equal(wielded.partialResults.weaponAttacks[0].mastery.state, "absent");
  invalid(wielded, (value) => { value.partialResults.weaponAttacks[0].mastery.effect = "graze"; });

  const masterySelection = wielded.build.selections.find((item) =>
    item.options.some((option) => option.id === "srd521:mastery:greatsword"));
  assert.ok(masterySelection);
  state = await post(`${path}/choices`, { expectedRevision: wielded.build.revision, operationId: randomUUID(),
    selectionId: masterySelection.id, answers: ["srd521:mastery:greatsword", "srd521:mastery:flail", "srd521:mastery:spear"] });
  const mastered = await get(`${path}/advancement/build`);
  validateDndEnvelope(mastered);
  const mastery = mastered.partialResults.weaponAttacks[0].mastery;
  assert.equal(mastery.state, "resolved");
  assert.equal(mastery.effect, "graze");
  assert.equal(mastery.sources.length, 1);
  const reason = { code: "mastery.test", message: "Mastery unavailable",
    subject: { kind: "element", id: sword.id, originId: null }, dependencies: [] };
  invalid(mastered, (value) => { value.partialResults.weaponAttacks[0].mastery.sources[0].answerOccurrenceId = "forged"; });
  invalid(mastered, (value) => {
    const source = value.partialResults.weaponAttacks[0].mastery.sources[0];
    value.choiceAnnotations.retainedAnswers.find((answer) => answer.answerOccurrenceId === source.answerOccurrenceId).answerOccurrenceId = "forged";
    source.answerOccurrenceId = "forged";
  });
  invalid(mastered, (value) => { value.partialResults.weaponAttacks[0].mastery.sources[0].answerId = "forged"; });
  invalid(mastered, (value) => {
    const source = value.partialResults.weaponAttacks[0].mastery.sources[0];
    value.build.retainedAnswers.find((answer) => answer.decisionId === source.selectionId && answer.answerId === source.answerId).state = "invalid";
    value.build.selections.find((selection) => selection.id === source.selectionId)
      .recordedAnswers.find((answer) => answer.answerId === source.answerId).state = "invalid";
  });
  invalid(mastered, (value) => { value.partialResults.weaponAttacks[0].mastery.sources.push(mastery.sources[0]); });
  invalid(mastered, (value) => { value.partialResults.weaponAttacks[0].mastery.effect = null; });
  invalid(mastered, (value) => { value.partialResults.weaponAttacks[0].mastery.issues.push(reason); });
  for (const status of ["unavailable", "unsupported"]) {
    const notResolved = structuredClone(mastered);
    const result = notResolved.partialResults.weaponAttacks[0].mastery;
    result.state = status;
    result.effect = null;
    result.issues = [reason];
    validateDndEnvelope(notResolved);
    invalid(notResolved, (value) => { value.partialResults.weaponAttacks[0].mastery.effect = "graze"; });
    invalid(notResolved, (value) => { value.partialResults.weaponAttacks[0].mastery.issues = []; });
  }

  const advanced = await post(`${path}/advancement`, { expectedRevision: state.revision, expectedContent: pin, operationId: randomUUID(),
    entryId: fighter.advancement.entries[0].entryId, targetClassLevel: 19,
    newGains: Array.from({ length: 18 }, (_, index) => ({ classLevel: index + 2, method: "fixed" })) });
  validateDndEnvelope(advanced);
  const featId = "srd521:epic-boon:truesight";
  const opportunity = advanced.build.selections.find((selection) =>
    selection.options.some((option) => option.id === featId && option.eligibility.state === "eligible"));
  assert.ok(opportunity);
  await post(`${path}/choices`, { expectedRevision: advanced.build.revision, operationId: randomUUID(), selectionId: opportunity.id, answers: [featId] });
  const sensed = await get(`${path}/advancement/build`);
  validateDndEnvelope(sensed);
  invalid(sensed, (value) => {
    value.choiceAnnotations.retainedAnswers.find((answer) => answer.originKind === "class").answerOccurrenceId = null;
  });
  assert.equal(sensed.partialResults.featSenses[0].rangeFeet, 60);
  invalid(sensed, (value) => { value.partialResults.featSenses[0].rangeFeet = 59; });
  invalid(sensed, (value) => { value.partialResults.featSenses[0].sources[0] = "forged"; });
  invalid(sensed, (value) => { value.partialResults.featSenses[0].state = "unresolved"; });
  invalid(sensed, (value) => { value.numericDecisions[0].availability.state = "unsupported"; });
  invalid(sensed, (value) => { value.numericDecisions[0].parentEligibility = null; });
  invalid(sensed, (value) => { value.build.readinessIssues = value.build.readinessIssues.filter((issue) =>
    issue.code !== "sense.sheet-projection-unavailable"); });
});
