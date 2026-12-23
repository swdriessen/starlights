namespace Starlights.Modules.Identity.Accounts;

internal interface IAccountRegistration
{
    bool IsEnabled { get; }

    Task<AccountErrors> RegisterAsync(string username, string email, string password, CancellationToken cancellationToken);

    Task<AccountErrors> ConfirmAsync(Guid userId, string token, string password, CancellationToken cancellationToken);

    Task ResendConfirmationAsync(string email, CancellationToken cancellationToken);
}
