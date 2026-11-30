import assert from "node:assert/strict";
import { test } from "node:test";
import { confirmAcceptedDndRead } from "./src/features/characters/dnd-receipt.ts";

test("accepted receipt remains distinct from a later DND snapshot", async () => {
  assert.deepEqual(await confirmAcceptedDndRead(4, async () => ({ revision: 6, dnd: {} })),
    { acceptedRevision: 4, revision: 6, dnd: {} });
  await assert.rejects(confirmAcceptedDndRead(4, async () => ({ revision: 3, dnd: {} })));
  await assert.rejects(confirmAcceptedDndRead(4, async () => ({ revision: 4, dnd: null })));
});

test("a typed read rejection after acceptance does not masquerade as an edit rejection", async () => {
  const typedReadFailure = Object.assign(new Error("read conflict"), { failure: { kind: "content-unavailable" } });
  await assert.rejects(confirmAcceptedDndRead(4, async () => { throw typedReadFailure; }),
    (error) => error !== typedReadFailure && !("failure" in error));
});
