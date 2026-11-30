import assert from "node:assert/strict";
import { readFile } from "node:fs/promises";
import { test } from "node:test";
import {
  classifyApiFailure,
  canReapplyFailure,
  editReducer,
  readCharacterConflictKind,
  readRevision,
} from "./src/features/characters/reliable-edit-state.ts";

const initial = () => ({ saved: { revision: 3, status: "ready", name: "Mira" }, drafts: [], active: null });
const edit = (state, operationId, name) => editReducer(state, { type: "edit", key: "name", operationId, action: { name } });
const start = (state) => editReducer(state, { type: "start" });
const failed = (state, failure, phase = "conflict") => editReducer(state, {
  type: "failed", operationId: state.active.operationId, phase, failure, message: `Failure: ${failure}`,
});

test("OpenAPI integer/string revisions normalize without accepting precision loss or malformed values", () => {
  assert.equal(readRevision("123"), 123);
  assert.equal(readRevision(123), 123);
  for (const value of ["9007199254740993", 9007199254740992, "", null, -1, 1.5, "1e3"])
    assert.throws(() => readRevision(value));
});

test("out-of-order reads and pending responses cannot replace newer or completed results", () => {
  const state = initial();
  assert.deepEqual(editReducer(state, { type: "snapshot", snapshot: { revision: 2, status: "ready", name: "Old" } }), state);
  assert.deepEqual(editReducer(state, { type: "snapshot", snapshot: { revision: 3, status: "pending", name: "Mira" } }), state);
});

test("save acknowledgment preserves typing made after submission and advances only our queued edits", () => {
  let state = start(edit(initial(), "first", "Mira I"));
  state = edit(state, "second", "Mira II");
  state = editReducer(state, { type: "accepted", operationId: "first", snapshot: { revision: 4, status: "pending", name: "Mira I" } });
  assert.equal(state.saved.name, "Mira I");
  assert.deepEqual(state.drafts, [{ key: "name", operationId: "second", expectedRevision: 4, action: { name: "Mira II" } }]);
});

test("validates the application/problem+json schema and all exact Character conflict pairs", () => {
  const pairs = [
    ["character.revision-conflict", "urn:starlights:character:revision-conflict", "revision-conflict"],
    ["character.content-unavailable", "urn:starlights:character:content-unavailable", "content-unavailable"],
    ["character.build-unsupported", "urn:starlights:character:build-unsupported", "build-unsupported"],
    ["character.saved-state-invalid", "urn:starlights:character:saved-state-invalid", "saved-state-invalid"],
    ["character.stale-revision", "urn:starlights:character:stale-revision", "revision-conflict"],
    ["character.content-changed", "urn:starlights:character:content-changed", "content-changed"],
    ["character.dependency-unavailable", "urn:starlights:character:dependency-unavailable", "dependency-unavailable"],
  ];
  for (const [code, type, kind] of pairs) {
    const body = { code, type, title: "Conflict", status: 409, detail: "Safe detail." };
    assert.equal(readCharacterConflictKind("application/problem+json; charset=utf-8", body), kind);
    assert.equal(readCharacterConflictKind("APPLICATION/PROBLEM+JSON", { ...body, traceId: "correlation-id" }), kind);
  }
});

test("malformed, incomplete, mismatched and wrong-media 409 responses remain unknown conflicts", () => {
  const valid = {
    code: "character.revision-conflict",
    type: "urn:starlights:character:revision-conflict",
    title: "Conflict",
    status: 409,
    detail: "Safe detail.",
  };
  const invalidCases = [
    [null, valid],
    ["text/plain", valid],
    ["application/json", valid],
    ["application/problem+json", "not-json"],
    ["application/problem+json", null],
    ["application/problem+json", { ...valid, code: undefined }],
    ["application/problem+json", { ...valid, type: "urn:other" }],
    ["application/problem+json", { ...valid, status: "409" }],
    ["application/problem+json", { ...valid, status: 409.5 }],
    ["application/problem+json", { ...valid, traceId: null }],
    ["application/problem+json", { ...valid, code: "character.new-conflict" }],
  ];
  for (const [contentType, body] of invalidCases) {
    assert.equal(readCharacterConflictKind(contentType, body), "unknown-conflict");
    assert.deepEqual(classifyApiFailure(409, contentType, body), {
      phase: "conflict", kind: "unknown-conflict",
    });
  }
});

