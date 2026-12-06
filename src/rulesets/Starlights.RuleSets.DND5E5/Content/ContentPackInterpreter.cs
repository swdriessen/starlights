using Starlights.RuleSets.Core.Content;
using Starlights.RuleSets.Core.Content.Components;
using Starlights.RuleSets.DND5E5.Content.Spells;

namespace Starlights.RuleSets.DND5E5.Content;

/// <summary>
/// Registers and interprets the explicitly supported DND5E5 content declarations.
/// </summary>
public sealed class ContentPackInterpreter : IRulesetContentInterpreter<ContentPack>, IRulesetContentPropertyRegistration
{
    /// <inheritdoc />
    public IReadOnlyList<IContentElementComponentReader> PropertyReaders { get; } =
        Array.AsReadOnly<IContentElementComponentReader>([new SpellDefinitionReader()]);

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
