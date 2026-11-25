using InvoiceService.Models;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace InvoiceService.Models.Configurations;

internal sealed class InvoiceRowConfiguration : IEntityTypeConfiguration<InvoiceRow>
{
    public void Configure(EntityTypeBuilder<InvoiceRow> builder)
    {
        builder.HasKey(x => x.Id);
        builder.Property(x => x.Id).HasDefaultValueSql("uuidv7()");
        builder.Property(x => x.Quantity).HasPrecision(12, 3);

        // Amounts are computed by the invoice_row_amounts trigger, so EF reads
        // them back instead of writing application-supplied values.
        builder.Property(x => x.NetAmount).ValueGeneratedOnAddOrUpdate();
        builder.Property(x => x.TaxAmount).ValueGeneratedOnAddOrUpdate();
        builder.Property(x => x.TotalAmount).ValueGeneratedOnAddOrUpdate();

        builder.Property(x => x.CreatedAt).HasDefaultValueSql("now()");
        builder.Property(x => x.UpdatedAt).HasDefaultValueSql("now()");
        builder.Property(x => x.Version).HasDefaultValue(0L);

        // invoice_row_invoice_id_idx
        builder.HasIndex(x => x.InvoiceId);
    }
}
