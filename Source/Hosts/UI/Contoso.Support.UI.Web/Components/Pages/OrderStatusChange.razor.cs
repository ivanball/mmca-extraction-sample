using System.Globalization;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.Localization;
using MMCA.Common.Shared.Abstractions;
using MMCA.Common.UI.Common;
using MMCA.Common.UI.Common.Interfaces;
using Contoso.Support.Orders.Shared.Orders;
using Contoso.Support.UI.Web.Services;

namespace Contoso.Support.UI.Web.Components.Pages;

/// <summary>
/// A task page: it performs ONE command on ONE order, changing its status, and then returns the user
/// to the page named by the <c>returnUrl</c> query value (the list sends <c>/orders</c>), or to the
/// order's detail page when there is none.
/// <list type="bullet">
///   <item>Success toasts and navigates back.</item>
///   <item>A refusal (for example a status the aggregate does not allow) is toasted with the API's
///   message and the page stays, so the user can choose again or leave.</item>
///   <item>A stale change (the API answers 412 because the row version this page read is no longer
///   the current one) shows an alert that offers to reload the order. The page never retries the
///   write with the newer version on its own, so nothing is overwritten silently.</item>
/// </list>
/// </summary>
public partial class OrderStatusChange
{
    private OrderDTO? _order;
    private OrderStatus _status;
    private bool _busy;
    private bool _conflict;
    private bool _loadFailed;

    /// <summary>Gets or sets the order whose status is changed.</summary>
    [Parameter] public int Id { get; set; }

    /// <summary>
    /// Gets or sets where to go back to: an app-relative path such as <c>/orders</c>. Anything else
    /// (an absolute address, a protocol-relative one) is ignored, so the page cannot be made to send
    /// the user off the site.
    /// </summary>
    [SupplyParameterFromQuery(Name = "returnUrl")]
    public string? ReturnPath { get; set; }

    [Inject] private SupportApiClient Api { get; set; } = default!;

    [Inject] private IToastService Toast { get; set; } = default!;

    [Inject] private NavigationManager Nav { get; set; } = default!;

    [Inject] private IStringLocalizer<OrderStatusChange> L { get; set; } = default!;

    private string ReturnTarget => IsAppRelative(ReturnPath)
        ? ReturnPath!
        : string.Create(CultureInfo.InvariantCulture, $"/orders/{Id}");

    /// <inheritdoc />
    protected override async Task OnParametersSetAsync()
    {
        _conflict = false;
        _loadFailed = false;
        if (_order?.Id != Id)
        {
            _order = null;
        }

        await LoadAsync();
    }

    // One leading slash and no second one (or backslash, which browsers read as a slash): a path on
    // this site, never "//host/..." or a scheme.
    private static bool IsAppRelative(string? path) =>
        path is { Length: > 0 } && path[0] == '/' && (path.Length == 1 || path[1] is not ('/' or '\\'));

    private async Task<bool> LoadAsync()
    {
        _busy = true;
        try
        {
            var result = await Api.GetOrderAsync(Id);
            if (result.TryGetValue(out var order))
            {
                _order = order;
                _status = order.Status;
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

    // The conflict alert's action: read the current version again, which also resets the choice to
    // the status stored now. The alert stays when the read fails, so the user can try again.
    private async Task ReloadAsync()
    {
        if (await LoadAsync())
        {
            _conflict = false;
        }
    }

    private async Task SaveAsync()
    {
        // The write is conditional on the version this page read (ADR-035), so it needs the order in
        // hand. The form only renders once it is there; the local makes that fact explicit.
        var order = _order;
        if (order is null)
        {
            return;
        }

        _conflict = false;
        _busy = true;
        try
        {
            var result = await Api.ChangeOrderStatusAsync(Id, _status, order.RowVersion);
            if (result.IsSuccess)
            {
                Toast.Success(L["Snackbar.StatusUpdated"]);
                Nav.NavigateTo(ReturnTarget);
                return;
            }

            // The API answers a stale version with 412 and a Conflict error; the alert takes it from here.
            if (result.HasErrorType(ErrorType.Conflict))
            {
                _conflict = true;
                return;
            }

            Toast.Error(L["Snackbar.StatusChangeFailed", result.LocalizedErrorMessage(L) ?? string.Empty]);
        }
        finally
        {
            _busy = false;
        }
    }
}
