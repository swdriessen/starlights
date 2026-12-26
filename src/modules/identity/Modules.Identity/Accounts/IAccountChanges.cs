namespace Starlights.Modules.Identity.Accounts;

internal interface IAccountChanges
{
    Task<AccountErrors> ChangePasswordAsync(string currentPassword, string newPassword, CancellationToken cancellationToken);

    Task<AccountErrors> RequestEmailChangeAsync(string newEmail, string password, CancellationToken cancellationToken);

    Task<AccountErrors> ConfirmEmailChangeAsync(Guid userId, string newEmail, string token, CancellationToken cancellationToken);
}
