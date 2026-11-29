// Run with Node 24+
//
// All commands are run from the repository root:
//
//   1. Start the backend with a disposable, mock-seeded database:
//      dotnet run --project src/TestBackend -- --urls=http://localhost:5000 --test-db
//
//   2. Run this example:
//      node src/InvoiceService/sdk-ts-examples/create-invoice-and-send.ts
//
// It logs in as the seeded alice@acme.test user (password Password123!).
import { randomUUID } from "node:crypto";
import {
  ApiClient,
  invoiceInsert,
  invoiceQuery,
  invoiceRowInsert,
  invoiceSend,
  transaction,
  userLogin,
  type InvoiceId,
  type LanguageCode,
  type Money,
  type TaxRate,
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

if (!login.ok) {
  console.error("Failed to log in:", login.error);
  throw new Error("Failed to log in");
}

// Fetch a seeded invoice so we have valid tenant/customer/seller IDs.
const seeded = await client.safeExec(
  invoiceQuery({
    select: ["tenantId", "customerId", "sellerId"],
    limit: 1,
  }),
);

if (!seeded.ok || seeded.data.length === 0) {
  console.error("Failed to fetch seeded invoice:", seeded.ok ? "none found" : seeded.error);
  throw new Error("Failed to fetch seeded invoice");
}

const sample = seeded.data[0]!;
const invoiceId = randomUUID() as InvoiceId;
const invoiceNumber = `INV${Date.now()}`;

const { results: [insertedInvoices, insertedRows, sentId] } = await client.exec(
  transaction([
    invoiceInsert([
      {
        id: invoiceId,
        tenantId: sample.tenantId,
        number: invoiceNumber,
        customerId: sample.customerId,
        sellerId: sample.sellerId,
        language: "fi" as LanguageCode,
        issueDate: "2026-11-29",
        dueDate: "2026-12-13",
        notes: "Created and sent in one transaction",
      },
    ]),
    invoiceRowInsert([
      {
        tenantId: sample.tenantId,
        invoiceId,
        description: "Architecture workshop",
        quantity: 4,
        unit: "h",
        unitPrice: "150.00" as Money,
        taxRate: "0.2550" as TaxRate,
      },
      {
        tenantId: sample.tenantId,
        invoiceId,
        description: "Follow-up report",
        quantity: 1,
        unit: "pcs",
        unitPrice: "250.00" as Money,
        taxRate: "0.2550" as TaxRate,
      },
    ]),
    invoiceSend(invoiceId),
  ]),
);

console.log("Created invoice:", insertedInvoices[0], `(${invoiceNumber})`);
console.log("Created rows:", insertedRows);
console.log("Sent invoice -> InvoiceSentId:", sentId);
