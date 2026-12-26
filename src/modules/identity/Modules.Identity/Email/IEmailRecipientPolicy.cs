namespace Starlights.Modules.Identity.Email;

internal interface IEmailRecipientPolicy
{
    bool IsPermitted(string address);
}
