using Microsoft.EntityFrameworkCore.Metadata.Builders;
using MMCA.Common.Infrastructure.Persistence.Configuration.EntityTypeConfiguration;
using Contoso.Support.Orders.Domain.Orders;
using Contoso.Support.Orders.Shared.Orders;

namespace Contoso.Support.Orders.Infrastructure.Persistence.EntityConfiguration;

/// <summary>
/// EF Core configuration for the <see cref="OrderComment"/> child entity. The parent
/// <see cref="OrderConfiguration"/> owns the relationship; this configures the comment's own columns.
/// </summary>
internal sealed class OrderCommentConfiguration
    : EntityTypeConfigurationSQLServer<OrderComment, OrderCommentId>
{
    public override void Configure(EntityTypeBuilder<OrderComment> builder)
    {
        base.Configure(builder);

        builder.Property(p => p.Body)
            .HasMaxLength(OrderInvariants.CommentBodyMaxLength)
            .IsRequired();

        builder.Property(p => p.AuthorUserId)
            .IsRequired();
    }
}
