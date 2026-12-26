namespace Starlights.Modules.Identity.Accounts;

/// <summary>
/// The outcome of an account operation: success, or the request fields that prevented it.
/// </summary>
internal sealed record AccountErrors(IDictionary<string, string[]> Fields)
{
    public static AccountErrors None { get; } = new(new Dictionary<string, string[]>());

    public static AccountErrors InvalidLink { get; } = For("token", "This link is invalid or has expired. Request a new one.");

    public bool HasErrors => Fields.Count > 0;

    public static AccountErrors For(string field, params string[] messages)
    {
        return new AccountErrors(new Dictionary<string, string[]> { [field] = messages });
    }
}
