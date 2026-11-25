namespace InvoiceService.Persistence;

/// <summary>
/// Trigger functions from the <c>invoice</c> schema. EF Core does not model
/// triggers, so they must be installed after the tables are created. Amounts,
/// totals, timestamps and <c>version</c> are maintained by these triggers.
/// </summary>
public static class InvoiceTriggers
{
    public const string CreateSql = """
        create or replace function invoice_row_amounts() returns trigger language plpgsql as $$
        begin
            new.net_amount := round(coalesce(new.quantity, 0) * coalesce(new.unit_price, 0), 2);
            new.tax_amount := round(new.net_amount * coalesce(new.tax_rate, 0), 2);
            new.total_amount := new.net_amount + new.tax_amount;
            return new;
        end;
        $$;

        create or replace function invoice_row_totals() returns trigger language plpgsql as $$
        begin
            if tg_op = 'DELETE' then
                update invoice set updated_at = now(), version = version + 1
                where id = old.invoice_id and tenant_id = old.tenant_id;
                return old;
            end if;

            update invoice set updated_at = now(), version = version + 1
            where id = new.invoice_id and tenant_id = new.tenant_id;

            if tg_op = 'UPDATE'
                and (old.invoice_id, old.tenant_id) is distinct from (new.invoice_id, new.tenant_id)
            then
                update invoice set updated_at = now(), version = version + 1
                where id = old.invoice_id and tenant_id = old.tenant_id;
            end if;

            return new;
        end;
        $$;

        create or replace function invoice_totals() returns trigger language plpgsql as $$
        begin
            new.net_amount := coalesce((
                select sum(net_amount) from invoice_row
                where invoice_id = new.id and tenant_id = new.tenant_id
            ), 0);
            new.tax_amount := coalesce((
                select sum(tax_amount) from invoice_row
                where invoice_id = new.id and tenant_id = new.tenant_id
            ), 0);
            return new;
        end;
        $$;

        create or replace trigger invoice_totals
        before insert or update on invoice
        for each row
        execute function invoice_totals();

        create or replace trigger invoice_row_amounts
        before insert or update on invoice_row
        for each row
        execute function invoice_row_amounts();

        create or replace trigger invoice_row_totals
        after insert or update or delete on invoice_row
        for each row
        execute function invoice_row_totals();
        """;
}
