using System.Text.Json;
using Starlights.Modules.Characters.Domain.Building;
using Starlights.RuleSets.DND5E5.Content;

namespace Starlights.RuleSets.DND5E5.Building;

public sealed partial class AuthoredAdvancementCapabilityProvider
{
    private sealed record NumericCandidate(
        NumericFeatDecisionFacts.Owner Owner, ContentElement Feat, string Origin, bool Active,
        NumericFeatDecisionFacts.Decision? Retained);

    /// <summary>Indicates whether this exact trusted binding supports numeric feat decisions.</summary>
    public bool SupportsNumericFeatDecisions => _numericFeatEnabled;

    /// <summary>Projects active and retained numeric feat opportunities from the validated build.</summary>
    public IReadOnlyList<NumericFeatDecisionView> ReadNumericFeatDecisions(ICharacterComposition composition)
    {
        RequireNumericCapability();
        ValidatePersistedComposition(composition);
        var view = _buildRules.View(composition);
        return Array.AsReadOnly(NumericCandidates(composition, view).Select(candidate =>
        {
            var numeric = candidate.Feat.Property<FeatDefinitionProperty>()!.AbilityIncrease!;
            var id = NumericFeatDecisionIdentity.Id(candidate.Owner, numeric.Id);
            return new NumericFeatDecisionView(
                id, candidate.Feat.Id, candidate.Feat.Name, candidate.Origin,
                candidate.Active ? candidate.Retained is null ? "missing" : "active" : "dormant",
                numeric.Maximum,
                Array.AsReadOnly(numeric.AbilityIds.Select(abilityId =>
                    new NumericFeatAbilityTarget(abilityId, _pack.Elements[abilityId].Name)).ToArray()),
                numeric.Options,
                Array.AsReadOnly((candidate.Retained?.Increases ?? []).Select(increase =>
                    new NumericFeatIncrease(increase.AbilityId, increase.Amount)).ToArray()),
                Array.AsReadOnly(view.FeatAbilityContributions.Where(item => item.SourceOccurrenceId == id).ToArray()));
        }).OrderBy(item => item.DecisionId, StringComparer.Ordinal).ToArray());
    }

    /// <inheritdoc />
    public ICharacterComposition Apply(ICharacterComposition before, NumericFeatDecisionCommand command)
    {
        ArgumentNullException.ThrowIfNull(command);
        RequireNumericCapability();
        ValidatePersistedComposition(before);
        var facts = BuildRules.Facts(before);
        var candidates = NumericCandidates(before, _buildRules.View(before));
        var candidate = candidates.SingleOrDefault(item =>
            NumericFeatDecisionIdentity.Id(item.Owner, item.Feat.Property<FeatDefinitionProperty>()!.AbilityIncrease!.Id)
                == command.DecisionId)
            ?? throw new ArgumentException("The numeric feat decision is unavailable.", nameof(command));
        if (command.Increases is null || command.Increases.Any(increase => increase is null)
            || command.Increases.Select(increase => increase.AbilityId).Distinct(StringComparer.Ordinal).Count()
                != command.Increases.Count)
        {
            throw new ArgumentException("The numeric feat increases are invalid.", nameof(command));
        }
        var numeric = candidate.Feat.Property<FeatDefinitionProperty>()!.AbilityIncrease!;
        if (command.Increases.Count > 0 && (!candidate.Active
            || command.Increases.Any(increase => !numeric.AbilityIds.Contains(increase.AbilityId, StringComparer.Ordinal))
            || !numeric.Options.Any(option => option.Count == command.Increases.Count
                && command.Increases.All(increase => increase.Amount == option.Amount))))
        {
            throw new ArgumentException("The numeric feat increases do not match an available option.", nameof(command));
        }
        var decisions = facts.FeatAbilityDecisions!.Decisions.Where(item =>
            !(item.DecisionId == numeric.Id && NumericFeatDecisionFacts.SameOwner(item.Owner, candidate.Owner))).ToList();
        if (command.Increases.Count > 0)
        {
            decisions.Add(new(candidate.Owner, numeric.Id, Array.AsReadOnly(command.Increases
                .OrderBy(increase => increase.AbilityId, StringComparer.Ordinal)
                .Select(increase => new NumericFeatDecisionFacts.Increase(increase.AbilityId, increase.Amount)).ToArray())));
        }
        var result = new CharacterComposition(((CharacterComposition)before).Build,
            facts with { FeatAbilityDecisions = new NumericFeatDecisionFacts(decisions) });
        ValidatePersistedComposition(result);
        return result;
    }

