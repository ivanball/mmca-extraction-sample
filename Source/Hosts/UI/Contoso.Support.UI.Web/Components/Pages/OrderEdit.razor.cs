using System.Globalization;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Authorization;
using Microsoft.Extensions.Localization;
using MMCA.Common.Shared.Abstractions;
using MMCA.Common.UI.Common;
using MMCA.Common.UI.Common.Interfaces;
using Contoso.Support.Orders.Shared.Orders;
using Contoso.Support.UI.Web.Services;
using MudBlazor;

namespace Contoso.Support.UI.Web.Components.Pages;

/// <summary>
/// The create-and-edit page of a order: <c>/orders/new</c> creates one, <c>/orders/{Id}/edit</c>
/// changes the details of an existing one. A save first checks the required fields on the page, then
/// sends the write; the API's answer decides what happens next.
/// <list type="bullet">
///   <item>Success navigates to the order's detail page.</item>
///   <item>A refused field (the API's validation or invariant message, translated by the module's
///   error resources) lands on the field it names, and the whole failure is toasted.</item>
///   <item>A stale edit (the API answers 412 because the row version this page read is no longer the
///   current one) shows an alert that offers to reload the order. The page never retries the write
///   with the newer version on its own, so nothing is overwritten silently.</item>
/// </list>
/// </summary>
public partial class OrderEdit
{
    private OrderDTO? _order;
    private string _title = string.Empty;
    private string _description = string.Empty;
    private bool _busy;
    private bool _conflict;
    private bool _loadFailed;

    // Validation state per field: the message the field shows, or null when it is valid. A rejected
    // save marks the control and puts focus on it rather than only raising a toast (WCAG 3.3.1 / 3.3.3).
    private MudTextField<string>? _titleField;
    private string? _titleError;

    private MudTextField<string>? _descriptionField;
    private string? _descriptionError;

    /// <summary>Gets or sets the order to edit, or <see langword="null"/> to create a new one.</summary>
    [Parameter] public int? Id { get; set; }

    /// <summary>Gets or sets the signed-in person, cascaded by the router (the requester of a new order).</summary>
    [CascadingParameter] private Task<AuthenticationState>? AuthenticationState { get; set; }

    [Inject] private SupportApiClient Api { get; set; } = default!;

    [Inject] private IToastService Toast { get; set; } = default!;

    [Inject] private NavigationManager Nav { get; set; } = default!;

    [Inject] private IStringLocalizer<OrderEdit> L { get; set; } = default!;

    private bool IsNew => Id is null;

    private string BrowserTab => Id is { } id ? L["Browser.Tab.Edit", id].Value : L["Browser.Tab.New"].Value;

    private string Heading => Id is { } id ? L["Heading.Edit", id].Value : L["Heading.New"].Value;

    // Back and Cancel lead where the user most likely came from: the list for a new order, the
    // order's own detail page for an edit.
    private string BackUrl => Id is { } id ? DetailUrl(id) : "/orders";

    /// <inheritdoc />
    protected override async Task OnParametersSetAsync()
    {
        // The same instance serves both routes, so moving between them starts from a clean page.
        _conflict = false;
        _loadFailed = false;
        ClearFieldErrors();

        if (Id is { } id)
        {
            if (_order?.Id != id)
            {
                _order = null;
            }

            await LoadAsync(id);
            return;
        }

        _order = null;
        _title = string.Empty;
        _description = string.Empty;
    }

    private static string DetailUrl(int id) => string.Create(CultureInfo.InvariantCulture, $"/orders/{id}");

    // The messages the API sent for one field: an error belongs to the field its Target names. The
    // validators name the request property and the aggregate's invariants name the parameter, so the
    // comparison takes the last dotted segment and ignores case.
    private static string? FieldError(Result result, string field)
    {
        List<string> messages =
        [
            .. result.Errors
                .Where(error => error.Type is ErrorType.Validation or ErrorType.Invariant
                    && error.Target is { } target
                    && string.Equals(target[(target.LastIndexOf('.') + 1)..], field, StringComparison.OrdinalIgnoreCase))
                .Select(error => error.Message)
                .Where(message => !string.IsNullOrWhiteSpace(message))
                .Distinct(StringComparer.Ordinal),
        ];

        return messages.Count == 0 ? null : string.Join(" ", messages);
    }

