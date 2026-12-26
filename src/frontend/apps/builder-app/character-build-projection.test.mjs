import assert from "node:assert/strict";
import { test } from "node:test";
import {
  candidatesForSections,
  filterBrowseCandidates,
  packageClaimLabel,
  retainVisibleFocus,
  resolveBuildStage,
  selectedUnclaimedPackages,
  stageStateLabel,
  updateCharacterDetails,
} from "./src/features/characters/character-build-projection.ts";
import { editReducer } from "./src/features/characters/reliable-edit-state.ts";

const option = (id, name, sourceId, state, description = "") => ({
  id, name, sourceId, description,
  eligibility: { state, reasons: [] },
});
const selection = (id, options) => ({
  id, name: id, count: 1, answers: [], options,
});
const stage = (id, kind, decisionIds = []) => ({
  id, label: id, state: "incomplete", reasons: [],
  sections: [{ id: `${id}.section`, kind, decisionIds, abilityIds: [], offerIds: [] }],
});

test("resolves arbitrary opaque stage order and section membership without ID/name switches", () => {
  const build = {
    stages: [stage("opaque-z", "selections", ["decision-z"]), stage("opaque-a", "review")],
    selections: [selection("decision-z", [option("x", "X", "source:x", "eligible")])],
    abilities: [], characterOptionGroups: [],
  };
  const resolved = resolveBuildStage(build, "opaque-z");
  assert.equal(resolved.state, "resolved");
  assert.equal(resolved.stage.id, "opaque-z");
  assert.deepEqual(resolved.sections[0].selections.map((item) => item.id), ["decision-z"]);
  assert.equal(resolveBuildStage(build, "opaque-a").state, "resolved");
});

test("Character Option sections resolve their offered decisions from server-projected offer IDs", () => {
  const build = {
    stages: [{
      id: "ruleset-stage-9", label: "Server label", state: "incomplete", reasons: [],
      sections: [{
        id: "section-option", kind: "character-options",
        decisionIds: [], abilityIds: [], offerIds: ["offer:opaque"],
      }],
    }],
    selections: [selection("decision:option", [option("candidate", "Allowed", "source:one", "eligible")])],
    abilities: [],
    characterOptionGroups: [{ id: "group", name: "Group", offers: [{
      id: "offer:opaque", targetElementId: "rule:opaque", name: "Offer", description: null, sourceId: "source:one",
      offerDefault: true, elementDefault: false, override: null, effectiveEnabled: true, defaultSource: "offer",
      decisions: [{ id: "decision:option", name: "Option decision", count: 1 }], mechanics: [],
    }] }],
  };
  const result = resolveBuildStage(build, "ruleset-stage-9");
  assert.equal(result.state, "resolved");
  assert.equal(result.sections[0].offers[0].id, "offer:opaque");
  assert.deepEqual(result.sections[0].selections.map((item) => item.id), ["decision:option"]);
});

test("empty, malformed, missing-reference and stale projections never invent a fallback", () => {
  assert.equal(resolveBuildStage({ stages: [] }, null).state, "empty");
  assert.equal(resolveBuildStage({ stages: [{ id: "x", sections: [] }, { id: "x", label: "duplicate", sections: [] }] }, "x").state, "malformed");
  assert.equal(resolveBuildStage({ stages: [stage("known", "selections", ["gone"])], selections: [], abilities: [], characterOptionGroups: [] }, "known").state, "resolved");
  const missingReference = resolveBuildStage({
    stages: [stage("known", "selections", ["gone"])], selections: [], abilities: [], characterOptionGroups: [],
  }, "known");
  assert.match(missingReference.sections[0].issue, /unavailable/);
  assert.equal(resolveBuildStage({ stages: [stage("new-id", "review")] }, "saved-old-id").state, "stale");
  assert.equal(resolveBuildStage({ stages: [stage("new-id", "review")] }, null).state, "stale");
});

test("unknown section kinds are unavailable without preventing valid neighboring sections", () => {
  const build = {
    stages: [{
      id: "opaque", label: "Projected label", state: "unavailable", reasons: [],
      sections: [
        { id: "future", kind: "future-kind", decisionIds: [], abilityIds: [], offerIds: [] },
        { id: "review", kind: "review", decisionIds: [], abilityIds: [], offerIds: [] },
      ],
    }],
    selections: [], abilities: [], characterOptionGroups: [],
  };
  const result = resolveBuildStage(build, "opaque");
  assert.equal(result.state, "resolved");
  assert.equal(result.stage.state, "unavailable");
  assert.equal(result.sections[0].kind, "unsupported");
  assert.equal(result.sections[1].kind, "review");
  assert.equal(stageStateLabel("unavailable"), "Unavailable");
  assert.equal(stageStateLabel("unexpected"), "Status unavailable");
  assert.equal(resolveBuildStage({
    stages: [{ id: "broken", label: "Broken", state: "incomplete", reasons: [], sections: [null] }],
    selections: [], abilities: [], characterOptionGroups: [],
  }, "broken").sections[0].kind, "unsupported");
});

