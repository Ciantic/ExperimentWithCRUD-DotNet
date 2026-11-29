import assert from "node:assert/strict";
import test from "node:test";
import { ApiClient } from "../src/client.ts";
import { UnauthorizedError, UnexpectedApiError } from "../src/errors.ts";
import { userLogout, userMe } from "../src/generated/operations.ts";
import { batch } from "../src/operations.ts";

const jsonResponse = (status, body) =>
  new Response(JSON.stringify(body), {
    status,
    headers: { "content-type": "application/json" },
  });

test("undeclared built-in status becomes UnexpectedApiError", async () => {
  const client = new ApiClient({
    baseUrl: "https://example.test",
    fetch: async () => jsonResponse(401, { type: "unauthorized", title: "Unauthorized" }),
  });

  const result = await client.safeExec(userLogout());

  assert.equal(result.ok, false);
  if (result.ok) {
    return;
  }
  assert.ok(result.error instanceof UnexpectedApiError);
  assert.equal(result.error.status, 401);
  assert.equal(result.error.code, "unauthorized");
});

test("declared built-in status retains its endpoint error type", async () => {
  const client = new ApiClient({
    baseUrl: "https://example.test",
    fetch: async () => jsonResponse(401, { type: "unauthorized", title: "Unauthorized" }),
  });

  const result = await client.safeExec(userMe());

  assert.equal(result.ok, false);
  if (result.ok) {
    return;
  }
  assert.ok(result.error instanceof UnauthorizedError);
});

test("batch entries use the same undeclared-error fallback", async () => {
  const client = new ApiClient({
    baseUrl: "https://example.test",
    fetch: async () =>
      jsonResponse(200, [
        {
          kind: "request",
          status: 409,
          body: { code: "tenant_conflict", title: "Conflict" },
        },
      ]),
  });

  const result = await client.safeExec(batch([userLogout()]));
  const entry = result[0];

  assert.equal(entry.ok, false);
  if (entry.ok) {
    return;
  }
  assert.ok(entry.error instanceof UnexpectedApiError);
  assert.equal(entry.error.code, "tenant_conflict");
});
