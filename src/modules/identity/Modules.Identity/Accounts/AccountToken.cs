using System.Text;
using Microsoft.AspNetCore.WebUtilities;

namespace Starlights.Modules.Identity.Accounts;

/// <summary>
/// Carries Identity tokens in links without characters that need escaping.
/// </summary>
internal static class AccountToken
{
    public static string Encode(string token)
    {
        return WebEncoders.Base64UrlEncode(Encoding.UTF8.GetBytes(token));
    }

    /// <summary>
    /// Decodes a submitted token; malformed input becomes an empty token, which never verifies.
    /// </summary>
    public static string Decode(string value)
    {
        try
        {
            return Encoding.UTF8.GetString(WebEncoders.Base64UrlDecode(value));
        }
        catch (FormatException)
        {
            return string.Empty;
        }
    }
}
