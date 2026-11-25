using InvoiceService.Models;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace InvoiceService.Models.Configurations;

internal sealed class InvoiceRowConfiguration : IEntityTypeConfiguration<InvoiceRow>
{
    public void Configure(EntityTypeBuilder<InvoiceRow> builder)
    {
        builder.ToTable("invoice_row");

        builder.HasKey(x => x.Id);
        builder.Property(x => x.Id).HasColumnName("id").HasDefaultValueSql("uuidv7()");
        builder.Property(x => x.TenantId).HasColumnName("tenant_id");
        builder.Property(x => x.InvoiceId).HasColumnName("invoice_id");
        builder.Property(x => x.Description).HasColumnName("description");
        builder.Property(x => x.Quantity).HasColumnName("quantity").HasPrecision(12, 3);
        builder.Property(x => x.Unit).HasColumnName("unit");
        builder.Property(x => x.UnitPrice).HasColumnName("unit_price");
        builder.Property(x => x.TaxRate).HasColumnName("tax_rate");

        // Amounts are computed by the invoice_row_amounts trigger, so EF reads
        // them back instead of writing application-supplied values.
        builder.Property(x => x.NetAmount).HasColumnName("net_amount").ValueGeneratedOnAddOrUpdate();
        builder.Property(x => x.TaxAmount).HasColumnName("tax_amount").ValueGeneratedOnAddOrUpdate();
        builder.Property(x => x.TotalAmount).HasColumnName("total_amount").ValueGeneratedOnAddOrUpdate();

        builder.Property(x => x.CreatedAt).HasColumnName("created_at").HasDefaultValueSql("now()");
        builder.Property(x => x.UpdatedAt).HasColumnName("updated_at").HasDefaultValueSql("now()");
        builder.Property(x => x.Version).HasColumnName("version").HasDefaultValue(0L);

        // invoice_row_invoice_id_idx
        builder.HasIndex(x => x.InvoiceId);
    }
}