test("400, 401, 404, 500 and transport failures retain distinct safe classifications", () => {
  assert.deepEqual(classifyApiFailure(400, "application/problem+json", {}), { phase: "rejected", kind: "invalid-input" });
  assert.deepEqual(classifyApiFailure(401, "application/problem+json", {}), { phase: "rejected", kind: "unauthorized" });
  assert.deepEqual(classifyApiFailure(404, "application/problem+json", {}), { phase: "rejected", kind: "not-found" });
  assert.deepEqual(classifyApiFailure(500, "text/plain", "server error"), { phase: "unconfirmed", kind: "server-error" });
  assert.deepEqual(classifyApiFailure(null, null, null), { phase: "unconfirmed", kind: "unconfirmed" });
});

test("reapply is offered only for revision conflicts or corrected invalid input", () => {
  assert.equal(canReapplyFailure("revision-conflict"), true);
  assert.equal(canReapplyFailure("invalid-input"), false);
  assert.equal(canReapplyFailure("invalid-input", true), true);
  for (const failure of [
    "content-changed", "content-unavailable", "build-unsupported", "saved-state-invalid", "dependency-unavailable", "unknown-conflict",
    "unauthorized", "not-found", "server-error", "request-rejected", "unconfirmed",
  ]) assert.equal(canReapplyFailure(failure, true), false);
});

test("notification startup and reconnect synchronize with a read-only refresh", async () => {
  const page = await readFile(new URL("./src/features/characters/reference-character-page.tsx", import.meta.url), "utf8");
  assert.match(page, /useCharacterNotifications\(id,\s*notificationReload,\s*notificationReload\)/);
});

test("an explicit retry of an unconfirmed save reuses its original revision and operation id", () => {
  let state = start(edit(initial(), "uncertain", "Mine"));
  state = failed(state, "unconfirmed", "unconfirmed");
  state = editReducer(state, { type: "snapshot", snapshot: { revision: 4, status: "ready", name: "Other tab" } });
  state = editReducer(state, { type: "retry" });
  assert.equal(state.active.operationId, "uncertain");
  assert.equal(state.active.expectedRevision, 3);
  assert.equal(state.active.action.name, "Mine");
  assert.equal(state.active.attempt, 1);
  assert.equal(state.saved.name, "Other tab");
});

test("remote notifications do not rebase drafts and conflict resolution requires an explicit reapply", () => {
  let state = edit(initial(), "first", "Mine");
  state = editReducer(state, { type: "snapshot", snapshot: { revision: 4, status: "ready", name: "Other" } });
  state = start(state);
  assert.equal(state.active.expectedRevision, 3);
  state = failed(state, "revision-conflict");
  state = editReducer(state, { type: "reapply", operationId: "new-operation" });
  assert.equal(state.drafts[0].expectedRevision, 4);
  assert.equal(state.drafts[0].operationId, "new-operation");
  assert.equal(state.drafts[0].action.name, "Mine");
});

test("later typing wins over a conflicted input only when the user explicitly reapplies", () => {
  let state = start(edit(initial(), "first", "First"));
  state = edit(state, "second", "Latest");
  state = failed(state, "revision-conflict");
  state = editReducer(state, { type: "reapply", operationId: "reapply" });
  assert.equal(state.drafts.length, 1);
  assert.equal(state.drafts[0].action.name, "Latest");
});

test("an old mutation response cannot acknowledge a different in-flight edit", () => {
  const state = start(edit(initial(), "current", "Current"));
  assert.deepEqual(editReducer(state, { type: "accepted", operationId: "old", snapshot: { revision: 10, status: "ready", name: "Old" } }), state);
});

