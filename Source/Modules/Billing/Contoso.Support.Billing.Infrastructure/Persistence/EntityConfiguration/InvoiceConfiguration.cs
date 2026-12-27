// One call below (a navigation access mode) reaches into this namespace; every other call is an
// instance method on a builder from Metadata.Builders.
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
// The filtered index below is engine-aware: DataSource names the engine, and HasSoftDeleteFilter
// lives one namespace above the configuration bases.
using MMCA.Common.Application.Interfaces.Infrastructure.Persistence;
using MMCA.Common.Infrastructure.Persistence.Configuration;
using MMCA.Common.Infrastructure.Persistence.Configuration.EntityTypeConfiguration;
using MMCA.Common.Infrastructure.Persistence.Conversions;
using Contoso.Support.Billing.Domain.Billing;

namespace Contoso.Support.Billing.Infrastructure.Persistence.EntityConfiguration;

/// <summary>
/// EF Core configuration for the <see cref="Invoice"/> aggregate. <c>base.Configure</c> wires the Id,
/// soft-delete flag + query filter, audit fields, and concurrency token from the framework base.
/// </summary>
internal sealed class InvoiceConfiguration : EntityTypeConfigurationSQLServer<Invoice, InvoiceIdentifierType>
{
    public override void Configure(EntityTypeBuilder<Invoice> builder)
    {
        base.Configure(builder);

        builder.Property(p => p.Title)
            .HasMaxLength(InvoiceInvariants.TitleMaxLength)
            .IsRequired();

        builder.Property(p => p.Description)
            .HasMaxLength(InvoiceInvariants.DescriptionMaxLength)
            .IsRequired();

        // Stored as the member NAME, the text the column held when the property was the wire enum,
        // so the domain enumeration changes neither the column type nor any stored value.
        builder.Property(p => p.Status)
            .HasConversion(new EnumerationNameValueConverter<InvoiceLifecycle>())
            .HasMaxLength(32)
            .IsRequired();

        builder.Property(p => p.RequesterUserId)
            .IsRequired();

        // Filtered on live rows only: soft-deleted rows are hidden by the global query filter but
        // still occupy index pages. HasSoftDeleteFilter rather than a HasFilter literal because the
        // predicate is not the same string on every engine: the column is quoted the provider's way,
        // and on PostgreSQL the flag is a real boolean, so comparing it with 0 is a type error the
        // server refuses at CREATE INDEX. The engine argument is the same token the configuration
        // base carries, so scaffolding rewrites both together.
        builder.HasIndex(p => p.RequesterUserId)
            .HasSoftDeleteFilter(DataSource.SQLServer);

        builder.HasMany(p => p.Comments)
            .WithOne(c => c.Invoice)
            .HasForeignKey(c => c.InvoiceId)
            .IsRequired();

        // The child collection is a read-only wrapper over a backing field, so EF must read and
        // materialize through the field rather than the property.
        builder.Navigation(p => p.Comments)
            .UsePropertyAccessMode(PropertyAccessMode.Field);
    }
}
