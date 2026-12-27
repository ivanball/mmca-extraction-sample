using Microsoft.EntityFrameworkCore.Metadata;
using MMCA.Common.Infrastructure.Persistence.Conversions;
using MMCA.Common.Infrastructure.Persistence.DataSources;
using MMCA.Common.Infrastructure.Persistence.DbContexts.Design;
using Contoso.Support.Orders.Domain.Orders;
using Contoso.Support.Orders.Shared.Orders;

namespace Contoso.Support.Architecture.Tests.Persistence;

/// <summary>
/// Pins the status column across the move from the wire enum to the domain enumeration
/// <see cref="OrderLifecycle"/>: the column stays a 32-character string holding the member NAME, so
/// existing rows load unchanged and no migration is needed. The framework's other enumeration
/// converter stores the integer value instead, which would be a column type change with a data
/// rewrite.
/// <para>
/// The model is built the way <c>dotnet ef</c> builds it, through the same
/// <see cref="DesignTimeDbContextHelper"/> entry point the migrations project's design-time factory
/// uses. No database is involved: only the model is read, and no connection is ever made.
/// </para>
/// </summary>
public sealed class OrderStatusColumnTests
{
    /// <summary>A placeholder: the model is built offline, so no connection is ever made.</summary>
    private const string DesignTimeConnection = "unused";

    private readonly IModel _model = BuildModel();

    [Fact]
    public void Status_ProviderTypeIsString_MaxLength32()
    {
        var status = StatusProperty();

        status.GetValueConverter()!.ProviderClrType.Should().Be<string>(
            "the column holds the member name, as it did when the property was the enum");
        status.GetMaxLength().Should().Be(32);
        status.IsNullable.Should().BeFalse();
    }

    [Fact]
    public void Status_UsesEnumerationNameValueConverter()
    {
        var converter = StatusProperty().GetValueConverter();

        converter.Should().BeOfType<EnumerationNameValueConverter<OrderLifecycle>>(
            "the int converter would change the column type and rewrite every stored row");
        converter.ConvertToProvider(OrderLifecycle.Resolved).Should().Be("Resolved");
        converter.ConvertFromProvider("InProgress").Should().Be(OrderLifecycle.InProgress);
    }

    [Fact]
    public void Status_UnknownStoredName_ThrowsNamingTheValue()
    {
        var converter = StatusProperty().GetValueConverter()!;

        // A name no member declares can only reach the column from outside EF (a manual script, a
        // member removed after rows were written). The read fails there, naming the value, rather
        // than loading a order whose status is a null member.
        var read = () => converter.ConvertFromProvider("Escalated");

        read.Should().Throw<InvalidOperationException>().WithMessage("*Escalated*");
    }

    private IProperty StatusProperty() =>
        _model.FindEntityType(typeof(Order))!.FindProperty(nameof(Order.Status))!;

    /// <summary>
    /// Builds the module's finalized model with the settings <c>DeleteBehaviorConventionTests</c>
    /// uses, plus the identifier assembly the host registers, so the model builds whichever optional
    /// axes the module carries.
    /// </summary>
    /// <returns>The finalized EF model.</returns>
    private static IModel BuildModel()
    {
        using var context = DesignTimeDbContextHelper.CreateSqlServer([], options =>
        {
            options.DataSourceName = "Orders";
            options.ConnectionStrings = new ConnectionStringSettings { SQLServerConnectionString = DesignTimeConnection };
            options.DataSources["Orders"] = new DataSourceEntrySettings { SQLServerConnectionString = DesignTimeConnection };
            options.EnableAuditTrail = true;
            options.EnableScheduler = true;
            options.AddConfigurationAssembly(typeof(Contoso.Support.Orders.Infrastructure.AssemblyReference).Assembly);
            options.AddStronglyTypedIdAssembly(typeof(OrderDTO).Assembly);
        });

        return context.Model;
    }
}
