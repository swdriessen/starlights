using Starlights.Modules.Characters.Domain.Building;
using Starlights.RuleSets.DND5E5.Content;

namespace Starlights.RuleSets.DND5E5.Building;

/// <summary>
/// Binds the parsed F05 Fighter progression to its exact neutral capability contract.
/// </summary>
public sealed class CharacterAdvancementCapabilityProvider : ICharacterCapabilityProvider,
    ICharacterCompositionReconciler
{
    /// <summary>The stable host mapping identity for the DND5E5 advancement adapter.</summary>
    public const string F05AdapterId = "DND5E5.character-advancement.v1";

    /// <summary>
    /// Creates a provider for the parsed Fighter advancement declaration and exact F05 binding.
    /// </summary>
    public CharacterAdvancementCapabilityProvider(
        CharacterCapabilityKey key,
        string expectedRawPackSha256,
        FighterAdvancementProperty advancement)
    {
        if (key.RulesetId != "DND5E5"
            || key.PackId != "srd-5.2.1-f05"
            || key.PackVersion != "1.0.0"
            || key.CharacterElementId != "srd521:character:default"
            || key.CapabilityId != "character-advancement"
            || key.ContractVersion != 1
            || expectedRawPackSha256 != "0739FCA0A30F7D2051252E102D0EEFE786D4A1E15920F5AA56E647CACC7F380D"
            || advancement.ClassLevels.Count != 20
            || advancement.Subclasses.Count != 1)
        {
            throw new InvalidOperationException("The DND5E5 advancement provider does not match the approved F05 binding.");
        }

        Key = key;
        ExpectedRawPackSha256 = expectedRawPackSha256;
        Advancement = advancement;
    }

    /// <inheritdoc />
    public CharacterCapabilityKey Key { get; }

    /// <inheritdoc />
    public string ExpectedRawPackSha256 { get; }

    /// <inheritdoc />
    public Type InterpreterType => typeof(ContentPackInterpreter);

    /// <inheritdoc />
    public Type CompositionType => typeof(CharacterComposition);

    /// <inheritdoc />
    public string AdapterId => F05AdapterId;

    /// <inheritdoc />
    public ICharacterCompositionReconciler Reconciler => this;

    /// <inheritdoc />
    public string RulesetId => Key.RulesetId;

    /// <inheritdoc />
    public CharacterContentBinding Content => Key.Content;

    /// <summary>Gets the strictly parsed Fighter and Champion declarations associated with this binding.</summary>
    public FighterAdvancementProperty Advancement { get; }

    /// <inheritdoc />
    public ICharacterComposition Reconcile(
        ICharacterComposition before,
        ICharacterComposition candidate,
        CompositionEditContext context)
    {
        ArgumentNullException.ThrowIfNull(before);
        ArgumentNullException.ThrowIfNull(candidate);
        ArgumentNullException.ThrowIfNull(context);

        if (before is not CharacterComposition || candidate is not CharacterComposition)
        {
            throw new InvalidOperationException("The DND5E5 capability can reconcile only DND5E5 compositions.");
        }

        if (!Enum.IsDefined(context.Kind)
            || (context.Kind == CompositionEditKind.Choice && string.IsNullOrWhiteSpace(context.SelectionId))
            || (context.Kind != CompositionEditKind.Choice && context.SelectionId is not null))
        {
            throw new InvalidOperationException("The composition edit context does not match its declared edit kind.");
        }

        throw new InvalidOperationException(
            "F05 advancement reconciliation is unavailable until its approved consumer is registered.");
    }
}
