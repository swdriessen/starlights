using System.Collections.Immutable;
using System.Security.Cryptography;
using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.Data.SqlClient;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Starlights.Modules.Characters.Data.ContentMigration;
using Starlights.Modules.Characters.Domain.Building;
using Starlights.Modules.Characters.Domain.Building.Migration;
using Starlights.Modules.Characters.Domain.Characters;

namespace Starlights.Modules.Characters.Data.EntityFramework.Building.Migration;

internal sealed class CharacterMigrationStore(
    IDbContextFactory<CharactersContext> factory,
    CharacterRulesets rulesets,
    IPersistedCompositionContentValidatorResolver validators,
    IEnumerable<CharacterMigrationDescriptor> descriptors,
    IEnumerable<ICharacterMigrationPlanner> planners,
    IServiceProvider services,
    IDataProtectionProvider protection,
    TimeProvider clock) : ICharacterMigrationStore
{
    private const string _kind = "character-content-migration:us04-v1";
    private readonly CharacterMigrationDescriptor[] _descriptors = descriptors.ToArray();
    private readonly ICharacterMigrationPlanner[] _planners = planners.ToArray();
    private readonly IDataProtector _protector = protection.CreateProtector("Starlights.Characters.ContentMigration", "approval-v3-r7");
    private static readonly JsonSerializerOptions _json = new()
    {
        UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow,
        AllowDuplicateProperties = false,
        RespectRequiredConstructorParameters = true
    };

    public async Task<CharacterMigrationPreview> PreviewAsync(Guid characterId, Guid ownerId, Guid operationId,
        CharacterMigrationPair pair, CancellationToken cancellationToken)
    {
        ValidateIds(characterId, ownerId, operationId);
        await using var context = await factory.CreateDbContextAsync(cancellationToken);
        if (!context.Database.IsSqlServer() && !context.Database.IsSqlite())
        {
            return Blocked("migration-provider-unsupported");
        }
        CharacterMigrationSource? source;
        bool operationExists;
        await using (var snapshot = await MigrationLocks.BeginAsync(context, cancellationToken))
        {
            await MigrationLocks.LockCharacterAsync(context, characterId, cancellationToken);
            source = await ReadSourceAsync(context, characterId, ownerId, true, cancellationToken);
            operationExists = await context.Set<CharacterEditOperationRecord>().AnyAsync(
                record => record.CharacterId == new CharacterId(characterId) && record.OperationId == operationId,
                cancellationToken);
        }
        if (source is null || source.LegacyClassCount != 0 || source.Content != pair.Source
            || source.RulesetId != pair.RulesetId || source.Revision == long.MaxValue
            || operationExists)
        {
            return Blocked("source-or-operation-unresolved");
        }
        if (!TryResolve(pair, out var descriptor, out var planner, out var detailValidator))
        {
            return Blocked("migration-planner-unavailable");
        }
        var prepared = await PlanAsync(source, operationId, descriptor!, planner!, detailValidator!, cancellationToken);
        if (prepared is null)
        {
            return Blocked("migration-candidate-unresolved");
        }
        var approval = prepared.Value.Approval;
        var previewContext = new CharacterMigrationPreviewContext(descriptor!.Pair, source.Revision,
            descriptor.Source.Sha256, descriptor.Target.Sha256, approval is null ? "blocked" : "ready",
            prepared.Value.Preview);
        return new(approval is null ? null : _protector.Protect(JsonSerializer.Serialize(approval, _json)),
            prepared.Value.Issues) { Context = previewContext };
    }

    public async Task<CharacterMigrationReceipt> ConfirmAsync(Guid characterId, Guid ownerId, Guid operationId,
        string approvalToken, CancellationToken cancellationToken)
    {
        ValidateIds(characterId, ownerId, operationId);
        MigrationApproval approval;
        try
        {
            approval = JsonSerializer.Deserialize<MigrationApproval>(_protector.Unprotect(approvalToken), _json)
                ?? throw new CharacterOperationConflictException();
        }
        catch (Exception exception) when (exception is CryptographicException or JsonException or ArgumentException)
        {
            throw new CharacterOperationConflictException();
        }
        if (approval.CharacterId != characterId || approval.OwnerId != ownerId || approval.OperationId != operationId)
        {
            throw new CharacterOperationConflictException();
        }
        CharacterMigrationReceipt? replay;
        try
        {
            replay = await FindReceiptAsync(characterId, ownerId, operationId, cancellationToken);
        }
        catch (CharacterOperationConflictException)
        {
            throw;
        }
        catch (Exception exception)
        {
            throw new CharacterOperationOutcomeUnknownException(exception);
        }
        if (replay is not null)
        {
            return MatchReplay(replay, approval);
        }

        var serialized = false;
        var commitAttempted = false;
        try
        {
            await using var context = await factory.CreateDbContextAsync(cancellationToken);
            await using var transaction = await MigrationLocks.BeginAsync(context, cancellationToken);
            await MigrationLocks.LockCharacterAsync(context, characterId, cancellationToken);
            serialized = true;
            // Recheck after serialization, before returning expiry/stale/changed-input outcomes.
            var existing = await ReadReceiptAsync(context, characterId, ownerId, operationId, cancellationToken);
            if (existing is not null)
            {
                return MatchReplay(existing, approval);
            }
            var source = await ReadSourceAsync(context, characterId, ownerId, true, cancellationToken);
            if (source is null || source.LegacyClassCount != 0 || source.Revision != approval.ExpectedRevision
                || source.Content != approval.Pair.Source || source.RulesetId != approval.Pair.RulesetId
                || approval.ExpiresAt <= clock.GetUtcNow()
                || SourceHash(source) != approval.SourceHash
                || !TryResolve(approval.Pair, out var descriptor, out var planner, out var detailValidator))
            {
                throw new CharacterOperationConflictException();
            }
            var prepared = await PlanAsync(source, operationId, descriptor!, planner!, detailValidator!, cancellationToken);
            if (prepared is null || prepared.Value.Approval is null
                || prepared.Value.Approval.Fingerprint != approval.Fingerprint
                || prepared.Value.Approval.SourceDigest != approval.SourceDigest
                || prepared.Value.Approval.TargetDigest != approval.TargetDigest
                || prepared.Value.Approval.CandidateHash != approval.CandidateHash
                || prepared.Value.Approval.IdentityMaterial != approval.IdentityMaterial
                || approval.ExpiresAt <= clock.GetUtcNow())
            {
                throw new CharacterOperationConflictException();
            }
            var nextRevision = checked(source.Revision + 1);
            var updated = await context.Set<CharacterBuildRecord>()
                .Where(record => record.CharacterId == new CharacterId(characterId)
                    && record.Character.OwnerId == ownerId
                    && record.Revision == approval.ExpectedRevision
                    && record.PackId == approval.Pair.Source.PackId
                    && record.PackVersion == approval.Pair.Source.PackVersion
                    && record.CharacterElementId == approval.Pair.Source.CharacterElementId)
                .ExecuteUpdateAsync(setters => setters
                    .SetProperty(record => record.PackId, approval.Pair.Target.PackId)
                    .SetProperty(record => record.PackVersion, approval.Pair.Target.PackVersion)
                    .SetProperty(record => record.CharacterElementId, approval.Pair.Target.CharacterElementId)
                    .SetProperty(record => record.Composition, prepared.Value.Composition)
                    .SetProperty(record => record.Revision, nextRevision)
                    .SetProperty(record => record.Status, CharacterEditOperationStatuses.Pending)
                    .SetProperty(record => record.OperationId, operationId)
                    .SetProperty(record => record.Failure, (string?)null)
                    .SetProperty(record => record.Sheet, (string?)null)
                    .SetProperty(record => record.SheetRevision, (long?)null), cancellationToken);
            if (updated != 1)
            {
                throw new CharacterOperationConflictException();
            }
            var record = new CharacterEditOperationRecord
            {
                CharacterId = new CharacterId(characterId), OperationId = operationId,
                OwnerIdAtAcceptance = ownerId, Revision = nextRevision,
                Fingerprint = approval.Fingerprint, FingerprintVersion = 3,
                OperationOrigin = CharacterEditOperationOrigins.Preview, OperationKind = _kind,
                ExpectedRevision = source.Revision, LifecycleState = CharacterEditOperationLifecycle.Accepted,
                Status = CharacterEditOperationStatuses.Pending,
                CapabilityPayload = prepared.Value.Outcome,
                CapabilityPayloadDigest = CharacterOperationPayload.Digest(prepared.Value.Outcome)
            };
            record.ValidateLifecycle();
            context.Add(record);
            await context.SaveChangesAsync(cancellationToken);
            commitAttempted = true;
            await transaction.CommitAsync(cancellationToken);
            return Receipt(record);
        }
        catch (Exception exception)
        {
            // Both disposed contexts/transactions have released locks before a fresh lookup.
            // A lost commit response, receipt race, timeout or rollback must retain the key.
            CharacterMigrationReceipt? outcome;
            try
            {
                outcome = await FindReceiptAsync(characterId, ownerId, operationId, CancellationToken.None);
            }
            catch (CharacterOperationConflictException)
            {
                throw;
            }
            catch (Exception lookupException)
            {
                throw new CharacterOperationOutcomeUnknownException(new AggregateException(exception, lookupException));
            }
            if (outcome is not null)
            {
                return MatchReplay(outcome, approval);
            }
            // A fresh RCSI lookup cannot see a competing uncommitted receipt. Without
            // serialization, or after a timeout/deadlock loses that protection, absence
            // does not establish rejection: another confirmation may still commit.
            if (serialized && !commitAttempted && !IsUncertainTransactionFailure(exception))
            {
                throw;
            }
            throw new CharacterOperationOutcomeUnknownException(exception);
        }
    }

    private static bool IsUncertainTransactionFailure(Exception exception)
    {
        return exception is OperationCanceledException
            || exception is SqlException { Number: -2 or 1205 or 1222 }
            || exception is SqliteException { SqliteErrorCode: 5 or 6 }
            || (exception.InnerException is { } inner && IsUncertainTransactionFailure(inner));
    }

    public async Task<CharacterMigrationReceipt?> FindReceiptAsync(Guid characterId, Guid ownerId, Guid operationId,
        CancellationToken cancellationToken)
    {
        ValidateIds(characterId, ownerId, operationId);
        await using var context = await factory.CreateDbContextAsync(cancellationToken);
        return await ReadReceiptAsync(context, characterId, ownerId, operationId, cancellationToken);
    }

    private bool TryResolve(CharacterMigrationPair pair, out CharacterMigrationDescriptor? descriptor,
        out ICharacterMigrationPlanner? planner, out ICharacterMigrationPreviewDetailValidator? detailValidator)
    {
        if (rulesets.Contains(pair.RulesetId)
            && rulesets.GetRequired(pair.RulesetId) is IRequiredOperationEvidenceValidation evidencePolicy
            && (evidencePolicy.RequiredOperationEvidenceValidatorFor(pair.Source) is not null
                || evidencePolicy.RequiredOperationEvidenceValidatorFor(pair.Target) is not null))
        {
            descriptor = null;
            planner = null;
            detailValidator = null;
            return false;
        }
        var matches = _descriptors.Where(value => value.Pair == pair).ToArray();
        var providers = _planners.Where(value => value.Pair == pair).ToArray();
        var detailProviders = services.GetServices<ICharacterMigrationPreviewDetailValidator>()
            .Where(value => value.Pair == pair).ToArray();
        descriptor = matches.Length == 1 ? matches[0] : null;
        planner = providers.Length == 1 ? providers[0] : null;
        detailValidator = detailProviders.Length == 1 ? detailProviders[0] : null;
        return descriptor is not null && planner is not null && detailValidator is not null && pair.Source != pair.Target
            && !string.IsNullOrWhiteSpace(pair.RulesetId) && !string.IsNullOrWhiteSpace(pair.PolicyVersion)
            && pair.SchemaVersion > 0;
    }

    private async Task<(MigrationApproval? Approval, string Composition, string Outcome,
        IReadOnlyList<CharacterMigrationIssue> Issues, CharacterMigrationPreviewInfo Preview)?> PlanAsync(CharacterMigrationSource source, Guid operationId,
        CharacterMigrationDescriptor descriptor, ICharacterMigrationPlanner planner,
        ICharacterMigrationPreviewDetailValidator detailValidator, CancellationToken cancellationToken)
    {
        var sourceBytes = await ArtifactAsync(descriptor.Source, cancellationToken);
        var targetBytes = await ArtifactAsync(descriptor.Target, cancellationToken);
        var sourceHash = SourceHash(source);
        var plan = await planner.PlanAsync(new(source, operationId, sourceHash,
            descriptor.Source.Sha256, descriptor.Target.Sha256), sourceBytes, targetBytes, cancellationToken);
        if (plan is null || plan.Issues is null
            || plan.Issues.Any(value => value is null
                || string.IsNullOrWhiteSpace(value.Code) || string.IsNullOrWhiteSpace(value.Path))
            || string.IsNullOrWhiteSpace(plan.CanonicalMaterial) || string.IsNullOrWhiteSpace(plan.IdentityMaterial)
            || string.IsNullOrWhiteSpace(plan.OutcomePayload)
            || plan.Preview is not { } preview
            || preview.SourceClassification is not ("applicable" or "not-applicable" or "invalid" or "unresolved")
            || preview.TargetValidation is not ("valid" or "invalid" or "unresolved" or "not-evaluated")
            || string.IsNullOrWhiteSpace(preview.DetailKind) || preview.DetailVersion < 1
            || preview.Detail.ValueKind != JsonValueKind.Object)
        {
            return null;
        }
        var safePreview = preview with { Detail = preview.Detail.Clone() };
        if (!detailValidator.IsAllowed(safePreview))
        {
            return null;
        }
        if (plan.Composition is null || plan.Issues.Any(value => value.Blocking)
            || preview.SourceClassification != "applicable" || preview.TargetValidation != "valid")
        {
            var blockingIssues = plan.Issues.Any(value => value.Blocking)
                ? plan.Issues.ToArray()
                : plan.Issues.Append(new CharacterMigrationIssue("migration-candidate-unresolved", "Migration", true))
                    .ToArray();
            return (null, "", "", Array.AsReadOnly(blockingIssues), safePreview);
        }
        var ruleset = rulesets.GetRequired(descriptor.Pair.RulesetId);
        if (ruleset.CompositionType != plan.Composition.GetType()
            || ruleset is not IPersistedCharacterCompositionDecoder decoder)
        {
            throw new CharacterOperationConflictException();
        }
        var composition = JsonSerializer.Serialize(plan.Composition, plan.Composition.GetType(), _json);
        var decoded = decoder.DeserializePersistedComposition(composition);
        _ = new CharacterBuild(ruleset, descriptor.Pair.Target, decoded);
        CharacterReconstitution.ValidatePersistedContent(ruleset, descriptor.Pair.Target, decoded, validators,
            descriptor.Target.Sha256, digest => CharacterCompositionValidationContext.Tentative(
                source.CharacterId, source.OwnerId, descriptor.Pair.RulesetId, descriptor.Pair.Target,
                digest, EditAcceptanceCandidate.Create(operationId, source.Revision), migrationCandidate: true));
        using var outcomeJson = JsonDocument.Parse(plan.OutcomePayload);
        var outcome = JsonSerializer.Serialize(new
        {
            SchemaVersion = 1, OwnerIdAtAcceptance = source.OwnerId, source.CharacterId, OperationId = operationId,
            ExpectedRevision = source.Revision, AcceptedRevision = checked(source.Revision + 1),
            descriptor.Pair, descriptor.Source.Sha256, TargetSha256 = descriptor.Target.Sha256,
            plan.IdentityMaterial, PlannerOutcome = outcomeJson.RootElement
        }, _json);
        var candidateHash = MigrationFingerprint.Hash(composition, JsonSerializer.Serialize(plan.Issues, _json),
            plan.CanonicalMaterial, plan.IdentityMaterial, outcome, JsonSerializer.Serialize(safePreview, _json));
        var fingerprint = MigrationFingerprint.Hash("character-content-migration:fingerprint-v3", _kind,
            source.OwnerId.ToString("D"), source.CharacterId.ToString("D"), operationId.ToString("D"),
            source.Revision.ToString(System.Globalization.CultureInfo.InvariantCulture),
            JsonSerializer.Serialize(descriptor.Pair, _json), descriptor.Source.Sha256, descriptor.Target.Sha256,
            sourceHash, candidateHash, plan.IdentityMaterial);
        return (new MigrationApproval
        {
            CharacterId = source.CharacterId, OwnerId = source.OwnerId, OperationId = operationId,
            Pair = descriptor.Pair, ExpectedRevision = source.Revision,
            SourceDigest = descriptor.Source.Sha256, TargetDigest = descriptor.Target.Sha256,
            SourceHash = sourceHash, CandidateHash = candidateHash, IdentityMaterial = plan.IdentityMaterial,
            Fingerprint = fingerprint, ExpiresAt = clock.GetUtcNow().AddMinutes(10)
        }, composition, outcome, Array.AsReadOnly(plan.Issues.ToArray()), safePreview);
    }

    private static async Task<ImmutableArray<byte>> ArtifactAsync(CharacterMigrationArtifact artifact, CancellationToken cancellationToken)
    {
        var bytes = (await artifact.LoadAsync(cancellationToken)).ToArray();
        if (artifact.Sha256.Length != 64 || Convert.ToHexString(SHA256.HashData(bytes)) != artifact.Sha256)
        {
            throw new CharacterOperationConflictException();
        }
        return ImmutableArray.Create(bytes);
    }

    private static string SourceHash(CharacterMigrationSource source)
    {
        return MigrationFingerprint.Hash("character-content-migration:protected-source-v1",
            JsonSerializer.Serialize(source, _json), source.LegacyClassCount == 0 ? "legacy-class-absent" : "legacy-class-present");
    }

    private static async Task<CharacterMigrationSource?> ReadSourceAsync(CharactersContext context, Guid characterId,
        Guid ownerId, bool locked, CancellationToken cancellationToken)
    {
        var build = await context.Set<CharacterBuildRecord>().AsNoTracking().Include(value => value.Character)
            .SingleOrDefaultAsync(value => value.CharacterId == new CharacterId(characterId)
                && value.Character.OwnerId == ownerId, cancellationToken);
        if (build is null)
        {
            return null;
        }
        var count = await MigrationLocks.ReadLegacyCountAsync(context, characterId, locked, cancellationToken);
        return new()
        {
            CharacterId = characterId, OwnerId = build.Character.OwnerId, RulesetId = build.Character.RulesetId!,
            Name = build.Character.Name, Content = new(build.PackId, build.PackVersion, build.CharacterElementId),
            Revision = build.Revision, Composition = build.Composition, NavigationJson = build.NavigationJson,
            Status = build.Status, OperationId = build.OperationId, Failure = build.Failure,
            Sheet = build.Sheet, SheetRevision = build.SheetRevision, LegacyClassCount = count
        };
    }

    private static async Task<CharacterMigrationReceipt?> ReadReceiptAsync(CharactersContext context, Guid characterId,
        Guid ownerId, Guid operationId, CancellationToken cancellationToken)
    {
        var record = await context.Set<CharacterEditOperationRecord>().AsNoTracking()
            .SingleOrDefaultAsync(value => value.CharacterId == new CharacterId(characterId)
                && value.OperationId == operationId && context.Set<Character>()
                    .Any(character => character.Id == value.CharacterId && character.OwnerId == ownerId), cancellationToken);
        if (record is null)
        {
            return null;
        }
        if (record.FingerprintVersion != 3 || record.OwnerIdAtAcceptance != ownerId)
        {
            throw new CharacterOperationConflictException();
        }
        return Receipt(record);
    }

    internal static CharacterMigrationReceipt Receipt(CharacterEditOperationRecord record)
    {
        record.ValidateLifecycle();
        return new(record.OperationId, record.Fingerprint, record.OwnerIdAtAcceptance!.Value,
            record.ExpectedRevision!.Value, record.Revision!.Value, record.CapabilityPayload!, record.CapabilityPayloadDigest!);
    }

    private static CharacterMigrationReceipt MatchReplay(CharacterMigrationReceipt receipt, MigrationApproval approval)
    {
        return receipt.Fingerprint == approval.Fingerprint && receipt.OwnerIdAtAcceptance == approval.OwnerId
            && receipt.ExpectedRevision == approval.ExpectedRevision
            ? receipt : throw new CharacterOperationConflictException();
    }

    private static CharacterMigrationPreview Blocked(string code)
    {
        return new(null, [new(code, "Migration", true)]);
    }

    private static void ValidateIds(Guid characterId, Guid ownerId, Guid operationId)
    {
        if (characterId == Guid.Empty || ownerId == Guid.Empty || operationId == Guid.Empty)
        {
            throw new ArgumentException("Authenticated owner, Character and operation identities are required.");
        }
    }
}
