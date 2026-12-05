using System.Text.Json;
using System.Text.Json.Serialization;
using Starlights.Modules.Characters.Domain.Building;

namespace Starlights.RuleSets.DND5E5.Building;

[JsonConverter(typeof(StrictMigrationEnumConverter<FighterMigrationBaselineStatus>))]
internal enum FighterMigrationBaselineStatus
{
    Pending = 1,
    Resolved
}

[JsonConverter(typeof(StrictMigrationEnumConverter<FighterMigrationBaselineMethod>))]
internal enum FighterMigrationBaselineMethod
{
    StartingMigrationBaseline = 1
}

[JsonConverter(typeof(StrictMigrationEnumConverter<FighterMigrationRuleInputKind>))]
internal enum FighterMigrationRuleInputKind
{
    RuleConstant = 1
}

[JsonConverter(typeof(StrictMigrationEnumConverter<FighterMigrationRuleInputOrigin>))]
internal enum FighterMigrationRuleInputOrigin
{
    Ruleset = 1
}

[JsonConverter(typeof(StrictMigrationEnumConverter<FighterMigrationHistoricalModifierState>))]
internal enum FighterMigrationHistoricalModifierState
{
    Unknown = 1
}

[JsonConverter(typeof(StrictMigrationEnumConverter<FighterMigrationHistoricalPlayerInputState>))]
internal enum FighterMigrationHistoricalPlayerInputState
{
    NotRecorded = 1
}

[JsonConverter(typeof(StrictMigrationEnumConverter<FighterMigrationInputState>))]
internal enum FighterMigrationInputState
{
    Absent = 1,
    Present
}

[JsonConverter(typeof(StrictMigrationEnumConverter<FighterMigrationSourceSetState>))]
internal enum FighterMigrationSourceSetState
{
    Defaulted = 1,
    ExplicitEmpty,
    ExplicitSingleton
}

[JsonConverter(typeof(StrictMigrationEnumConverter<FighterMigrationContextState>))]
internal enum FighterMigrationContextState
{
    Active = 1,
    Offered,
    Inactive,
    Dormant,
    Invalid,
    Absent
}

[JsonConverter(typeof(StrictMigrationEnumConverter<FighterMigrationPendingReason>))]
internal enum FighterMigrationPendingReason
{
    ConstitutionInputAbsent = 1,
    FighterContextUnavailable,
    EffectiveConstitutionUndetermined
}

internal sealed record FighterMigrationSourceInput(FighterMigrationInputState State, int? Value);

internal sealed record FighterMigrationRuleInput(
    FighterMigrationRuleInputKind Kind, int Value, FighterMigrationRuleInputOrigin Origin);

internal sealed record FighterMigrationHistoricalModifier(FighterMigrationHistoricalModifierState State);

internal sealed record FighterMigrationHistoricalPlayerInput(FighterMigrationHistoricalPlayerInputState State);

internal sealed record FighterMigrationSourceContext(FighterMigrationContextState State, string? Reason);

internal sealed record FighterMigrationBinding(
    string RulesetId,
    CharacterContentBinding Content,
    string RawPackSha256);

internal sealed record FighterMigrationApproval(
    Guid CharacterId,
    Guid OwnerId,
    Guid OperationId,
    long ExpectedSourceRevision,
    long CommittedTargetRevision,
    FighterMigrationBinding Source,
    FighterMigrationBinding Target,
    string SourceStateSha256,
    int PolicyVersion,
    int SchemaVersion,
    FighterMigrationSourceInput ConstitutionAtApproval,
    FighterMigrationSourceContext FighterContextAtApproval,
    FighterMigrationSourceContext MasteryContextAtApproval,
    FighterMigrationSourceSetState SourceSetAtApproval,
    bool MasteryPresentAtApproval,
    string SourceMasterySelectionId,
    string TargetMasterySelectionId);

