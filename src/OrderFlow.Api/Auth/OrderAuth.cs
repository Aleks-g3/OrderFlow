using System.Security.Claims;

namespace OrderFlow.Api.Auth;

public static class OrderAuth
{
    public const string CustomerRole = "Customer";
    public const string AdminRole = "OrderAdmin";
    public const string EmailClaim = "email";
    public const string ReadPolicy = "OrdersRead";
    public const string WritePolicy = "OrdersWrite";
    public const string AdminPolicy = "OrdersAdmin";

    public static string? GetEmail(ClaimsPrincipal user) => user.FindFirstValue(EmailClaim);

    public static bool IsAdmin(ClaimsPrincipal user) => user.IsInRole(AdminRole);

    public static bool CanAccess(ClaimsPrincipal user, string? customerEmail)
    {
        if (IsAdmin(user))
            return true;

        var email = GetEmail(user)?.Trim();
        return !string.IsNullOrWhiteSpace(customerEmail)
            && email is not null
            && string.Equals(email, customerEmail.Trim(), StringComparison.OrdinalIgnoreCase);
    }
}