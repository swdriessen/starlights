using Starlights.RuleSets.Core.Content;

namespace Starlights.Modules.Characters.Domain.Building;

/// <summary>
/// Identifies one capability implementation for one exact Ruleset content binding.
/// </summary>
public sealed record CharacterCapabilityKey
{
    /// <summary>
    /// Creates an ordinal, versioned capability identity.
    /// </summary>
    public CharacterCapabilityKey(
        string rulesetId,
        string packId,
        string packVersion,
        string characterElementId,
        string capabilityId,
        int contractVersion)
    {
        if (string.IsNullOrWhiteSpace(rulesetId)
            || string.IsNullOrWhiteSpace(packId)
            || string.IsNullOrWhiteSpace(characterElementId)
            || string.IsNullOrWhiteSpace(capabilityId)
            || !SemanticVersion.TryParse(packVersion, out _)
            || contractVersion < 1)
        {
            throw new ArgumentException("A capability key must identify an exact content binding and contract version.");
        }

        RulesetId = rulesetId;
        PackId = packId;
        PackVersion = packVersion;
        CharacterElementId = characterElementId;
        CapabilityId = capabilityId;
        ContractVersion = contractVersion;
    }

    /// <summary>Gets the exact Ruleset identifier.</summary>
    public string RulesetId { get; }

    /// <summary>Gets the exact content-pack identifier.</summary>
    public string PackId { get; }

    /// <summary>Gets the exact semantic content-pack version.</summary>
    public string PackVersion { get; }

    /// <summary>Gets the exact Character Element identifier.</summary>
    public string CharacterElementId { get; }

    /// <summary>Gets the capability contract identifier.</summary>
    public string CapabilityId { get; }

    /// <summary>Gets the capability contract version.</summary>
    public int ContractVersion { get; }

    /// <summary>Gets the content pin represented by this capability key.</summary>
    public CharacterContentBinding Content => new(PackId, PackVersion, CharacterElementId);
}
