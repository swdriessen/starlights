import assert from "node:assert/strict";
import { test } from "node:test";
import { optionsMatchContext, validateAdvancementOptions } from "./src/features/characters/dnd-advancement-options.ts";

const context = {
  revision: 12, content: { packId: "pack", packVersion: "1.3.0", characterElementId: "character" },
  capabilityId: "character-advancement", capabilityVersion: 1,
  entryId: "11111111-1111-4111-8111-111111111111", currentClassLevel: 2, targetClassLevel: 5,
};
const options = () => ({
  sourceRevision: 12, sourceContent: { ...context.content }, capabilityId: context.capabilityId,
  capabilityVersion: 1, entryId: context.entryId, currentClassLevel: 2, targetClassLevel: 5,
  restoredClassLevels: [3],
  requiredNewGains: [4, 5].map((classLevel) => ({ classLevel, methods: [{ method: "fixed", label: "Fixed", rawInput: 6 }] })),
});

test("accepts server-provided restored and new levels without selecting a method", () => {
  const data = options();
  assert.equal(validateAdvancementOptions(data, context), data);
  assert.deepEqual(data.restoredClassLevels, [3]);
  assert.equal(data.requiredNewGains.length, 2);
});

test("a reviewed response is hidden immediately when its render context changes", () => {
  const data = options();
  assert.equal(optionsMatchContext(data, context), true);
  for (const changed of [
    { ...context, revision: 13 }, { ...context, targetClassLevel: 4 },
    { ...context, currentClassLevel: 3 }, { ...context, entryId: "other" },
    { ...context, capabilityVersion: 2 },
    { ...context, content: { ...context.content, packVersion: "1.2.0" } },
  ]) assert.equal(optionsMatchContext(data, changed), false);
});

test("rejects responses for another request or snapshot", () => {
  for (const mutation of [
    (x) => { x.sourceRevision = 11; }, (x) => { x.sourceRevision = "12"; },
    (x) => { x.sourceContent.packVersion = "1.2.0"; },
    (x) => { x.entryId = "22222222-2222-4222-8222-222222222222"; },
    (x) => { x.targetClassLevel = 4; }, (x) => { x.currentClassLevel = 3; },
    (x) => { x.capabilityVersion = 2; },
  ]) {
    const data = options(); mutation(data);
    assert.throws(() => validateAdvancementOptions(data, context));
  }
});

test("rejects malformed, duplicate, overlapping or out-of-range levels and methods", () => {
  for (const mutation of [
    (x) => { delete x.requiredNewGains; }, (x) => { x.extra = true; },
    (x) => { x.restoredClassLevels.push(3); }, (x) => { x.restoredClassLevels.push(4); },
    (x) => { x.restoredClassLevels = [1]; }, (x) => { x.requiredNewGains[0].classLevel = 6; },
    (x) => { x.requiredNewGains[0].methods = []; },
    (x) => { x.requiredNewGains[0].methods[0].method = "roll"; },
    (x) => { x.requiredNewGains[0].methods[0].rawInput = "6"; },
    (x) => { x.requiredNewGains[0].methods[0].label = ""; },
  ]) {
    const data = options(); mutation(data);
    assert.throws(() => validateAdvancementOptions(data, context));
  }
});

test("reduction and retained-only restoration can require no new gain", () => {
  const data = options();
  data.targetClassLevel = 1;
  data.restoredClassLevels = [];
  data.requiredNewGains = [];
  assert.equal(validateAdvancementOptions(data, { ...context, targetClassLevel: 1 }), data);
  data.targetClassLevel = 3;
  data.restoredClassLevels = [3];
  assert.equal(validateAdvancementOptions(data, { ...context, targetClassLevel: 3 }), data);
});
