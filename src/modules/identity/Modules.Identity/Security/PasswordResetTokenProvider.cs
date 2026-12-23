using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Starlights.Modules.Identity.Data;

namespace Starlights.Modules.Identity.Security;

/// <summary>
/// Issues standard Identity tokens with a lifetime separate from confirmation links.
/// </summary>
internal sealed class PasswordResetTokenProvider(
    IDataProtectionProvider protection,
    IOptions<PasswordResetTokenProviderOptions> options,
    ILogger<DataProtectorTokenProvider<ApplicationUser>> logger)
    : DataProtectorTokenProvider<ApplicationUser>(protection, options, logger)
{
    internal const string ProviderName = "StarlightsPasswordReset";
}
