import assert from "node:assert/strict";
import test from "node:test";
import { ApiClient } from "../src/client.ts";
import { UnauthorizedError, UnexpectedApiError } from "../src/errors.ts";
import { AlreadyLoggedInError, invoiceQuery, invoiceSend, userLogin, userLogout, userMe } from "../src/generated/operations.ts";
import { batch } from "../src/operations.ts";

const jsonResponse = (status, body) =>
  new Response(JSON.stringify(body), {
    status,
    headers: { "content-type": "application/json" },
  });

const rfcType = "https://tools.ietf.org/html/rfc9110#section-15.5.2";

test("undeclared built-in status becomes UnexpectedApiError", async () => {
  const client = new ApiClient({
    baseUrl: "https://example.test",
    fetch: async () => jsonResponse(401, { type: rfcType, title: "Unauthorized", status: 401 }),
  });

  const result = await client.safeExec(userLogout());

  assert.equal(result.ok, false);
  if (result.ok) {
    return;
  }
  assert.ok(result.error instanceof UnexpectedApiError);
  assert.equal(result.error.status, 401);
  // `type` is an RFC URL, not a domain code, so it must not leak into `code`.
  assert.equal(result.error.code, "unexpected_error");
});

test("declared ApiException is matched by its code extension", async () => {
  const client = new ApiClient({
    baseUrl: "https://example.test",
    fetch: async () =>
      jsonResponse(409, { title: "User is already logged in.", status: 409, code: "already_logged_in" }),
  });

  const result = await client.safeExec(userLogin({ username: "a", password: "b" }));

  assert.equal(result.ok, false);
  if (result.ok) {
    return;
  }
  assert.ok(result.error instanceof AlreadyLoggedInError);
  assert.equal(result.error.code, "already_logged_in");
});

test("status matching a coded error but with another code falls back", async () => {
  const client = new ApiClient({
    baseUrl: "https://example.test",
    fetch: async () => jsonResponse(409, { title: "Conflict", status: 409, code: "other" }),
  });

  const result = await client.safeExec(userLogin({ username: "a", password: "b" }));

  assert.equal(result.ok, false);
  if (result.ok) {
    return;
  }
  assert.ok(result.error instanceof UnexpectedApiError);
  assert.equal(result.error.code, "other");
});

test("declared built-in status retains its endpoint error type", async () => {
  const client = new ApiClient({
    baseUrl: "https://example.test",
    fetch: async () => jsonResponse(401, { type: rfcType, title: "Unauthorized", status: 401 }),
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

test("invoiceQuery validates selected fields at runtime", async () => {
  const validClient = new ApiClient({
    baseUrl: "https://example.test",
    fetch: async () =>
      jsonResponse(200, [{ id: "11111111-1111-4111-8111-111111111111", number: "INV-1" }]),
  });

  const rows = await validClient.exec(invoiceQuery({ select: ["id", "number"] }));
  assert.equal(rows[0].number, "INV-1");

  const invalidClient = new ApiClient({
    baseUrl: "https://example.test",
    fetch: async () => jsonResponse(200, [{ number: "INV-1" }]),
  });

  await assert.rejects(() => invalidClient.exec(invoiceQuery({ select: ["id", "number"] })));
});

test("invoiceQuery validates included relations at runtime", async () => {
  const validClient = new ApiClient({
    baseUrl: "https://example.test",
    fetch: async () =>
      jsonResponse(200, [
        {
          id: "11111111-1111-4111-8111-111111111111",
          rows: [{ id: "22222222-2222-4222-8222-222222222222" }],
        },
      ]),
  });

  const rows = await validClient.exec(
    invoiceQuery({ select: ["id"], include: { rows: { select: ["id"] } } }),
  );
  assert.equal(rows[0].rows[0].id, "22222222-2222-4222-8222-222222222222");

  const missingIncludeClient = new ApiClient({
    baseUrl: "https://example.test",
    fetch: async () => jsonResponse(200, [{ id: "11111111-1111-4111-8111-111111111111" }]),
  });

  await assert.rejects(() =>
    missingIncludeClient.exec(
      invoiceQuery({ select: ["id"], include: { rows: { select: ["id"] } } }),
    ),
  );

  const missingChildFieldClient = new ApiClient({
    baseUrl: "https://example.test",
    fetch: async () =>
      jsonResponse(200, [{ id: "11111111-1111-4111-8111-111111111111", rows: [{}] }]),
  });

  await assert.rejects(() =>
    missingChildFieldClient.exec(
      invoiceQuery({ select: ["id"], include: { rows: { select: ["id"] } } }),
    ),
  );
});

test("invoiceSend parses branded InvoiceSentId without casts", async () => {
  const validId = "33333333-3333-4333-8333-333333333333";
  const validClient = new ApiClient({
    baseUrl: "https://example.test",
    fetch: async () => jsonResponse(200, validId),
  });

  const sentId = await validClient.exec(invoiceSend("44444444-4444-4444-8444-444444444444"));
  assert.equal(sentId, validId);

  const invalidClient = new ApiClient({
    baseUrl: "https://example.test",
    fetch: async () => jsonResponse(200, "not-a-uuid"),
  });

  await assert.rejects(() => invalidClient.exec(invoiceSend("44444444-4444-4444-8444-444444444444")));
});
