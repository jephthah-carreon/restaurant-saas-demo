using System.Linq.Expressions;
using Demo.Platform.Tenancy;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Demo.Data.Configurations;

/// <summary>Links between tenant-owned tables: each includes the tenant, so no row can point at another tenant's (D9.1 (2)).</summary>
internal static class TenantLinks
{
    private const string OrderId = "OrderId";

    /// <summary>Links each row to the <typeparamref name="TPrincipal"/> named by <paramref name="idProperty"/>.</summary>
    public static void BelongsTo<TRow, TPrincipal>(this EntityTypeBuilder<TRow> builder, string idProperty)
        where TRow : class, ITenantOwned
        where TPrincipal : class, ITenantOwned =>
        builder.HasOne<TPrincipal>().WithMany()
            .HasForeignKey(nameof(ITenantOwned.TenantId), idProperty)
            .HasPrincipalKey(nameof(ITenantOwned.TenantId), "Id")
            .OnDelete(DeleteBehavior.NoAction);

    /// <summary>Links a row to its own <paramref name="parts"/>, which name it by <paramref name="idProperty"/>.</summary>
    public static void Has<TRow, TPart>(
        this EntityTypeBuilder<TRow> builder, Expression<Func<TRow, IEnumerable<TPart>?>> parts, string idProperty)
        where TRow : class, ITenantOwned
        where TPart : class, ITenantOwned =>
        builder.HasMany(parts).WithOne()
            .HasForeignKey(nameof(ITenantOwned.TenantId), idProperty)
            .HasPrincipalKey(nameof(ITenantOwned.TenantId), "Id")
            .IsRequired()
            .OnDelete(DeleteBehavior.NoAction);

    /// <summary>Links a part of an order to another part, named by <paramref name="idProperty"/>, of the same order.</summary>
    public static void BelongsToInOrder<TRow, TPrincipal>(
        this EntityTypeBuilder<TRow> builder, string idProperty, Expression<Func<TRow, TPrincipal?>>? to = null)
        where TRow : class, ITenantOwned
        where TPrincipal : class, ITenantOwned =>
        (to is null ? builder.HasOne<TPrincipal>() : builder.HasOne(to)).WithMany()
            .HasForeignKey(nameof(ITenantOwned.TenantId), OrderId, idProperty)
            .HasPrincipalKey(nameof(ITenantOwned.TenantId), OrderId, "Id")
            .OnDelete(DeleteBehavior.NoAction);

    /// <summary>Links a part of an order to its own <paramref name="parts"/>, which belong to the same order.</summary>
    public static void HasInOrder<TRow, TPart>(
        this EntityTypeBuilder<TRow> builder, Expression<Func<TRow, IEnumerable<TPart>?>> parts, string idProperty)
        where TRow : class, ITenantOwned
        where TPart : class, ITenantOwned =>
        builder.HasMany(parts).WithOne()
            .HasForeignKey(nameof(ITenantOwned.TenantId), OrderId, idProperty)
            .HasPrincipalKey(nameof(ITenantOwned.TenantId), OrderId, "Id")
            .IsRequired()
            .OnDelete(DeleteBehavior.NoAction);
}
