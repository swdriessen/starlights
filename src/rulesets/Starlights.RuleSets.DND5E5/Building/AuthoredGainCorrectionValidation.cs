using Starlights.Modules.Characters.Domain.Building;
using Starlights.RuleSets.DND5E5.Content;

namespace Starlights.RuleSets.DND5E5.Building;

/// <summary>Validates correction evidence against its retained gain and owner-scoped operation row.</summary>
internal static class AuthoredGainCorrectionValidation
{
    internal static void Validate(AuthoredGainCorrectionPayload payload, CharacterOperationEvidence row,
        CharacterCompositionValidationContext context, AuthoredAdvancementFacts facts, ContentPack pack)
    {
        var intent = payload.OriginalIntent;
        if (intent is null || payload.Before is null || payload.SourcePreviewSets is null)
        {
            throw Invalid();
        }
        var entry = facts.Entries.SingleOrDefault(item => item.EntryId == payload.EntryId);
        var gain = facts.Gains.SingleOrDefault(item => item.GainId == intent.GainId);
        var sourceSet = entry is null ? null : entry.SourcePreviewOperationIds;
        if (payload.Version is not (1 or 2) || payload.CharacterId != context.CharacterId
            || payload.OwnerId != context.OwnerId || payload.RulesetId != context.RulesetId
            || payload.Content != context.Content || payload.RawPackSha256 != context.RawPackSha256
            || payload.OperationId != row.OperationId || payload.OperationId == Guid.Empty
            || row.OperationKind != AuthoredAdvancementCapabilityProvider.CorrectionOperationKind
            || payload.ExpectedRevision != row.ExpectedRevision
            || intent.OperationId != payload.OperationId || intent.ExpectedRevision != payload.ExpectedRevision
            || intent.ExpectedContent != payload.Content || intent.GainId == Guid.Empty
            || intent.Method is not ("fixed" or "physical-roll" or "application-roll")
            || intent.Method == "application-roll" && intent.RawInput is not null
            || entry is null || entry.ClassElementId != payload.ClassElementId
            || entry.SelectionId != payload.SelectionId || gain is null
            || gain.EntryId != entry.EntryId || gain.GrantId != payload.GrantId
            || gain.ElementId != payload.ElementId || gain.AttainedLevel != payload.AttainedLevel
            || gain.Kind == "automatic-starting" || gain.AttainedLevel <= 1
            || gain.LastCorrectionOperationId != payload.OperationId
            || gain.Kind != payload.ResolvedMethod || gain.RawInput != payload.ResolvedRawInput
            || gain.RollOperationId != (payload.ResolvedMethod == "application-roll" ? payload.OperationId : null)
            || payload.ResolvedMethod != intent.Method
            || (payload.Version == 1
                ? gain.State != "accepted" || gain.AcceptedBase != payload.ResolvedAcceptedBase
                    || gain.ModifierAtGain != payload.Before.ModifierAtGain
                    || payload.Before.State != "accepted" || payload.ResolvedAcceptedBase is null
                : payload.Before.State != "pending" || payload.Before.ModifierAtGain is not null
                    || payload.Before.AcceptedBase is not null || payload.ResolvedAcceptedBase is not null)
            || payload.Before.GainId != gain.GainId || payload.Before.EntryId != gain.EntryId
            || payload.Before.GrantId != gain.GrantId || payload.Before.ElementId != gain.ElementId
            || payload.Before.AttainedLevel != gain.AttainedLevel
            || payload.Before.Kind == "automatic-starting"
            || payload.Version == 1 && payload.Before.ModifierAtGain is null or < -5 or > 10
            || sourceSet is null
            || payload.SourcePreviewSets.Any(item => item is null || item.OperationIds is null)
            || !payload.SourcePreviewSets.Any(item => item.EntryId == payload.EntryId)
            || !payload.SourcePreviewSets.Select(item => item.EntryId)
                .SequenceEqual(payload.SourcePreviewSets.Select(item => item.EntryId).Distinct().Order()))
        {
            throw Invalid();
        }

        var starting = facts.Gains.Single(item => item.EntryId == entry.EntryId
            && item.Kind == "automatic-starting");
        if (!pack.Elements.TryGetValue(starting.ElementId, out var target)
            || target.Property<HitPointGainComponent>() is not { } mechanic
            || payload.ElementId != starting.ElementId || payload.GrantId != starting.GrantId
            || payload.Before.Kind is not ("fixed" or "physical-roll" or "application-roll")
            || payload.Before.RawInput is null or < 1 || payload.Before.RawInput > mechanic.Die
            || payload.Before.Kind == "fixed" && payload.Before.RawInput != mechanic.Fixed
            || (payload.Before.Kind == "application-roll") != payload.Before.RollOperationId.HasValue
            || payload.Before.RollOperationId == Guid.Empty || payload.Before.LastCorrectionOperationId == Guid.Empty
            || payload.Before.LastCorrectionOperationId.HasValue
                && payload.Before.RollOperationId != (payload.Before.Kind == "application-roll"
                    ? payload.Before.LastCorrectionOperationId : null)
            || payload.Version == 1 && payload.Before.AcceptedBase != HitPointGainMechanic.AcceptedBase(
                payload.Before.RawInput.Value, payload.Before.ModifierAtGain!.Value,
                payload.Before.Kind is "physical-roll" or "application-roll")
            || payload.ResolvedMethod is not ("fixed" or "physical-roll" or "application-roll")
            || payload.ResolvedRawInput < 1 || payload.ResolvedRawInput > mechanic.Die
            || intent.Method == "fixed"
                && (intent.RawInput != mechanic.Fixed || payload.ResolvedRawInput != mechanic.Fixed)
            || intent.Method == "physical-roll"
                && (intent.RawInput is not (>= 1) || intent.RawInput > mechanic.Die
                    || payload.ResolvedRawInput != intent.RawInput)
            || intent.Method == "application-roll" && intent.RawInput is not null
            || gain.State == "accepted" && gain.AcceptedBase != HitPointGainMechanic.AcceptedBase(
                payload.ResolvedRawInput, gain.ModifierAtGain!.Value,
                payload.ResolvedMethod is "physical-roll" or "application-roll")
            || gain.State == "pending" && (gain.ModifierAtGain is not null || gain.AcceptedBase is not null))
        {
            throw Invalid();
        }

        foreach (var source in payload.SourcePreviewSets)
        {
            var retained = facts.Entries.SingleOrDefault(item => item.EntryId == source.EntryId)?.SourcePreviewOperationIds;
            if (retained is null || source.OperationIds.Any(id => id == Guid.Empty)
                || !source.OperationIds.SequenceEqual(source.OperationIds.Distinct().Order())
                || source.OperationIds.Any(id => !retained.Contains(id)))
            {
                throw Invalid();
            }
        }
    }

    private static InvalidSavedBuildCompositionException Invalid()
    {
        return new("The authored gain correction does not match the retained operation evidence.");
    }
}
