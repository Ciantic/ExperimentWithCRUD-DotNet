// Compile-time type tests for query operation signatures, excess property
// checking, and `QueryShape` / `{Entity}Selected` response narrowing.
import {
  invoiceQuery,
  type HttpOperation,
  type InvoiceField,
  type InvoiceId,
  type InvoiceQuery,
  type InvoiceRowId,
} from "../src/index.ts";

type RowOf<TOp> = TOp extends HttpOperation<readonly (infer R)[], any> ? R : never;

// 1. No args -> all fields required, no unrequested includes
{
  const op = invoiceQuery();
  type Row = RowOf<typeof op>;
  const assertRow = (row: Row) => {
    const _id: InvoiceId = row.id;
    const _number: string | null = row.number;
    // @ts-expect-error rows was not included
    const _rows = row.rows;
    // @ts-expect-error customer was not included
    const _customer = row.customer;
    return [_id, _number, _rows, _customer];
  };
  void assertRow;
}

// 2. Empty object / filters-only -> all fields required, no unrequested includes
{
  const opEmpty = invoiceQuery({});
  const opFilters = invoiceQuery({
    filters: {
      number: "INV-1",
      deletedAt: null,
      number__startsWith: "INV-",
      or: [{ number__isNull: true }, { number: "INV-2" }],
    },
  });
  const assertRow = (row: RowOf<typeof opEmpty> & RowOf<typeof opFilters>) => {
    const _id: InvoiceId = row.id;
    const _number: string | null = row.number;
    // @ts-expect-error rows was not included
    const _rows = row.rows;
    // @ts-expect-error customer was not included
    const _customer = row.customer;
    return [_id, _number, _rows, _customer];
  };
  void assertRow;
}

// 3. Literal select -> narrows fields, no unrequested includes
{
  const op = invoiceQuery({ select: ["id", "number"] });
  type Row = RowOf<typeof op>;
  const assertRow = (row: Row) => {
    const _id: InvoiceId = row.id;
    const _number: string | null = row.number;
    // @ts-expect-error totalAmount was not selected
    const _total = row.totalAmount;
    // @ts-expect-error rows was not included
    const _rows = row.rows;
    return [_id, _number, _total, _rows];
  };
  void assertRow;
}

// 4. Include-only (no select) -> all invoice fields required, included relation narrowed
{
  const op = invoiceQuery({
    include: {
      rows: {
        select: ["id", "description"],
      },
    },
  });
  type Row = RowOf<typeof op>;
  const assertRow = (row: Row) => {
    const _id: InvoiceId = row.id;
    const _number: string | null = row.number;
    const _rowId: InvoiceRowId = row.rows[0]!.id;
    const _rowDesc: string | null = row.rows[0]!.description;
    // @ts-expect-error unitPrice was not selected on rows
    const _rowPrice = row.rows[0]!.unitPrice;
    // @ts-expect-error customer was not included
    const _customer = row.customer;
    return [_id, _number, _rowId, _rowDesc, _rowPrice, _customer];
  };
  void assertRow;
}

// 5. Literal select + include -> narrows both parent and child
{
  const op = invoiceQuery({
    select: ["id"],
    include: {
      rows: {
        select: ["id", "description"],
      },
    },
  });
  type Row = RowOf<typeof op>;
  const assertRow = (row: Row) => {
    const _id: InvoiceId = row.id;
    const _rowId: InvoiceRowId = row.rows[0]!.id;
    // @ts-expect-error number was not selected
    const _number = row.number;
    // @ts-expect-error unitPrice was not selected on rows
    const _rowPrice = row.rows[0]!.unitPrice;
    return [_id, _rowId, _number, _rowPrice];
  };
  void assertRow;
}

// 6. Explicit nulls -> all fields required, no includes
{
  const op = invoiceQuery({ select: null, include: null });
  type Row = RowOf<typeof op>;
  const assertRow = (row: Row) => {
    const _id: InvoiceId = row.id;
    // @ts-expect-error rows was not included
    const _rows = row.rows;
    return [_id, _rows];
  };
  void assertRow;
}

// 7. Wide InvoiceQuery variable -> partial fields + optional includes remain accessible
{
  const run = (wideQuery: InvoiceQuery) => {
    const op = invoiceQuery(wideQuery);
    type Row = RowOf<typeof op>;
    return (row: Row) => {
      const _id: InvoiceId | undefined = row.id;
      const _rows = row.rows;
      const _customer = row.customer;
      return [_id, _rows, _customer];
    };
  };
  void run;
}

// 8. Dynamic wide select array -> partial fields, no unrequested includes
{
  const run = (cols: InvoiceField[]) => {
    const op = invoiceQuery({ select: cols });
    type Row = RowOf<typeof op>;
    return (row: Row) => {
      const _id: InvoiceId | undefined = row.id;
      // @ts-expect-error rows was not included
      const _rows = row.rows;
      return [_id, _rows];
    };
  };
  void run;
}

// 9. Excess property checking at top level, inside include, and inside nested queries
{
  const _check = () => {
    invoiceQuery({
      // @ts-expect-error typo: filter instead of filters
      filter: {},
    });
    invoiceQuery({
      include: {
        // @ts-expect-error typo: row instead of rows
        row: {},
      },
    });
    invoiceQuery({
      include: {
        rows: {
          // @ts-expect-error typo: filter instead of filters
          filter: {},
        },
      },
    });
    invoiceQuery({
      filters: {
        // @ts-expect-error nested operator object is not valid on flat filter
        number: { eq: "INV-1" },
      },
    });
    invoiceQuery({
      filters: {
        // @ts-expect-error __eq is omitted in favor of bare field
        number__eq: "INV-1",
      },
    });
    invoiceQuery({
      filters: {
        // @ts-expect-error InvoiceRow fields must not leak onto InvoiceFilter
        rowId: "00000000-0000-0000-0000-000000000000",
      },
    });
  };
  void _check;
}
