import { strict as assert } from "node:assert";
import { test } from "node:test";
import { accountError, normalizeFailure, recoveryPath } from "./src/api-errors.mjs";

test("correct-password unconfirmed sign-in offers resend, but ordinary 403 does not", () => {
  // arrange
  const unconfirmed = { code: "email_not_confirmed" };
  // act and assert
  assert.equal(accountError(403, unconfirmed).unconfirmed, true);
  assert.equal(accountError(403, unconfirmed).message, "Confirm your email address before signing in.");
  assert.equal(accountError(403, {}).unconfirmed, false);
  assert.equal(accountError(429, {}).message, "Too many requests. Try again later.");
});

test("network failures are safe to display without leaking exception details", () => {
  // arrange
  const failure = new Error("sensitive transport details");
  // act
  const error = normalizeFailure(failure);
  // assert
  assert.equal(error.message, "Unable to complete the request. Try again.");
  assert.deepEqual(error.fields, {});
});

test("expired email-change links lead to a new email-change request", () => {
  assert.equal(recoveryPath("confirm-email-change"), "/change-email");
  assert.equal(recoveryPath("confirm-email"), "/resend-confirmation");
  assert.equal(recoveryPath("reset-password"), "/forgot-password");
});

test("field errors are matched without depending on server key casing", () => {
  // arrange
  const problem = { errors: { Password: ["Incorrect password"], ToKeN: ["Expired"] } };
  // act
  const error = accountError(400, problem);
  // assert
  assert.deepEqual(error.fields.password, ["Incorrect password"]);
  assert.deepEqual(error.fields.token, ["Expired"]);
});
