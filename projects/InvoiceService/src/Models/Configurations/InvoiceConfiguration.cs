using InvoiceService.Models;
using InvoiceService.Primitives;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace InvoiceService.Models.Configurations;

internal sealed class InvoiceConfiguration : IEntityTypeConfiguration<Invoice>
{
    public void Configure(EntityTypeBuilder<Invoice> builder)
    {
        builder.HasKey(x => x.Id);
        builder.Property(x => x.Id).HasDefaultValueSql("uuidv7()");
        builder.Property(x => x.NetAmount).HasDefaultValue(Money.Zero);
        builder.Property(x => x.TaxAmount).HasDefaultValue(Money.Zero);
        builder.Property(x => x.TotalAmount)
            .HasComputedColumnSql("\"NetAmount\" + \"TaxAmount\"", stored: false);
        builder.Property(x => x.CreatedAt).HasDefaultValueSql("now()");
        builder.Property(x => x.UpdatedAt).HasDefaultValueSql("now()");
        builder.Property(x => x.Version)
            .HasDefaultValue(0L)
            .IsConcurrencyToken();

        // invoice_tenant_id_id_key
        builder.HasIndex(x => new { x.TenantId, x.Id }).IsUnique();

        // invoice_number_key (PostgreSQL unique constraints allow multiple NULLs)
        builder.HasIndex(x => x.Number).IsUnique();

        // invoice_customer_id_idx
        builder.HasIndex(x => x.CustomerId);

        // invoice_tenant_id_fkey
        builder.HasOne(x => x.Tenant)
            .WithMany()
            .HasForeignKey(x => x.TenantId)
            .OnDelete(DeleteBehavior.NoAction);

        // invoice_tenant_id_customer_id_fkey -> customer (tenant_id, id)
        builder.HasOne(x => x.Customer)
            .WithMany()
            .HasForeignKey(x => new { x.TenantId, x.CustomerId })
            .HasPrincipalKey(x => new { x.TenantId, x.Id })
            .OnDelete(DeleteBehavior.NoAction);

        // invoice_tenant_id_seller_id_fkey -> seller (tenant_id, id)
        builder.HasOne(x => x.Seller)
            .WithMany()
            .HasForeignKey(x => new { x.TenantId, x.SellerId })
            .HasPrincipalKey(x => new { x.TenantId, x.Id })
            .OnDelete(DeleteBehavior.NoAction);

        // invoice_row_tenant_id_invoice_id_fkey, ON DELETE CASCADE
        builder.HasMany(x => x.Rows)
            .WithOne()
            .HasForeignKey(x => new { x.TenantId, x.InvoiceId })
            .HasPrincipalKey(x => new { x.TenantId, x.Id })
            .OnDelete(DeleteBehavior.Cascade);
    }
}
