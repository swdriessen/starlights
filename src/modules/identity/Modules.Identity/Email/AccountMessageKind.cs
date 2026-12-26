namespace Starlights.Modules.Identity.Email;

internal enum AccountMessageKind
{
    ConfirmRegistration,
    AddressAlreadyRegistered,
    ResetPassword,
    ConfirmEmailChange,
    EmailChangeRequested
}
