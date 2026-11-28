using Starlights.RuleSets.Core.Content;

namespace Starlights.RuleSets.DND5E5.Content;

/// <summary>
/// Registers and interprets the explicitly supported DND5E5 content declarations.
/// </summary>
public sealed class ContentPackInterpreter : IRulesetContentInterpreter<ContentPack>
{
    /// <inheritdoc />
    public string RulesetId => "DND5E5";

    /// <inheritdoc />
    public ContentPack Interpret(ContentPackDocument document)
    {
        if (document.RulesetId != RulesetId)
        {
            throw new InvalidOperationException("The selected Ruleset does not own this content pack.");
        }

        return new ContentPack(document);
    }
}
