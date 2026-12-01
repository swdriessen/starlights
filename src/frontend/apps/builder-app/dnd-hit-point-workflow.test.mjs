import assert from "node:assert/strict";
import { test } from "node:test";
import {
  hitPointMethodOptions, hitPointOperationViewState, makeHitPointGain,
  operationStatusText, requiresHitPointPreview,
} from "./src/features/characters/dnd-hit-point-workflow.ts";

test("the UI presents the three writable methods without using response-only starting", () => {
  assert.deepEqual(hitPointMethodOptions.map((item) => item.value), [
    "fixed", "physical-roll", "application-roll",
  ]);
});

test("fixed and application gains submit required null input; physical input is an exact d10 result", () => {
  assert.deepEqual(makeHitPointGain(2, "fixed", ""), { classLevel: 2, method: "fixed", rawInput: null });
  assert.deepEqual(makeHitPointGain(3, "application-roll", ""), {
    classLevel: 3, method: "application-roll", rawInput: null,
  });
  for (const rawInput of ["1", "10"]) {
    assert.deepEqual(makeHitPointGain(4, "physical-roll", rawInput), {
      classLevel: 4, method: "physical-roll", rawInput: Number(rawInput),
    });
  }
  for (const rawInput of ["", "0", "11", "1.5", "-1", "1e1", " 4 "]) {
    assert.equal(makeHitPointGain(2, "physical-roll", rawInput), null);
  }
  assert.equal(makeHitPointGain(1, "fixed", ""), null);
  assert.equal(makeHitPointGain(21, "fixed", ""), null);
});

test("application rolls require preview while fixed and physical edits stay direct", () => {
  assert.equal(requiresHitPointPreview([
    { classLevel: 2, method: "fixed", rawInput: null },
    { classLevel: 3, method: "physical-roll", rawInput: 7 },
  ]), false);
  assert.equal(requiresHitPointPreview([
    { classLevel: 2, method: "fixed", rawInput: null },
    { classLevel: 3, method: "application-roll", rawInput: null },
  ]), true);
});

test("preview status is stale when saved revision changes; accepted and cancelled states stay explicit", () => {
  const preview = {
    lifecycleState: "preview-ready", expectedRevision: 7, acceptedRevision: null,
    processingStatus: null,
  };
  assert.equal(hitPointOperationViewState(preview, 7), "preview-ready");
  assert.equal(hitPointOperationViewState(preview, 8), "stale");
  assert.equal(operationStatusText(preview, "stale"),
    "Preview stale — saved state changed. Nothing from this preview was accepted.");
  assert.equal(hitPointOperationViewState({
    ...preview, lifecycleState: "preview-cancelled",
  }, 7), "cancelled");
  assert.match(operationStatusText({
    ...preview, lifecycleState: "accepted", acceptedRevision: 8, processingStatus: "pending",
  }, "accepted"), /Accepted at revision 8; calculation is processing/);
  assert.match(operationStatusText({
    ...preview, lifecycleState: "accepted", acceptedRevision: 8, processingStatus: "failed",
  }, "accepted"), /calculation failed/);
});