    private async Task<bool> LoadAsync(int id)
    {
        _busy = true;
        try
        {
            // A missing order is a NotFound failure, not a null value, so the one branch below covers
            // both "gone" and "the call failed".
            var result = await Api.GetOrderAsync(id);
            if (result.TryGetValue(out var order))
            {
                _order = order;
                _title = order.Title;
                _description = order.Description;
                return true;
            }

            _loadFailed = _order is null;
            Toast.Error(L["Snackbar.LoadFailed", result.LocalizedErrorMessage(L) ?? string.Empty]);
            return false;
        }
        finally
        {
            _busy = false;
        }
    }

    // The conflict alert's action: read the current version again, replacing what the form holds with
    // what is stored now. The alert stays when the read fails, so the user can try again.
    private async Task ReloadAsync()
    {
        if (Id is not { } id)
        {
            return;
        }

        ClearFieldErrors();
        if (await LoadAsync(id))
        {
            _conflict = false;
        }
    }

    private async Task SaveAsync()
    {
        _conflict = false;

        // One accumulator per field rather than one boolean expression: each optional field of the
        // scaffold then occupies its own lines, which is what lets a shape drop it whole.
        _titleError = string.IsNullOrWhiteSpace(_title) ? L["Validation.TitleRequired"].Value : null;
        _descriptionError = string.IsNullOrWhiteSpace(_description) ? L["Validation.DescriptionRequired"].Value : null;
        if (HasFieldErrors())
        {
            // The toast alone is a WCAG 3.3.1 gap: it says something is wrong, never which control.
            // The per-field messages above put the text on the control; this puts the caret there too.
            Toast.Warning(L["Snackbar.RequiredFields"]);
            await FocusFirstInvalidAsync();
            return;
        }

        _busy = true;
        try
        {
            if (Id is { } id)
            {
                await UpdateAsync(id);
            }
            else
            {
                await CreateAsync();
            }
        }
        finally
        {
            _busy = false;
        }
    }

    private async Task CreateAsync()
    {
        // The requester is the person who is signed in, as on the list page's quick form.
        var result = await Api.CreateOrderAsync(_title, _description, requesterUserId: await SignedInAccount.IdAsync(AuthenticationState));
        if (result.TryGetValue(out var created))
        {
            Toast.Success(L["Snackbar.Opened"]);
            Nav.NavigateTo(DetailUrl(created.Id));
            return;
        }

        await ShowRefusalAsync(result, L["Snackbar.OpenFailed", result.LocalizedErrorMessage(L) ?? string.Empty]);
    }

    private async Task UpdateAsync(int id)
    {
        // The write is conditional on the version this page read (ADR-035), so it needs the order in
        // hand. The form only renders once it is there; the local makes that fact explicit.
        var order = _order;
        if (order is null)
        {
            return;
        }

        var result = await Api.UpdateOrderAsync(id, _title, _description, order.RowVersion);
        if (result.IsSuccess)
        {
            Toast.Success(L["Snackbar.Updated"]);
            Nav.NavigateTo(DetailUrl(id));
            return;
        }

        // The API answers a stale version with 412 and a Conflict error; the alert takes it from here.
        if (result.HasErrorType(ErrorType.Conflict))
        {
            _conflict = true;
            return;
        }

        await ShowRefusalAsync(result, L["Snackbar.UpdateFailed", result.LocalizedErrorMessage(L) ?? string.Empty]);
    }

    private Task ShowRefusalAsync(Result result, string toast)
    {
        _titleError = FieldError(result, nameof(OrderDTO.Title));
        _descriptionError = FieldError(result, nameof(OrderDTO.Description));
        Toast.Error(toast);
        return FocusFirstInvalidAsync();
    }

    private bool HasFieldErrors()
    {
        bool invalid = _titleError is not null;
        invalid = invalid || _descriptionError is not null;
        return invalid;
    }

    private void ClearFieldErrors()
    {
        _titleError = null;
        _descriptionError = null;
    }

    // First invalid control wins, in visual order, which is what a sighted user would reach first too.
    // Each optional field adds one line that only fills the slot while no earlier field has.
    private async Task FocusFirstInvalidAsync()
    {
        var first = _titleError is not null ? _titleField : null;
        first ??= _descriptionError is not null ? _descriptionField : null;
        if (first is not null)
        {
            await first.FocusAsync();
        }
    }
}
