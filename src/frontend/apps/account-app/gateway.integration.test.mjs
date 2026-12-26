import { strict as assert } from "node:assert";
import { test } from "node:test";

test("the common gateway serves each app and reserves homebrew", async () => {
  // arrange
  const origin = process.env.STARLIGHTS_GATEWAY_URL;
  assert.ok(origin, "Set STARLIGHTS_GATEWAY_URL to an isolated Aspire gateway.");

  // act
  const responses = await Promise.all(["/", "/account", "/account/confirm-email", "/builder", "/homebrew"]
    .map(path => fetch(new URL(path, origin))));

  // assert
  assert.deepEqual(responses.map(response => response.status), [200, 200, 200, 200, 404]);
});
