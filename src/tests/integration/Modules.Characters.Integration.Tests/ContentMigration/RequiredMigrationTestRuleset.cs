using Starlights.Modules.Characters.Domain.Building;
using Starlights.RuleSets.TEST;

namespace Modules.Characters.Integration.Tests.ContentMigration;

internal sealed class RequiredMigrationTestRuleset : ICharacterRuleset, IPersistedCharacterCompositionDecoder,
    IRequiredCompositionContentValidation
{
    private readonly TestRuleset _ruleset = new();
    internal static readonly CharacterCapabilityKey RequiredKey = new("TEST", "neutral-target", "2.0.0",
        "neutral:character", "migration-validation", 1);

    public string Id => _ruleset.Id;
    public Type CompositionType => _ruleset.CompositionType;
    public IReadOnlyList<CharacterCapabilityKey> RequiredValidatorKeys => [RequiredKey];

    public CharacterCapabilityKey? RequiredValidatorFor(CharacterContentBinding content)
    {
        return content == RequiredKey.Content ? RequiredKey : null;
    }

    public ICharacterComposition Initialize(CharacterContentBinding content)
    {
        return _ruleset.Initialize(content);
    }

    public void Validate(ICharacterComposition composition)
    {
        _ruleset.Validate(composition);
    }

    public ICharacterComposition DeserializePersistedComposition(string json)
    {
        return _ruleset.DeserializePersistedComposition(json);
    }
}
