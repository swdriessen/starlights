namespace Starlights.Modules.Identity.Accounts;

internal interface IPasswordRecovery
{
    Task RequestAsync(string email, CancellationToken cancellationToken);

    Task<AccountErrors> ResetAsync(Guid userId, string token, string newPassword, CancellationToken cancellationToken);
}
