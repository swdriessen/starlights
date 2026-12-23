using System.Threading.RateLimiting;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.Extensions.Options;
using Starlights.Modules.Identity.Accounts;

namespace Starlights.Modules.Identity.Security;

/// <summary>
/// Limits self-service account requests for each client address.
/// </summary>
internal sealed class AccountRateLimiterPolicy(IOptions<AccountLimitOptions> options) : IRateLimiterPolicy<string>
{
    internal const string PolicyName = "identity-accounts";

    public Func<OnRejectedContext, CancellationToken, ValueTask> OnRejected { get; } = async (context, _) =>
        await Results.Problem(statusCode: StatusCodes.Status429TooManyRequests, title: "Too many requests. Try again later.")
            .ExecuteAsync(context.HttpContext);

    public RateLimitPartition<string> GetPartition(HttpContext httpContext)
    {
        var client = httpContext.Connection.RemoteIpAddress?.ToString() ?? "unknown";
        return RateLimitPartition.GetFixedWindowLimiter(client, _ => new FixedWindowRateLimiterOptions
        {
            PermitLimit = options.Value.RequestsPerMinute,
            Window = TimeSpan.FromMinutes(1)
        });
    }
}
