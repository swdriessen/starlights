namespace Starlights.Modules.Identity.Email;

internal interface IAccountEmailSender
{
    Task SendAsync(AccountMessage message, CancellationToken cancellationToken);
}
