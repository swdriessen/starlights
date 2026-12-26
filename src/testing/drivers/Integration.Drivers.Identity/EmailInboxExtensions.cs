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

    extension(IntegrationHostBuilder builder)
    {
        /// <summary>
        /// Enables registration and captures account messages instead of sending them.
        /// </summary>
        public IntegrationHostBuilder WithIntegrationEmailInbox()
        {
            return builder.ConfigureServices(services =>
            {
                services.AddSingleton<IntegrationEmailService>();
                services.RemoveAll<IAccountEmailSender>();
                services.AddSingleton<IAccountEmailSender>(provider => provider.GetRequiredService<IntegrationEmailService>());
                services.Configure<RegistrationOptions>(options => options.Enabled = true);
                services.Configure<AccountLinkOptions>(options => options.PublicBaseUrl = PublicBaseUrl);
            });
        }
    }
}