internal sealed record FighterMigrationResolution
{
    [JsonConstructor]
    internal FighterMigrationResolution(
        Guid operationId, long revision, int constitutionInput, int effectiveConstitutionScore,
        int effectiveConstitutionModifier, int baselineBase, string inputContextSha256,
        IReadOnlyList<string> abilitySources, IReadOnlyList<string> activeSources)
    {
        OperationId = operationId;
        Revision = revision;
        ConstitutionInput = constitutionInput;
        EffectiveConstitutionScore = effectiveConstitutionScore;
        EffectiveConstitutionModifier = effectiveConstitutionModifier;
        BaselineBase = baselineBase;
        InputContextSha256 = inputContextSha256;
        AbilitySources = abilitySources is null ? null! : Array.AsReadOnly(abilitySources.ToArray());
        ActiveSources = activeSources is null ? null! : Array.AsReadOnly(activeSources.ToArray());
    }

    [JsonInclude] internal Guid OperationId { get; }
    [JsonInclude] internal long Revision { get; }
    [JsonInclude] internal int ConstitutionInput { get; }
    [JsonInclude] internal int EffectiveConstitutionScore { get; }
    [JsonInclude] internal int EffectiveConstitutionModifier { get; }
    [JsonInclude] internal int BaselineBase { get; }
    [JsonInclude] internal string InputContextSha256 { get; }
    [JsonInclude] internal IReadOnlyList<string> AbilitySources { get; }
    [JsonInclude] internal IReadOnlyList<string> ActiveSources { get; }
}

internal sealed record FighterMigrationBaseline
{
    internal const string SourcePackDigest =
        "D31736058749597DBFB94BD9D7EFFDC56D19E8E56BC002E1E7450A0AA934518C";
    internal const string TargetPackDigest =
        "5ABCD0A39402AFCF3E96C0F7F76EFB89BCA254D7D9F87F594DA951BB91259E59";
    private const string _root = "srd521:character:default";
    private const string _fighter = "srd521:class:fighter";

    [JsonConstructor]
    internal FighterMigrationBaseline(
        Guid entryId,
        Guid baselineId,
        FighterMigrationBaselineMethod method,
        FighterMigrationRuleInput ruleInput,
        FighterMigrationHistoricalModifier historicalGainTimeModifier,
        FighterMigrationHistoricalPlayerInput historicalPlayerRawInput,
        FighterMigrationBaselineStatus status,
        FighterMigrationApproval approval,
        IReadOnlyList<FighterMigrationPendingReason> pendingReasonsAtApproval,
        FighterMigrationResolution? resolution = null)
    {
        EntryId = entryId;
        BaselineId = baselineId;
        Method = method;
        RuleInput = ruleInput;
        HistoricalGainTimeModifier = historicalGainTimeModifier;
        HistoricalPlayerRawInput = historicalPlayerRawInput;
        Status = status;
        Approval = approval;
        PendingReasonsAtApproval = pendingReasonsAtApproval is null
            ? null! : Array.AsReadOnly(pendingReasonsAtApproval.ToArray());
        Resolution = resolution;
    }

