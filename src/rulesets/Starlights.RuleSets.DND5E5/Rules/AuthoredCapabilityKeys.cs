using Starlights.Modules.Characters.Domain.Building;

namespace Starlights.RuleSets.DND5E5.Rules;

/// <summary>
/// Immutable, host-provided exact validator identities for authored content.
/// </summary>
public sealed class AuthoredCapabilityKeys
{
    /// <summary>
    /// Copies the exact identities after validating their contract and uniqueness.
    /// </summary>
    public AuthoredCapabilityKeys(IEnumerable<CharacterCapabilityKey> keys,
        IEnumerable<CharacterContentBinding>? numericFeatBindings = null)
        : this(keys, numericFeatBindings, [])
    {
    }

    /// <summary>
    /// Copies exact authored validator identities and their bounded optional capabilities.
    /// </summary>
    public AuthoredCapabilityKeys(IEnumerable<CharacterCapabilityKey> keys,
        IEnumerable<CharacterContentBinding>? numericFeatBindings,
        IEnumerable<CharacterContentBinding> weaponAllocationBindings)
    {
        ArgumentNullException.ThrowIfNull(keys);
        ArgumentNullException.ThrowIfNull(weaponAllocationBindings);
        var values = keys.ToArray();
        if (values.Any(key => key is null || key.RulesetId != "DND5E5"
                || key.CapabilityId != "character-advancement" || key.ContractVersion != 2)
            || values.Distinct().Count() != values.Length
            || values.Select(key => key.Content).Distinct().Count() != values.Length)
        {
            throw new InvalidOperationException("The authored capability keys are invalid or ambiguous.");
        }

        Keys = Array.AsReadOnly(values);
        var numericBindings = (numericFeatBindings ?? []).ToArray();
        if (numericBindings.Any(binding => binding is null
                || !values.Any(key => key.Content == binding))
            || numericBindings.Distinct().Count() != numericBindings.Length)
        {
            throw new InvalidOperationException("The numeric feat bindings are invalid or ambiguous.");
        }

        NumericFeatBindings = Array.AsReadOnly(numericBindings);
        var weaponBindings = weaponAllocationBindings.ToArray();
        if (weaponBindings.Any(binding => binding is null
                || !values.Any(key => key.Content == binding))
            || weaponBindings.Distinct().Count() != weaponBindings.Length)
        {
            throw new InvalidOperationException("The weapon allocation bindings are invalid or ambiguous.");
        }

        WeaponAllocationBindings = Array.AsReadOnly(weaponBindings);
    }

    /// <summary>Gets the exact authored validator identities.</summary>
    public IReadOnlyList<CharacterCapabilityKey> Keys { get; }

    /// <summary>Gets exact bindings that require numeric feat decision facts.</summary>
    public IReadOnlyList<CharacterContentBinding> NumericFeatBindings { get; }

    /// <summary>Gets exact bindings that enable bounded weapon allocations.</summary>
    public IReadOnlyList<CharacterContentBinding> WeaponAllocationBindings { get; }
}
