using Starlights.RuleSets.Core.Content;
using Starlights.RuleSets.Core.Content.Components;
using Starlights.RuleSets.DND5E5.Content.Spells;
using Starlights.RuleSets.DND5E5.Building;
using Starlights.RuleSets.Core.Progression;

namespace Starlights.RuleSets.DND5E5.Content;

/// <summary>
/// Registers and interprets the explicitly supported DND5E5 content declarations.
/// </summary>
public sealed class ContentPackInterpreter : IRulesetContentInterpreter<ContentPack>, IRulesetContentPropertyRegistration
{
    private readonly DndMechanicRegistry _mechanics;

    /// <summary>Creates an interpreter using the default trusted D&amp;D registry.</summary>
    public ContentPackInterpreter() : this(DndMechanicRegistry.CreateDefault())
    {
    }

    /// <summary>Creates an interpreter with an explicitly supplied immutable registry.</summary>
    public ContentPackInterpreter(DndMechanicRegistry mechanics)
    {
        _mechanics = mechanics ?? throw new ArgumentNullException(nameof(mechanics));
    }

    /// <inheritdoc />
    public IReadOnlyList<IContentElementComponentReader> PropertyReaders { get; } =
        Array.AsReadOnly<IContentElementComponentReader>(
            [new SpellDefinitionReader(), new ProgressionComponentReader(), new HitPointGainComponentReader(),
                new WeaponProficiencyComponentReader()]);

    /// <inheritdoc />
    public string RulesetId => "DND5E5";

    /// <inheritdoc />
    public ContentPack Interpret(ContentPackDocument document)
    {
        if (document.RulesetId != RulesetId)
        {
            throw new InvalidOperationException("The selected Ruleset does not own this content pack.");
        }

        var pack = new ContentPack(document, _mechanics);
        return pack;
    }
}
