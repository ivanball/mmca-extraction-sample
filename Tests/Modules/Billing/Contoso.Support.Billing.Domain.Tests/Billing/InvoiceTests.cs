using AwesomeAssertions;
using MMCA.Common.Domain.Enums;
using Contoso.Support.Billing.Domain.Billing;
using Contoso.Support.Billing.Domain.Billing.DomainEvents;
using Contoso.Support.Billing.Shared.Billing;

namespace Contoso.Support.Billing.Domain.Tests.Billing;

public class InvoiceTests
{
    [Fact]
    public void Create_WithValidData_ReturnsSuccess()
    {
        var result = Invoice.Create(id: null, "Cannot log in", "The login page returns a 500.", requesterUserId: 42);

        result.IsSuccess.Should().BeTrue();
        result.Value!.Title.Should().Be("Cannot log in");
        result.Value.Status.Should().Be(InvoiceLifecycle.Open);
        result.Value.RequesterUserId.Should().Be(42);
    }

    [Fact]
    public void Create_DoesNotRaiseDomainEvent_CreationIsSignalledByIntegrationEvent()
    {
        var result = Invoice.Create(id: null, "Title", "Description", requesterUserId: 1);

        result.IsSuccess.Should().BeTrue();
        // The aggregate omits an "Added" domain event because the Id is DB-generated; the create
        // handler publishes InvoiceOpenedIntegrationEvent (with the real id) after commit instead.
        result.Value!.DomainEvents.Should().BeEmpty();
    }

    [Fact]
    public void Create_WithEmptyTitle_ReturnsFailure()
    {
        var result = Invoice.Create(id: null, "   ", "Description", requesterUserId: 1);

        result.IsFailure.Should().BeTrue();
        result.Errors.Should().Contain(e => e.Code == "Invoice.Title.Empty");
    }

    [Fact]
    public void AddComment_OnOpenInvoice_AddsCommentAndRaisesEvent()
    {
        var invoice = CreateOpenInvoice();

        var result = invoice.AddComment(id: null, "Looking into it.", authorUserId: 7);

        result.IsSuccess.Should().BeTrue();
        invoice.Comments.Should().ContainSingle();
        invoice.DomainEvents.OfType<InvoiceChanged>()
            .Should().Contain(e => e.State == DomainEntityState.Updated);
    }

    [Fact]
    public void AddComment_OnClosedInvoice_ReturnsFailure()
    {
        var invoice = CreateOpenInvoice();
        invoice.ChangeStatus(InvoiceLifecycle.Closed);

        var result = invoice.AddComment(id: null, "Late comment", authorUserId: 7);

        result.IsFailure.Should().BeTrue();
        result.Errors.Should().Contain(e => e.Code == "Invoice.Closed");
    }

    [Fact]
    public void ChangeStatus_UpdatesStatus()
    {
        var invoice = CreateOpenInvoice();

        var result = invoice.ChangeStatus(InvoiceLifecycle.Resolved);

        result.IsSuccess.Should().BeTrue();
        invoice.Status.Should().Be(InvoiceLifecycle.Resolved);
    }

    [Fact]
    public void Delete_SoftDeletesInvoiceAndCascadesToComments()
    {
        var invoice = CreateOpenInvoice();
        invoice.AddComment(id: null, "A comment", authorUserId: 7);

        var result = invoice.Delete();

        result.IsSuccess.Should().BeTrue();
        invoice.IsDeleted.Should().BeTrue();
        invoice.Comments.Should().OnlyContain(c => c.IsDeleted);
    }

    [Fact]
    public void UpdateDetails_WithValidData_UpdatesTheEditableFields()
    {
        var invoice = CreateOpenInvoice();

        var result = invoice.UpdateDetails("New title", "New description");

        result.IsSuccess.Should().BeTrue();
        invoice.Title.Should().Be("New title");
        invoice.Description.Should().Be("New description");
    }

    [Fact]
    public void UpdateDetails_WithEmptyTitle_ReturnsFailure()
    {
        var invoice = CreateOpenInvoice();

        var result = invoice.UpdateDetails("   ", "New description");

        result.IsFailure.Should().BeTrue();
        result.Errors.Should().Contain(e => e.Code == "Invoice.Title.Empty");
    }

    [Fact]
    public void EditComment_UpdatesBody()
    {
        var invoice = CreateOpenInvoice();
        var comment = invoice.AddComment(id: null, "Original", authorUserId: 7).Value!;

        var result = invoice.EditComment(comment.Id, "Edited");

        result.IsSuccess.Should().BeTrue();
        comment.Body.Should().Be("Edited");
    }

    [Fact]
    public void EditComment_UnknownId_ReturnsFailure()
    {
        var invoice = CreateOpenInvoice();

        var result = invoice.EditComment(commentId: InvoiceCommentId.From(999), "Edited");

        result.IsFailure.Should().BeTrue();
    }

    [Fact]
    public void EditComment_OnClosedInvoice_ReturnsFailure()
    {
        var invoice = CreateOpenInvoice();
        var comment = invoice.AddComment(id: null, "Original", authorUserId: 7).Value!;
        invoice.ChangeStatus(InvoiceLifecycle.Closed);

        var result = invoice.EditComment(comment.Id, "Edited");

        result.IsFailure.Should().BeTrue();
        result.Errors.Should().Contain(e => e.Code == "Invoice.Closed");
    }

    [Fact]
    public void RemoveComment_OnClosedInvoice_ReturnsFailure()
    {
        var invoice = CreateOpenInvoice();
        var comment = invoice.AddComment(id: null, "To remove", authorUserId: 7).Value!;
        invoice.ChangeStatus(InvoiceLifecycle.Closed);

        var result = invoice.RemoveComment(comment.Id);

        result.IsFailure.Should().BeTrue();
        result.Errors.Should().Contain(e => e.Code == "Invoice.Closed");
    }

    [Fact]
    public void RemoveComment_SoftDeletesComment()
    {
        var invoice = CreateOpenInvoice();
        var comment = invoice.AddComment(id: null, "To remove", authorUserId: 7).Value!;

        var result = invoice.RemoveComment(comment.Id);

        result.IsSuccess.Should().BeTrue();
        comment.IsDeleted.Should().BeTrue();
    }

    private static Invoice CreateOpenInvoice() =>
        Invoice.Create(id: null, "Title", "Description", requesterUserId: 1).Value!;
}
