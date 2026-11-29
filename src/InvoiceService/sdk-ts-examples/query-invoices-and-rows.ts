// Run with Node 24+
//
// All commands are run from the repository root:
//
//   1. Start the backend with a disposable, mock-seeded database:
//      dotnet run --project src/TestBackend -- --urls=http://localhost:5000 --test-db
//
//   2. Run this example:
//      node src/InvoiceService/sdk-ts-examples/query-invoices-and-rows.ts
//
// It logs in as the seeded alice@acme.test user (password Password123!).
import {
  ApiClient,
  invoiceQuery,
  userLogin,
  type InvoiceId,
  type InvoiceRowId,
} from "../../../sdk-ts/src/index.ts";

// Node's fetch has no cookie jar, so the identity cookie issued by login has to
// be captured and replayed on the following requests.
const cookies = new Map<string, string>();

const fetchWithCookies: typeof globalThis.fetch = async (input, init) => {
  const headers = new Headers(init?.headers);
  if (cookies.size > 0) {
    headers.set(
      "Cookie",
      [...cookies].map(([name, value]) => `${name}=${value}`).join("; "),
    );
  }

  const response = await globalThis.fetch(input, { ...init, headers });

  for (const setCookie of response.headers.getSetCookie()) {
    const [pair = ""] = setCookie.split(";");
    const separator = pair.indexOf("=");
    if (separator <= 0) {
      continue;
    }

    const name = pair.slice(0, separator);
    const value = pair.slice(separator + 1);
    if (value.length === 0) {
      cookies.delete(name);
    } else {
      cookies.set(name, value);
    }
  }

  return response;
};

const client = new ApiClient({
  baseUrl: "http://localhost:5000",
  fetch: fetchWithCookies,
});

const login = await client.safeExec(
  userLogin({
    username: "alice@acme.test",
    password: "Password123!",
  }),
);

if (login.ok == false) {
  console.error("Failed to log in:", login.error);
  throw new Error("Failed to log in");
}

const invoices = await client.safeExec(
  invoiceQuery({
    select: ["id", "createdAt"],
    include: {
      rows: {
        select: ["id", "createdAt"],
      },
    },
  }),
);

if (invoices.ok == false) {
  console.error("Failed to fetch invoices:", invoices.error);
  throw new Error("Failed to fetch invoices");
}

console.dir(invoices.data, { depth: null});
