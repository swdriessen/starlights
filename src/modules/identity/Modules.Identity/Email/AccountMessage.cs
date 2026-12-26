namespace Starlights.Modules.Identity.Email;

internal sealed record AccountMessage(AccountMessageKind Kind, string Recipient, string Subject, string Body);
