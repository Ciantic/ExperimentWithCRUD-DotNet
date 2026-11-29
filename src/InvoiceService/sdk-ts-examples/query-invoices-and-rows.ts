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
import { fetchWithCookies } from "./fetch-with-cookies.ts";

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