    [JsonInclude] internal Guid EntryId { get; }
    [JsonInclude] internal Guid BaselineId { get; }
    [JsonInclude] internal FighterMigrationBaselineMethod Method { get; }
    [JsonInclude] internal FighterMigrationRuleInput RuleInput { get; }
    [JsonInclude] internal FighterMigrationHistoricalModifier HistoricalGainTimeModifier { get; }
    [JsonInclude] internal FighterMigrationHistoricalPlayerInput HistoricalPlayerRawInput { get; }
    [JsonInclude] internal FighterMigrationBaselineStatus Status { get; }
    [JsonInclude] internal FighterMigrationApproval Approval { get; }
    [JsonInclude] internal IReadOnlyList<FighterMigrationPendingReason> PendingReasonsAtApproval { get; }
    [JsonInclude, JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    internal FighterMigrationResolution? Resolution { get; }

    internal bool HasSameProvenance(FighterMigrationBaseline other)
    {
        ArgumentNullException.ThrowIfNull(other);
        return EntryId == other.EntryId
            && BaselineId == other.BaselineId
            && Method == other.Method
            && RuleInput == other.RuleInput
            && HistoricalGainTimeModifier == other.HistoricalGainTimeModifier
            && HistoricalPlayerRawInput == other.HistoricalPlayerRawInput
            && Status == other.Status
            && Approval == other.Approval
            && PendingReasonsAtApproval.SequenceEqual(other.PendingReasonsAtApproval)
            && SameResolution(Resolution, other.Resolution);
    }

    private static bool SameResolution(FighterMigrationResolution? left, FighterMigrationResolution? right)
    {
        return left is null || right is null
            ? left is null && right is null
            : left.OperationId == right.OperationId
                && left.Revision == right.Revision
                && left.ConstitutionInput == right.ConstitutionInput
                && left.EffectiveConstitutionScore == right.EffectiveConstitutionScore
                && left.EffectiveConstitutionModifier == right.EffectiveConstitutionModifier
                && left.BaselineBase == right.BaselineBase
                && left.InputContextSha256 == right.InputContextSha256
                && left.AbilitySources.SequenceEqual(right.AbilitySources, StringComparer.Ordinal)
                && left.ActiveSources.SequenceEqual(right.ActiveSources, StringComparer.Ordinal);
    }

    internal FighterMigrationBaseline Resolve(
        FighterMigrationResolution resolution, EditAcceptanceCandidate candidate)
    {
        ArgumentNullException.ThrowIfNull(resolution);
        ArgumentNullException.ThrowIfNull(candidate);
        Validate();
        if (Status != FighterMigrationBaselineStatus.Pending
            || candidate.ExpectedRevision < Approval.CommittedTargetRevision
            || resolution.OperationId != candidate.OperationId
            || resolution.Revision != candidate.AcceptedRevision)
        {
            throw Invalid();
        }

        var result = new FighterMigrationBaseline(EntryId, BaselineId, Method, RuleInput,
            HistoricalGainTimeModifier, HistoricalPlayerRawInput, FighterMigrationBaselineStatus.Resolved,
            Approval, PendingReasonsAtApproval, resolution);
        result.Validate();
        return result;
    }

    internal void Validate()
    {
        if (Approval is null || Approval.CharacterId == Guid.Empty || Approval.OwnerId == Guid.Empty
            || Approval.OperationId == Guid.Empty || Approval.ExpectedSourceRevision < 0
            || Approval.ExpectedSourceRevision == long.MaxValue
            || Approval.CommittedTargetRevision != Approval.ExpectedSourceRevision + 1
            || Approval.PolicyVersion != 1 || Approval.SchemaVersion != 1
            || !ValidBinding(Approval.Source, "srd-5.2.1", "0.2.0", SourcePackDigest)
            || !ValidBinding(Approval.Target, "srd-5.2.1-f05", "1.3.0", TargetPackDigest)
            || !FighterAdvancementReferenceValidator.IsSha256(Approval.SourceStateSha256)
            || Approval.ConstitutionAtApproval is null
            || !Enum.IsDefined(Approval.ConstitutionAtApproval.State)
            || (Approval.ConstitutionAtApproval.State == FighterMigrationInputState.Absent
                ? Approval.ConstitutionAtApproval.Value is not null
                : Approval.ConstitutionAtApproval.Value is not (>= 3 and <= 18))
            || !ValidContext(Approval.FighterContextAtApproval)
            || Approval.FighterContextAtApproval.State is not (FighterMigrationContextState.Active
                or FighterMigrationContextState.Inactive or FighterMigrationContextState.Invalid)
            || !ValidContext(Approval.MasteryContextAtApproval)
            || !Enum.IsDefined(Approval.SourceSetAtApproval)
            || (Approval.SourceSetAtApproval == FighterMigrationSourceSetState.ExplicitEmpty
                && Approval.FighterContextAtApproval.State == FighterMigrationContextState.Active)
            || Approval.SourceMasterySelectionId != $"{_root}/class/{_fighter}/masteries")
        {
            throw Invalid();
        }

        var (entryId, baselineId) = FighterMigrationIdentity.ForCharacter(Approval.CharacterId);
        var expectedSelection = FighterChoiceIdentity.Selection(entryId, [$"{_root}/class", _fighter], "masteries");
        if (EntryId != entryId || BaselineId != baselineId || EntryId == BaselineId
            || Approval.TargetMasterySelectionId != expectedSelection
            || Method != FighterMigrationBaselineMethod.StartingMigrationBaseline
            || RuleInput is not { Kind: FighterMigrationRuleInputKind.RuleConstant, Value: 10,
                Origin: FighterMigrationRuleInputOrigin.Ruleset }
            || HistoricalGainTimeModifier is not { State: FighterMigrationHistoricalModifierState.Unknown }
            || HistoricalPlayerRawInput is not { State: FighterMigrationHistoricalPlayerInputState.NotRecorded }
            || PendingReasonsAtApproval is null
            || PendingReasonsAtApproval.Any(reason => !Enum.IsDefined(reason))
            || PendingReasonsAtApproval.Distinct().Count() != PendingReasonsAtApproval.Count
            || !Enum.IsDefined(Status))
        {
            throw Invalid();
        }

        if ((Approval.ConstitutionAtApproval.State == FighterMigrationInputState.Absent)
                != PendingReasonsAtApproval.Contains(FighterMigrationPendingReason.ConstitutionInputAbsent)
            || (Approval.FighterContextAtApproval.State != FighterMigrationContextState.Active)
                != PendingReasonsAtApproval.Contains(FighterMigrationPendingReason.FighterContextUnavailable))
        {
            throw Invalid();
        }

        if (Status == FighterMigrationBaselineStatus.Pending)
        {
            if (Resolution is not null || PendingReasonsAtApproval.Count == 0)
            {
                throw Invalid();
            }
        }
        else if (Resolution is null || Resolution.OperationId == Guid.Empty
            || Resolution.Revision < Approval.CommittedTargetRevision
            || (Resolution.Revision == Approval.CommittedTargetRevision
                ? Resolution.OperationId != Approval.OperationId
                : Resolution.OperationId == Approval.OperationId)
            || Resolution.ConstitutionInput is < 3 or > 18
            || Resolution.EffectiveConstitutionScore is < 3 or > 30
            || Resolution.EffectiveConstitutionModifier is < -5 or > 10
            || Resolution.EffectiveConstitutionModifier
                != (int)Math.Floor((Resolution.EffectiveConstitutionScore - 10) / 2d)
            || Resolution.BaselineBase != 10 + Resolution.EffectiveConstitutionModifier
            || !FighterAdvancementReferenceValidator.IsSha256(Resolution.InputContextSha256)
            || !ValidSources(Resolution.AbilitySources)
            || !ValidSources(Resolution.ActiveSources))
        {
            throw Invalid();
        }
        else if (Resolution.Revision == Approval.CommittedTargetRevision
            && (PendingReasonsAtApproval.Count != 0
                || Approval.ConstitutionAtApproval.State != FighterMigrationInputState.Present
                || Approval.ConstitutionAtApproval.Value != Resolution.ConstitutionInput
                || Approval.FighterContextAtApproval.State != FighterMigrationContextState.Active))
        {
            throw Invalid();
        }
        else if (Resolution.Revision > Approval.CommittedTargetRevision
            && PendingReasonsAtApproval.Count == 0)
        {
            throw Invalid();
        }
    }

    private static bool ValidBinding(FighterMigrationBinding? binding, string packId, string version, string digest)
    {
        return binding is not null && binding.RulesetId == "DND5E5"
            && binding.Content == new CharacterContentBinding(packId, version, _root)
            && binding.RawPackSha256 == digest;
    }

    private static bool ValidContext(FighterMigrationSourceContext? context)
    {
        return context is not null && Enum.IsDefined(context.State)
            && (context.State is FighterMigrationContextState.Active or FighterMigrationContextState.Offered
                ? context.Reason is null
                : !string.IsNullOrWhiteSpace(context.Reason));
    }

    private static bool ValidSources(IReadOnlyList<string>? sources)
    {
        return sources is not null && sources.All(source => !string.IsNullOrWhiteSpace(source))
            && sources.Distinct(StringComparer.Ordinal).Count() == sources.Count;
    }

    private static InvalidSavedBuildCompositionException Invalid()
    {
        return new("The saved D&D Fighter migration baseline is invalid.");
    }
}

internal sealed class StrictMigrationEnumConverter<T> : JsonStringEnumConverter<T> where T : struct, Enum
{
    public StrictMigrationEnumConverter() : base(JsonNamingPolicy.KebabCaseLower, allowIntegerValues: false)
    {
    }
}
