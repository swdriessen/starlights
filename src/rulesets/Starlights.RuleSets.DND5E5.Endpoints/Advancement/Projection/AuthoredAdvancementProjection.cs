using System.Text.Json;
using Microsoft.AspNetCore.Http;
using Starlights.Modules.Characters.Data;
using Starlights.Modules.Characters.Domain.Building;
using Starlights.Modules.Characters.Domain.Characters;
using Starlights.Modules.Characters.Endpoints.Building;
using Starlights.RuleSets.DND5E5.Building;
using Starlights.RuleSets.DND5E5.Endpoints.Building;
using static Starlights.RuleSets.DND5E5.Endpoints.Advancement.Operations.AuthoredAdvancementOperations;

namespace Starlights.RuleSets.DND5E5.Endpoints.Advancement.Projection;

internal static class AuthoredAdvancementProjection
{
    internal static AuthoredOperationResponse ProjectOperation(Guid characterId, CharacterCapabilityOperationResult result,
        CharacterContentBinding content, long revision, AuthoredAdvancementCapabilityProvider provider,
        ICharacterBuildPolicyResolver policies)
    {
        var correction = IsCorrectionOperation(result.Operation);
        var operationKind = correction
            ? AuthoredAdvancementCapabilityProvider.CorrectionOperationKind : OperationKind;
        var payloadFingerprint = correction
            ? CorrectionPayload(result.Operation).FingerprintIntent()
            : Payload(result.Operation).FingerprintIntent();
        var payloadValid = correction
            ? ValidCorrectionLifecycle(CorrectionPayload(result.Operation), characterId,
                result.State.Character.OwnerId, content, revision, provider)
            : ValidLevelLifecycle(Payload(result.Operation), characterId, result.State.Character.OwnerId,
                content, revision, provider);
        if (!payloadValid || result.Operation.Fingerprint != CharacterOperationFingerprint.Create(
                characterId, operationKind, content, revision, payloadFingerprint))
        {
            throw new InvalidCharacterStateException("The saved authored operation payload is invalid.");
        }
        var previewGains = correction
            ? [CorrectionPreviewGain(CorrectionPayload(result.Operation))]
            : Payload(result.Operation).Gains;
        var lifecycle = result.Operation switch
        {
            CharacterPreviewOperation { LifecycleState: CharacterEditOperationLifecycle.PreviewReady } => "preview-ready",
            CharacterPreviewOperation { LifecycleState: CharacterEditOperationLifecycle.PreviewStale } => "preview-stale",
            CharacterPreviewOperation { LifecycleState: CharacterEditOperationLifecycle.PreviewCancelled } => "preview-cancelled",
            CharacterAcceptedOperationReceipt => "accepted",
            _ => throw new CharacterOperationConflictException()
        };
        return new(result.Operation.OperationId, lifecycle, revision,
            (result.Operation as CharacterAcceptedOperationReceipt)?.AcceptedRevision,
            Project(result.State, provider, policies), previewGains);
    }

    internal static AuthoredHitPointPreviewPayload Payload(CharacterOperationResult operation)
    {
        var raw = operation switch
        {
            CharacterPreviewOperation preview when preview.OperationKind == OperationKind => preview.CapabilityPayload,
            CharacterAcceptedOperationReceipt accepted when accepted.OperationKind == OperationKind => accepted.CapabilityPayload,
            _ => throw new CharacterOperationConflictException()
        };
        try { return AuthoredHitPointPreviewPayload.Deserialize(raw!); }
        catch (Exception exception) when (exception is JsonException or ArgumentException)
        {
            throw new InvalidCharacterStateException("The saved authored operation payload is invalid.");
        }
    }

    internal static bool IsCorrectionOperation(CharacterOperationResult operation)
    {
        return operation switch
        {
            CharacterPreviewOperation preview =>
                preview.OperationKind == AuthoredAdvancementCapabilityProvider.CorrectionOperationKind,
            CharacterAcceptedOperationReceipt accepted =>
                accepted.OperationKind == AuthoredAdvancementCapabilityProvider.CorrectionOperationKind,
            _ => false
        };
    }

    internal static AuthoredGainCorrectionPayload CorrectionPayload(CharacterOperationResult operation)
    {
        var raw = operation switch
        {
            CharacterPreviewOperation preview when preview.OperationKind
                == AuthoredAdvancementCapabilityProvider.CorrectionOperationKind => preview.CapabilityPayload,
            CharacterAcceptedOperationReceipt accepted when accepted.OperationKind
                == AuthoredAdvancementCapabilityProvider.CorrectionOperationKind => accepted.CapabilityPayload,
            _ => throw new CharacterOperationConflictException()
        };
        try { return AuthoredGainCorrectionPayload.Deserialize(raw!); }
        catch (Exception exception) when (exception is JsonException or ArgumentException)
        {
            throw new InvalidCharacterStateException("The saved authored correction payload is invalid.");
        }
    }

    internal static bool ValidLevelLifecycle(AuthoredHitPointPreviewPayload payload, Guid characterId,
        Guid ownerId, CharacterContentBinding content, long revision,
        AuthoredAdvancementCapabilityProvider provider)
    {
        return payload.OperationId != Guid.Empty && payload.CharacterId == characterId
            && payload.OwnerId == ownerId && payload.Content == content && payload.ExpectedRevision == revision
            && payload.RawPackSha256 == provider.ExpectedRawPackSha256
            && payload.OperationId != Guid.Empty;
    }

    internal static bool ValidCorrectionLifecycle(AuthoredGainCorrectionPayload payload, Guid characterId,
        Guid ownerId, CharacterContentBinding content, long revision,
        AuthoredAdvancementCapabilityProvider provider)
    {
        return payload.Version is 1 or 2 && payload.OperationId != Guid.Empty
            && payload.CharacterId == characterId && payload.OwnerId == ownerId
            && payload.Content == content && payload.ExpectedRevision == revision
            && payload.RawPackSha256 == provider.ExpectedRawPackSha256
            && payload.OriginalIntent is not null
            && payload.OriginalIntent.OperationId == payload.OperationId
            && payload.OriginalIntent.ExpectedRevision == revision
            && payload.OriginalIntent.ExpectedContent == content;
    }

    private static AuthoredHitPointPreviewPayload.GainItem CorrectionPreviewGain(
        AuthoredGainCorrectionPayload payload)
    {
        return new(payload.Before.GainId, payload.AttainedLevel, payload.ResolvedMethod,
            payload.ResolvedRawInput);
    }

    internal static AuthoredBuildResponse Project(CharacterEditState state, AuthoredAdvancementCapabilityProvider provider,
        ICharacterBuildPolicyResolver policies)
    {
        var build = state.Character.Build!;
        var rules = (BuildRules)policies.ValidatePinnedState(build.RulesetId, build.Content, build.Composition);
        var facts = BuildRules.Facts(build.Composition).AuthoredAdvancement!;
        var entry = facts.Entries.SingleOrDefault(value => value.Active);
        var options = entry is null ? null : provider.ReadLevelOptions(build.Composition, entry.EntryId, entry.Level);
        var view = rules.View(build.Composition);
        var statistic = options is null ? null : view.Statistics.SingleOrDefault(value => value.Id == options.Target);
        var issues = view.ReadinessIssues.Concat(statistic?.CalculationIssues ?? []).Distinct().ToArray();
        return new(state.Revision, build.Content, facts.Entries, facts.Gains, options,
            statistic?.Value, issues);
    }
}
