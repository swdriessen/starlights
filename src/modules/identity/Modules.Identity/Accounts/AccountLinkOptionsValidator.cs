using Microsoft.Extensions.Options;

namespace Starlights.Modules.Identity.Accounts;

internal sealed class AccountLinkOptionsValidator : IValidateOptions<AccountLinkOptions>
{
    public ValidateOptionsResult Validate(string? name, AccountLinkOptions options)
    {
        if (options.ConfirmationLifetime <= TimeSpan.Zero || options.PasswordResetLifetime <= TimeSpan.Zero)
        {
            return ValidateOptionsResult.Fail("Identity:Links lifetimes must be positive.");
        }
        if (!string.IsNullOrWhiteSpace(options.PublicBaseUrl) && !IsBrowserAddress(options.PublicBaseUrl))
        {
            return ValidateOptionsResult.Fail("Identity:Links:PublicBaseUrl must be an HTTPS address, or HTTP on the local machine, without a query or fragment.");
        }

        return ValidateOptionsResult.Success;
    }

    private static bool IsBrowserAddress(string value)
    {
        if (!Uri.TryCreate(value, UriKind.Absolute, out var address) || address.Query.Length > 0 || address.Fragment.Length > 0)
        {
            return false;
        }

        var isLocal = address.IsLoopback || address.Host.EndsWith(".localhost", StringComparison.OrdinalIgnoreCase);
        return address.Scheme == Uri.UriSchemeHttps || (address.Scheme == Uri.UriSchemeHttp && isLocal);
    }
}
