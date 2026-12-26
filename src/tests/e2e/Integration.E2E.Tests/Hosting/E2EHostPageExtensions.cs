using Starlights.Integration.E2E.Tests.Pages;

namespace Starlights.Integration.E2E.Tests.Hosting;

internal static class E2EHostPageExtensions
{
    private static readonly Dictionary<Type, Func<E2EHost, object>> _factories = new()
    {
        [typeof(LandingPage)] = host => new LandingPage(host.Page, host.Address),
        [typeof(AccountPage)] = host => new AccountPage(host.Page, host.Address),
        [typeof(AspireDashboardPage)] = host => new AspireDashboardPage(host.Page, host.DashboardAddress),
        [typeof(SignInPage)] = host => new SignInPage(host.Page, host.Address),
        [typeof(CharacterCreationPage)] = host => new CharacterCreationPage(host.Page, host.Address),
        [typeof(CharacterPage)] = host => new CharacterPage(host.Page)
    };

    internal static TPage GetPage<TPage>(this E2EHost host) where TPage : class
    {
        if (!_factories.TryGetValue(typeof(TPage), out var factory))
        {
            throw new InvalidOperationException($"No E2E page is registered for {typeof(TPage).Name}.");
        }

        return (TPage)factory(host);
    }
}