test("combined search, source and eligibility filters restore only remaining matches", () => {
  const sections = [{
    selections: [selection("browse", [
      option("leaf", "Silverleaf", "source:one", "eligible", "A silver leaf for the fixture."),
      option("glass", "Silverglass", "source:two", "eligible", "Silver glass for the fixture."),
      option("copper", "Copper", "source:one", "unmet"),
      option("azure", "Azure", "source:two", "unresolved"),
    ])],
  }];
  const candidates = candidatesForSections(sections);
  assert.deepEqual(filterBrowseCandidates(candidates, { query: "SILVER", sourceId: "", eligibility: "" })
    .map(({ option: item }) => item.name), ["Silverleaf", "Silverglass"]);
  assert.deepEqual(filterBrowseCandidates(candidates, { query: "silver", sourceId: "source:one", eligibility: "eligible" })
    .map(({ option: item }) => item.name), ["Silverleaf"]);
  assert.deepEqual(filterBrowseCandidates(candidates, { query: "moonstone", sourceId: "", eligibility: "" }), []);
  assert.deepEqual(filterBrowseCandidates(candidates, { query: "", sourceId: "source:one", eligibility: "" })
    .map(({ option: item }) => item.name), ["Silverleaf", "Copper"]);
  assert.deepEqual(filterBrowseCandidates(candidates, { query: "", sourceId: "", eligibility: "" })
    .map(({ option: item }) => item.name), ["Silverleaf", "Silverglass", "Copper", "Azure"]);
  const missingStatus = candidatesForSections([{ selections: [selection("browse", [
    { id: "unknown", name: "Unknown", description: null, sourceId: "source:one" },
  ])] }]);
  assert.deepEqual(filterBrowseCandidates(missingStatus, { query: "", sourceId: "", eligibility: "unresolved" }), []);
});

test("focus remains only while its candidate remains visible; restoring results does not reselect it", () => {
  const candidates = candidatesForSections([{ selections: [selection("browse", [
    option("leaf", "Silverleaf", "source:one", "eligible"),
    option("copper", "Copper", "source:one", "unmet"),
  ])] }]);
  assert.equal(retainVisibleFocus(candidates[0].key, candidates), candidates[0].key);
  assert.equal(retainVisibleFocus(candidates[0].key, [candidates[1]]), null);
  assert.equal(retainVisibleFocus(null, candidates), null);
});

test("editing one optional detail retains the other saved fields", () => {
  assert.deepEqual(updateCharacterDetails({
    concept: "A scout", appearance: "Weathered coat", personality: null, backstory: "From the coast",
  }, "personality", "Quiet"), {
    concept: "A scout", appearance: "Weathered coat", personality: "Quiet", backstory: "From the coast",
  });
  assert.equal(updateCharacterDetails({
    concept: "A scout", appearance: null, personality: null, backstory: null,
  }, "concept", "").concept, null);
});

test("only selected unclaimed packages appear as reminders, without changing claims", () => {
  const selections = [
    { id: "equipment:one", answers: ["package:a"], options: [{ id: "package:a", name: "Pack A" }] },
    { id: "equipment:two", answers: [], options: [{ id: "package:b", name: "Pack B" }] },
  ];
  const claims = [
    { selectionId: "equipment:one", name: "Equipment", claimed: false },
    { selectionId: "equipment:two", name: "Equipment", claimed: false },
    { selectionId: "retained", name: "Retained pack", claimed: true },
  ];
  assert.deepEqual(selectedUnclaimedPackages(claims, selections), [claims[0]]);
  assert.equal(packageClaimLabel(claims[0], selections), "Pack A");
  assert.equal(packageClaimLabel(claims[2], selections), "Retained pack");
});

test("stage navigation remains queued behind an in-flight edit and does not change its destination", () => {
  let state = {
    saved: { revision: 3, status: "ready", navigation: { lastStageId: "opaque-a" } },
    drafts: [], active: null,
  };
  state = editReducer(state, { type: "edit", key: "choice:one", operationId: "choice", action: { answer: "kept" } });
  state = editReducer(state, { type: "start" });
  state = editReducer(state, {
    type: "edit", key: "navigation", operationId: "move", action: { kind: "navigation", lastStageId: "opaque-b" },
  });
  state = editReducer(state, {
    type: "accepted", operationId: "choice",
    snapshot: { revision: 4, status: "pending", navigation: { lastStageId: "opaque-a" } },
  });
  assert.equal(state.saved.navigation.lastStageId, "opaque-a");
  assert.deepEqual(state.drafts.map((draft) => draft.action), [{ kind: "navigation", lastStageId: "opaque-b" }]);
  assert.equal(state.drafts[0].expectedRevision, 4);
});
