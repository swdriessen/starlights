import { strict as assert } from "node:assert";
import { test } from "node:test";
import { readLinkAndScrub, safeReturn } from "./src/navigation.mjs";

test("return navigation keeps only safe local destinations", () => {
  // arrange
  const origin = "http://starlights.dev.localhost";

  // act and assert
  assert.equal(safeReturn("/builder/characters?sort=name", origin), "/builder/characters?sort=name");
  assert.equal(safeReturn("http://starlights.dev.localhost/builder", origin), "/builder/");
  for (const input of ["//evil.test", "/\\evil.test", "/builder/%2f%2fevil.test", "/builder/../evil",
    "https://evil.test/builder", "/builder/%252f%252fevil", "/builder/%00", "/builder/%zz",
    "/builder/?redirect=%5cevil"]) {
    assert.equal(safeReturn(input, origin), "/builder/", input);
  }
});

test("emailed link fragments are read and immediately removed without submitting", () => {
  // arrange
  let replacement;
  const location = { hash: "#userId=abc&token=secret%2Bvalue", pathname: "/account/confirm-email", search: "?x=1" };
  const history = { state: null, replaceState: (_state, _title, url) => { replacement = url; } };

  // act
  const link = readLinkAndScrub(location, history);

  // assert
  assert.deepEqual(link, { userId: "abc", token: "secret+value", email: "" });
  assert.equal(replacement, "/account/confirm-email?x=1");
});
