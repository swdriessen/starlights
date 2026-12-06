namespace Starlights.RuleSets.Core.Content.Rules;

/// <summary>
/// Reports an invalid or unsupported structural Rule declaration.
/// </summary>
public sealed class ContentRuleReadException : InvalidOperationException
{
    /// <summary>
    /// Creates an explicit Rule-reading error.
    /// </summary>
    /// <param name="message">The invalid declaration or registration detail.</param>
    public ContentRuleReadException(string message) : base(message)
    {
    }
}