test("all four recognized and unknown 409s retain drafts and suspend retry and queued writes", () => {
  const conflictKinds = [
    "revision-conflict",
    "content-unavailable",
    "build-unsupported",
    "saved-state-invalid",
    "unknown-conflict",
  ];
  for (const failure of conflictKinds) {
    let state = start(edit(initial(), "first", "Mine"));
    state = editReducer(state, {
      type: "edit", key: "details", operationId: "queued", action: { name: "Keep me too" },
    });
    state = failed(state, failure);
    const conflicted = state;
    state = editReducer(state, { type: "snapshot", snapshot: { revision: 4, status: "ready", name: "Remote" } });
    assert.equal(state.saved.revision, 4);
    assert.equal(state.active.operationId, "first");
    assert.equal(state.active.action.name, "Mine");
    assert.equal(state.active.failure, failure);
    assert.equal(state.drafts[0].action.name, "Keep me too");
    assert.equal(state.drafts[0].expectedRevision, 3);

    const retry = editReducer(state, { type: "retry" });
    assert.deepEqual(retry, state);
    assert.deepEqual(editReducer(state, { type: "start" }), state);
    if (failure !== "revision-conflict")
      assert.deepEqual(editReducer(state, { type: "reapply", operationId: "must-not-reapply" }), state);
    else assert.equal(conflicted.active.failure, "revision-conflict");
  }
});

test("explicit revision recovery uses the refreshed revision and a new operation id", () => {
  let state = start(edit(initial(), "first", "Mine"));
  state = editReducer(state, {
    type: "edit", key: "details", operationId: "queued", action: { name: "Queued input" },
  });
  state = failed(state, "revision-conflict");
  state = editReducer(state, { type: "snapshot", snapshot: { revision: 4, status: "ready", name: "Remote" } });
  state = editReducer(state, { type: "reapply", operationId: "new-operation" });

  assert.equal(state.active, null);
  assert.deepEqual(state.drafts, [
    { key: "name", operationId: "new-operation", expectedRevision: 4, action: { name: "Mine" } },
    { key: "details", operationId: "queued", expectedRevision: 4, action: { name: "Queued input" } },
  ]);
});

test("correcting an invalid input requires a new explicit reapply operation", () => {
  let state = start(edit(initial(), "first", "too long"));
  state = failed(state, "invalid-input", "rejected");
  assert.deepEqual(editReducer(state, { type: "reapply", operationId: "too-early" }), state);
  state = edit(state, "unchanged", "too long");
  assert.deepEqual(editReducer(state, { type: "reapply", operationId: "still-invalid" }), state);
  state = edit(state, "corrected", "Mira");
  state = editReducer(state, { type: "reapply", operationId: "corrected-operation" });
  assert.equal(state.active, null);
  assert.deepEqual(state.drafts, [
    { key: "name", operationId: "corrected", expectedRevision: 3, action: { name: "Mira" } },
  ]);
});

test("unconfirmed saves cannot be silently discarded, and own acknowledgments do not hide a newer remote revision", () => {
  let state = start(edit(initial(), "first", "Mine"));
  state = failed(state, "unconfirmed", "unconfirmed");
  assert.deepEqual(editReducer(state, { type: "discard" }), state);
  state = editReducer(state, { type: "snapshot", snapshot: { revision: 5, status: "ready", name: "Newer" } });
  state = editReducer(state, { type: "accepted", operationId: "first", snapshot: { revision: 4, status: "ready", name: "Mine" } });
  assert.equal(state.saved.name, "Newer");
  assert.equal(state.saved.revision, 5);
});

test("an idempotent replay does not rebase queued input onto another tab's intervening revision", () => {
  let state = start(edit(initial(), "first", "Mine"));
  state = edit(state, "second", "My next edit");
  state = editReducer(state, {
    type: "accepted", operationId: "first", acceptedRevision: 4,
    snapshot: { revision: 5, status: "ready", name: "Other tab" },
  });
  assert.equal(state.saved.name, "Other tab");
  assert.equal(state.drafts[0].expectedRevision, 4);
});
