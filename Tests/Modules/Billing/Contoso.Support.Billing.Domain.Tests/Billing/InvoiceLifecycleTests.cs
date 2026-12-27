using AwesomeAssertions;
using Contoso.Support.Billing.Domain.Billing;
using Contoso.Support.Billing.Shared.Billing;

namespace Contoso.Support.Billing.Domain.Tests.Billing;

/// <summary>
/// Pins the aggregate's status enumeration against the wire enum it sits behind. The API keeps
/// sending and accepting <see cref="InvoiceStatus"/> numbers, and the column keeps holding the member
/// name, so <see cref="InvoiceLifecycle"/> must carry exactly the enum's values AND names: a member
/// whose value drifts changes the wire, and one whose name drifts orphans every stored row.
/// </summary>
public sealed class InvoiceLifecycleTests
{
    public static TheoryData<InvoiceStatus> ContractMembers => new(Enum.GetValues<InvoiceStatus>());

    [Theory]
    [MemberData(nameof(ContractMembers))]
    public void FromContract_ThenToContract_RoundTripsEveryMember_WithTheSameName(InvoiceStatus status)
    {
        var lifecycle = InvoiceLifecycle.FromContract(status);

        lifecycle.IsSuccess.Should().BeTrue();
        lifecycle.Value!.ToContract().Should().Be(status);
        lifecycle.Value.Name.Should().Be(Enum.GetName(status), "the stored column text is the member name, and rows written before the change hold the enum's names");
    }

    [Fact]
    public void FromContract_UnknownValue_FailsWithEnumerationUnknownValue()
    {
        var lifecycle = InvoiceLifecycle.FromContract((InvoiceStatus)7);

        lifecycle.IsFailure.Should().BeTrue();
        lifecycle.Errors.Should().Contain(e => e.Code == "Enumeration.UnknownValue");
    }

    // The behaviour lives on the enumeration and is named without the child collection, so a scaffold
    // with no children keeps it: a locked invoice takes no further activity, though its status can
    // still be changed.
    [Fact]
    public void IsLocked_IsTrueOnlyForClosed() =>
        InvoiceLifecycle.All.Where(member => member.IsLocked)
            .Should().ContainSingle()
            .Which.Should().Be(InvoiceLifecycle.Closed);

    [Fact]
    public void All_IsOrderedOpenInProgressResolvedClosed() =>
        InvoiceLifecycle.All.Should().Equal(
            InvoiceLifecycle.Open,
            InvoiceLifecycle.InProgress,
            InvoiceLifecycle.Resolved,
            InvoiceLifecycle.Closed);
}
