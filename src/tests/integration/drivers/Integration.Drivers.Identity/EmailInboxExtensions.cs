using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Starlights.Modules.Identity.Accounts;
using Starlights.Modules.Identity.Email;

namespace Starlights.Integration.Drivers.Identity;

/// <summary>
/// Configures hosts for self-service account tests.
/// </summary>
public static class EmailInboxExtensions
{
    /// <summary>
    /// The browser address used in captured links.
    /// </summary>
    public const string PublicBaseUrl = "https://builder.example.test";

    /// <summary>
    /// Enables registration and captures account messages instead of sending them.
    /// </summary>
    public static IntegrationHostBuilder WithEmailInbox(this IntegrationHostBuilder builder)
    {
        return builder.ConfigureServices(services =>
        {
            services.AddSingleton<EmailInbox>();
            services.RemoveAll<IAccountEmailSender>();
            services.AddSingleton<IAccountEmailSender>(provider => provider.GetRequiredService<EmailInbox>());
            services.Configure<RegistrationOptions>(options => options.Enabled = true);
            services.Configure<AccountLinkOptions>(options => options.PublicBaseUrl = PublicBaseUrl);
        });
    }
}