    private IReadOnlyList<NumericCandidate> NumericCandidates(ICharacterComposition composition, BuildView view)
    {
        var facts = BuildRules.Facts(composition);
        var saved = facts.FeatAbilityDecisions
            ?? throw new InvalidSavedBuildCompositionException("The numeric feat decision facts are missing.");
        var result = new List<NumericCandidate>();
        foreach (var occurrence in view.Occurrences)
        {
            if (!_buildRules.CanApplyFeatMechanics(occurrence.Element)
                || occurrence.Element.Property<FeatDefinitionProperty>()?.AbilityIncrease is not { } numeric
                || !view.OccurrencePaths.TryGetValue(occurrence.Path, out var key))
            {
                continue;
            }
            var owner = BuildOccurrenceGraph.CaptureNumericOwner(
                key, Content.CharacterElementId, view.OccurrenceKeys, view.EdgeProvenances);
            var retained = saved.Decisions.SingleOrDefault(item =>
                item.DecisionId == numeric.Id && NumericFeatDecisionFacts.SameOwner(item.Owner, owner));
            result.Add(new(owner, occurrence.Element, occurrence.Path, true, retained));
        }
        foreach (var retained in saved.Decisions)
        {
            if (result.Any(item => item.Retained is not null && NumericFeatDecisionFacts.SameKey(item.Retained, retained)))
            {
                continue;
            }
            var featId = retained.Owner.Edges.LastOrDefault(edge => edge.ElementId is not null)?.ElementId;
            if (featId is null || !_pack.Elements.TryGetValue(featId, out var feat)
                || !_buildRules.CanApplyFeatMechanics(feat))
            {
                throw new InvalidSavedBuildCompositionException("The retained numeric feat is unavailable.");
            }
            result.Add(new(retained.Owner, feat, feat.Name, false, retained));
        }
        if (result.Select(item => NumericFeatDecisionIdentity.Id(
                item.Owner, item.Feat.Property<FeatDefinitionProperty>()!.AbilityIncrease!.Id))
            .Distinct(StringComparer.Ordinal).Count() != result.Count)
        {
            throw new InvalidSavedBuildCompositionException("Numeric feat decision identities are ambiguous.");
        }
        return result.AsReadOnly();
    }

    private bool IsSafeNumericTransition(ICharacterComposition before, ICharacterComposition after)
    {
        if (!_numericFeatEnabled)
        {
            return false;
        }
        var previous = BuildRules.Facts(before);
        var next = BuildRules.Facts(after);
        if (previous.FeatAbilityDecisions is null || next.FeatAbilityDecisions is null
            || JsonSerializer.Serialize(new CharacterComposition(((CharacterComposition)before).Build,
                    previous with { FeatAbilityDecisions = null }))
                != JsonSerializer.Serialize(new CharacterComposition(((CharacterComposition)after).Build,
                    next with { FeatAbilityDecisions = null })))
        {
            return false;
        }
        ValidatePersistedComposition(after);
        var oldItems = previous.FeatAbilityDecisions.Decisions.ToDictionary(
            item => NumericFeatDecisionIdentity.Id(item.Owner, item.DecisionId), StringComparer.Ordinal);
        var newItems = next.FeatAbilityDecisions.Decisions.ToDictionary(
            item => NumericFeatDecisionIdentity.Id(item.Owner, item.DecisionId), StringComparer.Ordinal);
        var changed = oldItems.Keys.Concat(newItems.Keys).Distinct(StringComparer.Ordinal)
            .Where(id => SerializeDecision(oldItems.GetValueOrDefault(id)) != SerializeDecision(newItems.GetValueOrDefault(id)))
            .ToArray();
        if (changed.Length != 1)
        {
            return false;
        }
        var id = changed[0];
        var choice = NumericCandidates(before, _buildRules.View(before)).SingleOrDefault(item =>
            NumericFeatDecisionIdentity.Id(item.Owner, item.Feat.Property<FeatDefinitionProperty>()!.AbilityIncrease!.Id) == id);
        if (choice is null)
        {
            return false;
        }
        var old = oldItems.GetValueOrDefault(id);
        var updated = newItems.GetValueOrDefault(id);
        return (old is null || NumericFeatDecisionFacts.SameOwner(old.Owner, choice.Owner))
            && (updated is null || choice.Active && NumericFeatDecisionFacts.SameOwner(updated.Owner, choice.Owner));
    }

    private static string SerializeNumericDecisions(NumericFeatDecisionFacts? decisions)
    {
        return decisions is null ? "" : JsonSerializer.Serialize(decisions);
    }

    private static string SerializeDecision(NumericFeatDecisionFacts.Decision? decision)
    {
        return decision is null ? "" : JsonSerializer.Serialize(new NumericFeatDecisionFacts([decision]));
    }

    private void RequireNumericCapability()
    {
        if (!_numericFeatEnabled)
        {
            throw new CharacterDependencyUnavailableException();
        }
    }
}
