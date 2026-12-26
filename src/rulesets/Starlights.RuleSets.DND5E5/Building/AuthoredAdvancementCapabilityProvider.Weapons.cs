using System.Text.Json;
using Starlights.Modules.Characters.Domain.Building;
using Starlights.RuleSets.DND5E5.Rules;

namespace Starlights.RuleSets.DND5E5.Building;

public sealed partial class AuthoredAdvancementCapabilityProvider
{
    /// <summary>The stable logical identity of a complete allocation replacement.</summary>
    public const string WeaponOperationKind = "dnd-authored-weapon-allocations:v1";

    /// <summary>Indicates whether this exact content binding carries the bounded weapon part.</summary>
    public bool SupportsWeaponAllocations => _ruleset.SupportsWeaponAllocations(Content);

    /// <summary>Reads offers, retained allocations and conditional attack projections.</summary>
    public AuthoredWeaponView ReadWeapons(ICharacterComposition composition)
    {
        RequireWeaponCapability();
        var view = ValidateCompositionAndGetView(composition) ?? _buildRules.View(composition);
        return AuthoredWeaponAuthority.Project(_pack, BuildRules.Facts(composition), view);
    }

    /// <inheritdoc />
    public ICharacterComposition Apply(ICharacterComposition before, WeaponAllocationCommand command)
    {
        ArgumentNullException.ThrowIfNull(command);
        ArgumentNullException.ThrowIfNull(command.Allocations);
        RequireWeaponCapability();
        ValidatePersistedComposition(before);
        var candidate = new CharacterComposition(((CharacterComposition)before).Build,
            BuildRules.Facts(before) with { WeaponAllocations = command.Allocations });
        var view = ReadWeapons(candidate);
        if (view.Allocations.Any(allocation => !allocation.Valid))
        {
            throw new ArgumentException("The requested weapon allocations are unavailable.", nameof(command));
        }
        return candidate;
    }

    private bool IsSafeWeaponTransition(ICharacterComposition before, ICharacterComposition after)
    {
        if (!SupportsWeaponAllocations)
        {
            return false;
        }
        var previous = BuildRules.Facts(before);
        var next = BuildRules.Facts(after);
        if (previous.WeaponAllocations is null || next.WeaponAllocations is null
            || JsonSerializer.Serialize(new CharacterComposition(((CharacterComposition)before).Build,
                    previous with { WeaponAllocations = null }))
                != JsonSerializer.Serialize(new CharacterComposition(((CharacterComposition)after).Build,
                    next with { WeaponAllocations = null })))
        {
            return false;
        }
        return ReadWeapons(after).Allocations.All(item => item.Valid);
    }

    private void RequireWeaponCapability()
    {
        if (!SupportsWeaponAllocations)
        {
            throw new CharacterDependencyUnavailableException();
        }
    }

    /// <inheritdoc />
    public JsonElement? ValidateTransactionOperation(ICharacterComposition before, ICharacterComposition candidate,
        CharacterCompositionValidationContext context, CharacterOperationEvidencePhase phase, string operationKind)
    {
        ArgumentNullException.ThrowIfNull(context);
        ArgumentException.ThrowIfNullOrWhiteSpace(operationKind);
        if (!SupportsWeaponAllocations)
        {
            return null;
        }

        var oldAllocations = BuildRules.Facts(before).WeaponAllocations;
        var newAllocations = BuildRules.Facts(candidate).WeaponAllocations;
        var changed = JsonSerializer.Serialize(oldAllocations) != JsonSerializer.Serialize(newAllocations);
        if (operationKind != WeaponOperationKind)
        {
            if (changed)
            {
                throw new InvalidSavedBuildCompositionException("An unrelated operation altered weapon allocations.");
            }
            return null;
        }

        if (phase != CharacterOperationEvidencePhase.DirectCandidate || context.Acceptance is null
            || !IsSafeWeaponTransition(before, candidate) || newAllocations is null)
        {
            throw new InvalidSavedBuildCompositionException("The weapon operation does not match the candidate transition.");
        }
        return JsonSerializer.SerializeToElement(newAllocations);
    }
}
