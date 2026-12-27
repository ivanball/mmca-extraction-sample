using AwesomeAssertions;
using Contoso.Support.Orders.Domain.Orders;
using Contoso.Support.Orders.Shared.Orders;

namespace Contoso.Support.Orders.Domain.Tests.Orders;

/// <summary>
/// Pins the aggregate's status enumeration against the wire enum it sits behind. The API keeps
/// sending and accepting <see cref="OrderStatus"/> numbers, and the column keeps holding the member
/// name, so <see cref="OrderLifecycle"/> must carry exactly the enum's values AND names: a member
/// whose value drifts changes the wire, and one whose name drifts orphans every stored row.
/// </summary>
public sealed class OrderLifecycleTests
{
    public static TheoryData<OrderStatus> ContractMembers => new(Enum.GetValues<OrderStatus>());

    [Theory]
    [MemberData(nameof(ContractMembers))]
    public void FromContract_ThenToContract_RoundTripsEveryMember_WithTheSameName(OrderStatus status)
    {
        var lifecycle = OrderLifecycle.FromContract(status);

        lifecycle.IsSuccess.Should().BeTrue();
        lifecycle.Value!.ToContract().Should().Be(status);
        lifecycle.Value.Name.Should().Be(Enum.GetName(status), "the stored column text is the member name, and rows written before the change hold the enum's names");
    }

    [Fact]
    public void FromContract_UnknownValue_FailsWithEnumerationUnknownValue()
    {
        var lifecycle = OrderLifecycle.FromContract((OrderStatus)7);

        lifecycle.IsFailure.Should().BeTrue();
        lifecycle.Errors.Should().Contain(e => e.Code == "Enumeration.UnknownValue");
    }

    // The behaviour lives on the enumeration and is named without the child collection, so a scaffold
    // with no children keeps it: a locked order takes no further activity, though its status can
    // still be changed.
    [Fact]
    public void IsLocked_IsTrueOnlyForClosed() =>
        OrderLifecycle.All.Where(member => member.IsLocked)
            .Should().ContainSingle()
            .Which.Should().Be(OrderLifecycle.Closed);

    [Fact]
    public void All_IsOrderedOpenInProgressResolvedClosed() =>
        OrderLifecycle.All.Should().Equal(
            OrderLifecycle.Open,
            OrderLifecycle.InProgress,
            OrderLifecycle.Resolved,
            OrderLifecycle.Closed);
}
