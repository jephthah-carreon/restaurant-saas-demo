using System.Security.Cryptography;
using Demo.Platform.Ordering;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Demo.Data.Configurations;

internal sealed class CustomerConfiguration : IEntityTypeConfiguration<Customer>
{
    public void Configure(EntityTypeBuilder<Customer> builder)
    {
        builder.ToTable(nameof(Customer), Schemas.App, table =>
            table.HasCheckConstraint("CK_Customer_OrderCount", "[OrderCount] >= 0"));

        builder.Property(customer => customer.Name).HasMaxLength(Customer.MaxNameLength);
        builder.Property(customer => customer.Email).HasMaxLength(Customer.MaxEmailLength);
        builder.Property(customer => customer.EmailHash).HasMaxLength(SHA256.HashSizeInBytes).IsFixedLength();
        builder.Property(customer => customer.Phone).HasMaxLength(Customer.MaxPhoneLength);
        builder.HasIndex(customer => new { customer.TenantId, customer.EmailHash }).IsUnique().HasFilter("[EmailHash] IS NOT NULL");
        // The list of customers goes by who ordered last.
        builder.HasIndex(customer => new { customer.TenantId, customer.LastOrderAtUtc, customer.Id }).IsCreatedOnline();
    }
}
