using AwesomeAssertions;
using MMCA.Common.Domain.Enums;
using Contoso.Support.Orders.Domain.Orders;
using Contoso.Support.Orders.Domain.Orders.DomainEvents;
using Contoso.Support.Orders.Shared.Orders;

namespace Contoso.Support.Orders.Domain.Tests.Orders;

public class OrderTests
{
    [Fact]
    public void Create_WithValidData_ReturnsSuccess()
    {
        var result = Order.Create(id: null, "Cannot log in", "The login page returns a 500.", requesterUserId: 42);

        result.IsSuccess.Should().BeTrue();
        result.Value!.Title.Should().Be("Cannot log in");
        result.Value.Status.Should().Be(OrderLifecycle.Open);
        result.Value.RequesterUserId.Should().Be(42);
    }

    [Fact]
    public void Create_DoesNotRaiseDomainEvent_CreationIsSignalledByIntegrationEvent()
    {
        var result = Order.Create(id: null, "Title", "Description", requesterUserId: 1);

        result.IsSuccess.Should().BeTrue();
        // The aggregate omits an "Added" domain event because the Id is DB-generated; the create
        // handler publishes OrderOpenedIntegrationEvent (with the real id) after commit instead.
        result.Value!.DomainEvents.Should().BeEmpty();
    }

    [Fact]
    public void Create_WithEmptyTitle_ReturnsFailure()
    {
        var result = Order.Create(id: null, "   ", "Description", requesterUserId: 1);

        result.IsFailure.Should().BeTrue();
        result.Errors.Should().Contain(e => e.Code == "Order.Title.Empty");
    }

    [Fact]
    public void AddComment_OnOpenOrder_AddsCommentAndRaisesEvent()
    {
        var order = CreateOpenOrder();

        var result = order.AddComment(id: null, "Looking into it.", authorUserId: 7);

        result.IsSuccess.Should().BeTrue();
        order.Comments.Should().ContainSingle();
        order.DomainEvents.OfType<OrderChanged>()
            .Should().Contain(e => e.State == DomainEntityState.Updated);
    }

    [Fact]
    public void AddComment_OnClosedOrder_ReturnsFailure()
    {
        var order = CreateOpenOrder();
        order.ChangeStatus(OrderLifecycle.Closed);

        var result = order.AddComment(id: null, "Late comment", authorUserId: 7);

        result.IsFailure.Should().BeTrue();
        result.Errors.Should().Contain(e => e.Code == "Order.Closed");
    }

    [Fact]
    public void ChangeStatus_UpdatesStatus()
    {
        var order = CreateOpenOrder();

        var result = order.ChangeStatus(OrderLifecycle.Resolved);

        result.IsSuccess.Should().BeTrue();
        order.Status.Should().Be(OrderLifecycle.Resolved);
    }

    [Fact]
    public void Delete_SoftDeletesOrderAndCascadesToComments()
    {
        var order = CreateOpenOrder();
        order.AddComment(id: null, "A comment", authorUserId: 7);

        var result = order.Delete();

        result.IsSuccess.Should().BeTrue();
        order.IsDeleted.Should().BeTrue();
        order.Comments.Should().OnlyContain(c => c.IsDeleted);
    }

    [Fact]
    public void UpdateDetails_WithValidData_UpdatesTheEditableFields()
    {
        var order = CreateOpenOrder();

        var result = order.UpdateDetails("New title", "New description");

        result.IsSuccess.Should().BeTrue();
        order.Title.Should().Be("New title");
        order.Description.Should().Be("New description");
    }

    [Fact]
    public void UpdateDetails_WithEmptyTitle_ReturnsFailure()
    {
        var order = CreateOpenOrder();

        var result = order.UpdateDetails("   ", "New description");

        result.IsFailure.Should().BeTrue();
        result.Errors.Should().Contain(e => e.Code == "Order.Title.Empty");
    }

    [Fact]
    public void EditComment_UpdatesBody()
    {
        var order = CreateOpenOrder();
        var comment = order.AddComment(id: null, "Original", authorUserId: 7).Value!;

        var result = order.EditComment(comment.Id, "Edited");

        result.IsSuccess.Should().BeTrue();
        comment.Body.Should().Be("Edited");
    }

    [Fact]
    public void EditComment_UnknownId_ReturnsFailure()
    {
        var order = CreateOpenOrder();

        var result = order.EditComment(commentId: OrderCommentId.From(999), "Edited");

        result.IsFailure.Should().BeTrue();
    }

    [Fact]
    public void EditComment_OnClosedOrder_ReturnsFailure()
    {
        var order = CreateOpenOrder();
        var comment = order.AddComment(id: null, "Original", authorUserId: 7).Value!;
        order.ChangeStatus(OrderLifecycle.Closed);

        var result = order.EditComment(comment.Id, "Edited");

        result.IsFailure.Should().BeTrue();
        result.Errors.Should().Contain(e => e.Code == "Order.Closed");
    }

    [Fact]
    public void RemoveComment_OnClosedOrder_ReturnsFailure()
    {
        var order = CreateOpenOrder();
        var comment = order.AddComment(id: null, "To remove", authorUserId: 7).Value!;
        order.ChangeStatus(OrderLifecycle.Closed);

        var result = order.RemoveComment(comment.Id);

        result.IsFailure.Should().BeTrue();
        result.Errors.Should().Contain(e => e.Code == "Order.Closed");
    }

    [Fact]
    public void RemoveComment_SoftDeletesComment()
    {
        var order = CreateOpenOrder();
        var comment = order.AddComment(id: null, "To remove", authorUserId: 7).Value!;

        var result = order.RemoveComment(comment.Id);

        result.IsSuccess.Should().BeTrue();
        comment.IsDeleted.Should().BeTrue();
    }

    private static Order CreateOpenOrder() =>
        Order.Create(id: null, "Title", "Description", requesterUserId: 1).Value!;
}
