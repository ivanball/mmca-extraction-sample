using Microsoft.EntityFrameworkCore.Metadata.Builders;
using MMCA.Common.Infrastructure.Persistence.Configuration.EntityTypeConfiguration;
using Contoso.Support.Billing.Domain.Billing;
using Contoso.Support.Billing.Shared.Billing;

namespace Contoso.Support.Billing.Infrastructure.Persistence.EntityConfiguration;

/// <summary>
/// EF Core configuration for the <see cref="InvoiceComment"/> child entity. The parent
/// <see cref="InvoiceConfiguration"/> owns the relationship; this configures the comment's own columns.
/// </summary>
internal sealed class InvoiceCommentConfiguration
    : EntityTypeConfigurationSQLServer<InvoiceComment, InvoiceCommentId>
{
    public override void Configure(EntityTypeBuilder<InvoiceComment> builder)
    {
        base.Configure(builder);

        builder.Property(p => p.Body)
            .HasMaxLength(InvoiceInvariants.CommentBodyMaxLength)
            .IsRequired();

        builder.Property(p => p.AuthorUserId)
            .IsRequired();
    }
}
