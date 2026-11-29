using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Microsoft.Extensions.Logging;
using Starlights.Modules.Characters.Data;
using Starlights.Modules.Characters.Domain;
using Starlights.Modules.Characters.Domain.Building;
using Starlights.Modules.Characters.Domain.Characters;
using Starlights.Platform.Hosting;
using Starlights.RuleSets.DND5E5.Building;
using Starlights.RuleSets.DND5E5.Content;

namespace Starlights.Modules.Characters.Endpoints.Building;

internal sealed class CharacterBuildWorkflows(ICurrentUser user, ICharacterEditStore store, CharacterMechanics mechanics,
    ICharacterSheetCalculation calculation, ICharacterBuildNotifications notifications, ILogger<CharacterBuildWorkflows> logger,
    IEnumerable<ICharacterCompositionReconcilerResolver> reconcilerResolvers,
    ICharacterOwnedSnapshotReader snapshots, ICharacterBuildSnapshotProjector projector)
    : ICharacterBuildWorkflows, ICharacterCapabilityEditCoordinator
{
    private Guid OwnerId => user.UserId ?? throw new InvalidOperationException("Authenticated Character access is required.");

    public async Task<CharacterBuildResponse?> GetAsync(Guid characterId, CancellationToken cancellationToken)
    {
        var state = await snapshots.ReadAsync(characterId, cancellationToken);
        return state is null ? null : Snapshot(state);
    }
    public async Task<CharacterBuildResponse?> EditAsync(Guid characterId, ICharacterEditRequest request, CancellationToken cancellationToken)
    {
        using var activity = CharactersInstrumentation.StartActivity("Character.Edit");
        var state = await snapshots.ReadAsync(characterId, cancellationToken);
        if (state is null) return null;
        var character = state.Character;
        var build = character.Build
            ?? throw new CharacterBuildUnsupportedException();
        var rules = mechanics.ValidatePinnedState(build.RulesetId, build.Content, build.Composition);
        var initialStage = mechanics.View(rules, build.Composition).Stages.FirstOrDefault()
            ?? throw new CharacterBuildUnsupportedException();
        character.EnsureNavigation(initialStage.Id);
        if (request.ExpectedRevision < 0 || request.ExpectedRevision == long.MaxValue || request.OperationId == Guid.Empty)
            throw new CharacterRequestException("A valid expected revision and operation identity are required.");
        var fingerprint = Fingerprint(request);
        var receipt = await store.FindOperationAsync(characterId, OwnerId, request.OperationId, cancellationToken);
        if (receipt is not null)
        {
            if (receipt.Fingerprint != fingerprint) throw new CharacterRevisionConflictException();
            // Return a fresh authoritative read, but never relabel a later revision as this operation's acceptance.
            return Snapshot((await store.ReadAsync(characterId, OwnerId, cancellationToken))!) with { AcceptedRevision = receipt.AcceptedRevision };
        }
        if (state.Revision != request.ExpectedRevision) throw new CharacterRevisionConflictException();
        var resolvers = reconcilerResolvers.ToArray();
        if (resolvers.Length > 1)
        {
            throw new InvalidOperationException("Composition reconciliation is ambiguous.");
        }
        var reconciler = resolvers.SingleOrDefault()?.Resolve(build.RulesetId, build.Content, build.Composition.GetType());
        try
        {
            switch (request)
            {
                case RecordCharacterChoiceRequest choice when !string.IsNullOrWhiteSpace(choice.SelectionId) && choice.Answers is not null:
                    character.RecordChoice(rules, choice.SelectionId, choice.Answers, reconciler); break;
                case SaveCharacterNavigationRequest navigation when !string.IsNullOrWhiteSpace(navigation.LastStageId):
                    if (!mechanics.View(rules, build.Composition).Stages.Any(stage => stage.Id == navigation.LastStageId))
                        throw new CharacterRequestException("The selected build stage is unavailable.");
                    character.SetLastStage(navigation.LastStageId);
                    break;
                case SaveCharacterDetailsRequest details:
                    character.SetDetails(new(details.Concept, details.Appearance, details.Personality, details.Backstory));
                    break;
                case SetCharacterSourcesRequest sources when sources.SourceIds is not null:
                    character.SetSourceRestrictions(rules, sources.SourceIds, reconciler);
                    break;
                case SetCharacterOptionRequest option when !string.IsNullOrWhiteSpace(option.OfferId):
                    character.SetCharacterOptionOverride(rules, option.OfferId, option.Override, reconciler);
                    break;
                case AssignCharacterAbilitiesRequest abilities when abilities.Inputs is not null:
                    character.AssignAbilityScores(rules, abilities.Inputs, reconciler); break;
                case ChangeCharacterAbilityGenerationRequest generation when !string.IsNullOrWhiteSpace(generation.Method):
                    var facts = BuildRules.Facts(character.Build!.Composition);
                    if ((generation.Reroll || generation.Method != facts.AbilityGeneration.Method && facts.Inputs.Count > 0)
                        && !generation.ConfirmReplacement)
                        throw new CharacterRequestException("Confirm replacing the current ability assignments or rolled results.");
                    character.ChangeAbilityGeneration(rules, generation.Method, generation.Reroll, reconciler); break;
                case ClaimCharacterEquipmentRequest claim when !string.IsNullOrWhiteSpace(claim.SelectionId):
                    character.ClaimEquipment(rules, claim.SelectionId, reconciler); break;
                case EquipCharacterRequest equipment:
                    character.Equip(rules, equipment.ArmorId, equipment.WeaponId, reconciler); break;
                case NameCharacterRequest name:
                    character.Rename(name.Name); break;
                default: throw new CharacterRequestException("The named action's input is incomplete.");
            }
        }
        catch (ArgumentException exception) when (request is AssignCharacterAbilitiesRequest or ChangeCharacterAbilityGenerationRequest)
        {
            throw new CharacterRequestException(exception.Message);
        }
        catch (ArgumentException) { throw new CharacterRequestException("The named action's input is invalid."); }
        if (!await store.AcceptAsync(character, request.ExpectedRevision, request.OperationId, fingerprint, cancellationToken))
        {
            receipt = await store.FindOperationAsync(characterId, OwnerId, request.OperationId, cancellationToken);
            if (receipt is null || receipt.Fingerprint != fingerprint) throw new CharacterRevisionConflictException();
            return Snapshot((await store.ReadAsync(characterId, OwnerId, cancellationToken))!) with { AcceptedRevision = receipt.AcceptedRevision };
        }
        var revision = request.ExpectedRevision + 1;
        await CompleteAcceptedAsync(characterId, request.OperationId, revision, character, rules);
        return Snapshot((await store.ReadAsync(characterId, OwnerId, CancellationToken.None))!) with { AcceptedRevision = revision };
    }

    public async Task<CharacterCapabilityEditResult?> EditAsync<TCommand>(
        Guid characterId, ICharacterCapabilityEditRequest request, TCommand command,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        using var activity = CharactersInstrumentation.StartActivity("Character.CapabilityEdit");
        var state = await snapshots.ReadAsync(characterId, cancellationToken);
        if (state is null)
        {
            return null;
        }

        var character = state.Character;
        var build = character.Build ?? throw new CharacterBuildUnsupportedException();
        var rules = mechanics.ValidatePinnedState(build.RulesetId, build.Content, build.Composition);
        if (request.ExpectedContent is null || request.ExpectedRevision < 0
            || request.ExpectedRevision == long.MaxValue || request.OperationId == Guid.Empty)
        {
            throw new CharacterRequestException("A valid expected revision and operation identity are required.");
        }

        var fingerprint = Fingerprint(request);
        var receipt = await store.FindOperationAsync(characterId, OwnerId, request.OperationId, cancellationToken);
        if (receipt is not null)
        {
            if (receipt.Fingerprint != fingerprint)
            {
                throw new CharacterCapabilityEditConflictException("character.operation-id-reuse");
            }

            var current = await snapshots.ReadAsync(characterId, cancellationToken);
            return current is null ? null : new(current, receipt.AcceptedRevision);
        }

        if (build.Content != request.ExpectedContent)
        {
            throw new CharacterCapabilityEditConflictException("character.content-changed");
        }

        if (state.Revision != request.ExpectedRevision)
        {
            throw new CharacterCapabilityEditConflictException("character.stale-revision");
        }

        var resolvers = reconcilerResolvers.ToArray();
        if (resolvers.Length > 1)
        {
            throw new InvalidOperationException("Composition reconciliation is ambiguous.");
        }

        var reconciler = resolvers.SingleOrDefault()?.Resolve(build.RulesetId, build.Content, build.Composition.GetType());
        if (reconciler is not ICharacterCompositionEdit<TCommand> edit)
        {
            throw new CharacterCapabilityEditConflictException("character.capability-unavailable");
        }

        var initialStage = mechanics.View(rules, build.Composition).Stages.FirstOrDefault()
            ?? throw new CharacterBuildUnsupportedException();
        character.EnsureNavigation(initialStage.Id);
        character.ApplyCompositionEdit(rules, edit, command, reconciler);
        if (!await store.AcceptAsync(character, request.ExpectedRevision, request.OperationId, fingerprint, cancellationToken))
        {
            receipt = await store.FindOperationAsync(characterId, OwnerId, request.OperationId, cancellationToken);
            if (receipt is null)
            {
                throw new CharacterCapabilityEditConflictException("character.stale-revision");
            }

            if (receipt.Fingerprint != fingerprint)
            {
                throw new CharacterCapabilityEditConflictException("character.operation-id-reuse");
            }

            var current = await snapshots.ReadAsync(characterId, cancellationToken);
            return current is null ? null : new(current, receipt.AcceptedRevision);
        }

        var revision = request.ExpectedRevision + 1;
        await CompleteAcceptedAsync(characterId, request.OperationId, revision, character, rules);
        var completed = await snapshots.ReadAsync(characterId, CancellationToken.None);
        return completed is null ? null : new(completed, revision);
    }

    private async Task CompleteAcceptedAsync(Guid characterId, Guid operationId, long revision,
        Character character, BuildRules rules)
    {
        // After the atomic acceptance boundary, browser disconnect/sign-out cannot cancel the calculation or its durable outcome.
        await NotifySafelyAsync(characterId, OwnerId, revision, "pending");
        string? sheet = null, failure = null;
        try
        {
            var composition = character.Build!.Composition;
            var facts = BuildRules.Facts(composition);
            var view = await calculation.CalculateAsync(rules, composition);
            if (mechanics.CanCacheSheet(view, facts))
            {
                sheet = JsonSerializer.Serialize(Sheet(view, facts));
            }
        }
        catch (Exception)
        {
            failure = "Calculation failed. Submit an edit to recalculate.";
            logger.LogWarning("Calculation failed for Character {CharacterId} revision {Revision}", characterId, revision);
        }
        await store.CompleteAsync(characterId, revision, operationId, sheet, failure, CancellationToken.None);
        await NotifySafelyAsync(characterId, OwnerId, revision, failure is null ? "ready" : "failed");
    }

    private async Task NotifySafelyAsync(Guid characterId, Guid ownerId, long revision, string status)
    {
        try { await notifications.ChangedAsync(ownerId, characterId, revision, status); }
        catch (Exception) { logger.LogWarning("Character invalidation delivery failed for {CharacterId} revision {Revision}", characterId, revision); }
    }

    private CharacterBuildResponse Snapshot(CharacterEditState state)
    {
        var build = state.Character.Build!;
        var rules = mechanics.ValidatePinnedState(build.RulesetId, build.Content, build.Composition);
        return projector.Project(state, rules);
    }

    private static CharacterReasonResponse Reason(EligibilityReason reason)
        => new(reason.Code, reason.Message, new(reason.Subject.Kind, reason.Subject.Id, reason.Subject.OriginId),
            reason.Dependencies.Select(dependency => new CharacterReasonSubjectResponse(
                dependency.Kind, dependency.Id, dependency.OriginId)).ToArray());

    private static CharacterSheetResponse Sheet(BuildView view, BuildFacts facts) => new(
        view.Statistics.Select(statistic => new CharacterStatisticResponse(statistic.Id, statistic.Name, statistic.Value, statistic.Sources)
        {
            Issues = statistic.CalculationIssues.Select(Reason).ToArray()
        }).ToArray(),
        view.Attacks.Select(attack => new CharacterAttackResponse(attack.Name, attack.ToHit, attack.Damage, attack.Mastery)).ToArray(),
        view.Entries.Select(entry => new CharacterSheetEntryResponse(entry.Name, entry.Description, entry.Usage, entry.Id)).ToArray(),
        facts.Receipts.Sum(receipt => receipt.Gold));

    private static string Fingerprint(ICharacterEditRequest request)
    {
        var raw = JsonSerializer.SerializeToElement(request, request.GetType());
        string Canonical(JsonElement element) => element.ValueKind switch
        {
            JsonValueKind.Object => "{" + string.Join(",", element.EnumerateObject().OrderBy(property => property.Name, StringComparer.Ordinal)
                .Select(property => JsonSerializer.Serialize(property.Name) + ":" + Canonical(property.Value))) + "}",
            JsonValueKind.Array => "[" + string.Join(",", element.EnumerateArray().Select(Canonical)) + "]",
            _ => element.GetRawText()
        };
        return Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(request.GetType().Name + Canonical(raw))));
    }
}
