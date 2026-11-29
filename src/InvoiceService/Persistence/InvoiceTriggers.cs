namespace InvoiceService.Persistence;

/// <summary>
/// Trigger functions from the <c>invoice</c> schema. EF Core does not model
/// triggers, so <c>AddInvoiceService</c> registers this SQL as a
/// <c>Common.Persistence.ISchemaScript</c> and the host runs it through
/// <c>SchemaCreationService</c> after the tables are created. Amounts, totals,
/// timestamps and <c>version</c> are maintained by these triggers.
/// </summary>
internal static class InvoiceTriggers
{
    public const string CreateSql = """
        create or replace function invoice_row_amounts() returns trigger language plpgsql as $$
        begin
            new."NetAmount" := round(coalesce(new."Quantity", 0) * coalesce(new."UnitPrice", 0), 2);
            new."TaxAmount" := round(new."NetAmount" * coalesce(new."TaxRate", 0), 2);
            new."TotalAmount" := new."NetAmount" + new."TaxAmount";
            return new;
        end;
        $$;

        create or replace function invoice_row_totals() returns trigger language plpgsql as $$
        begin
            if tg_op = 'DELETE' then
                update "Invoices" set "UpdatedAt" = now(), "Version" = "Version" + 1
                where "Id" = old."InvoiceId" and "TenantId" = old."TenantId";
                return old;
            end if;

            update "Invoices" set "UpdatedAt" = now(), "Version" = "Version" + 1
            where "Id" = new."InvoiceId" and "TenantId" = new."TenantId";

            if tg_op = 'UPDATE'
                and (old."InvoiceId", old."TenantId") is distinct from (new."InvoiceId", new."TenantId")
            then
                update "Invoices" set "UpdatedAt" = now(), "Version" = "Version" + 1
                where "Id" = old."InvoiceId" and "TenantId" = old."TenantId";
            end if;

            return new;
        end;
        $$;

        create or replace function invoice_totals() returns trigger language plpgsql as $$
        begin
            new."NetAmount" := coalesce((
                select sum("NetAmount") from "InvoiceRows"
                where "InvoiceId" = new."Id" and "TenantId" = new."TenantId"
            ), 0);
            new."TaxAmount" := coalesce((
                select sum("TaxAmount") from "InvoiceRows"
                where "InvoiceId" = new."Id" and "TenantId" = new."TenantId"
            ), 0);
            return new;
        end;
        $$;

        create or replace function invoice_sent_row_amounts() returns trigger language plpgsql as $$
        begin
            new."NetAmount" := round(new."Quantity" * new."UnitPrice", 2);
            new."TaxAmount" := round(new."NetAmount" * new."TaxRate", 2);
            new."TotalAmount" := new."NetAmount" + new."TaxAmount";
            return new;
        end;
        $$;

        create or replace trigger invoice_totals
        before insert or update on "Invoices"
        for each row
        execute function invoice_totals();

        create or replace trigger invoice_row_amounts
        before insert or update on "InvoiceRows"
        for each row
        execute function invoice_row_amounts();

        create or replace trigger invoice_row_totals
        after insert or update or delete on "InvoiceRows"
        for each row
        execute function invoice_row_totals();

        create or replace trigger invoice_sent_row_amounts
        before insert or update on "InvoiceRowSents"
        for each row
        execute function invoice_sent_row_amounts();
        """;
}
