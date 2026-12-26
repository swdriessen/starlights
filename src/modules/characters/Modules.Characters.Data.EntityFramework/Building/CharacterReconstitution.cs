using System.Data.Common;
using System.Diagnostics;
using System.Runtime.ExceptionServices;
using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Metadata;
using Microsoft.EntityFrameworkCore.Storage;
using Starlights.Modules.Characters.Domain;
using Starlights.Modules.Characters.Domain.Building;
using Starlights.Modules.Characters.Domain.Characters;
using Starlights.RuleSets.Core.Content;

namespace Starlights.Modules.Characters.Data.EntityFramework.Building;

/// <summary>Reads one owner-scoped persisted snapshot and reconstitutes its Character state.</summary>
internal static class CharacterReconstitution
{
    private static readonly JsonSerializerOptions _jsonOptions = new()
    {
        UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow,
        AllowDuplicateProperties = false,
        RespectRequiredConstructorParameters = true
    };

    internal sealed record SavedState(
        object? Name,
        object? RulesetId,
        bool HasBuildRecord,
        object? Composition,
        object? PackId,
        object? PackVersion,
        object? CharacterElementId,
        object? NavigationJson,
        object? Revision,
        object? Status,
        object? OperationId,
        object? Failure,
        object? Sheet,
        object? SheetRevision,
        object? CharacterId,
        object? OwnerId)
    {
        public long ReadRevision()
        {
            var revision = ReadRequiredValue<long>(Revision, "revision");
            return revision >= 0 ? revision : throw Invalid("Character revision");
        }

        public string ReadStatus()
        {
            return ReadRequiredValue<string>(Status, "status");
        }

        public Guid? ReadOperationId()
        {
            return OperationId switch
            {
                null => null,
                Guid value => value,
                string value when Guid.TryParse(value, out var parsed) => parsed,
                _ => throw new InvalidCastException("The saved operation identity has an invalid storage type.")
            };
        }

        public string? ReadFailure()
        {
            return ReadOptionalString(Failure, "failure");
        }

        public string? ReadSheet()
        {
            return ReadOptionalString(Sheet, "sheet");
        }

        public long? ReadSheetRevision()
        {
            return SheetRevision is null ? null : ReadRequiredValue<long>(SheetRevision, "sheet_revision");
        }

        private static T ReadRequiredValue<T>(object? value, string column)
        {
            return value is T typed
                        ? typed
                        : throw new InvalidCastException($"The saved {column} value has an invalid storage type.");
        }

        private static string? ReadOptionalString(object? value, string column)
        {
            return value is null ? null : ReadRequiredValue<string>(value, column);
        }
    }

    public static async Task<SavedState?> ReadOwnedAsync(CharactersContext context, Guid characterId,
        Guid ownerId, CancellationToken cancellationToken)
    {
        if (characterId == Guid.Empty || ownerId == Guid.Empty)
        {
            return null;
        }

        var characterType = context.Model.FindEntityType(typeof(Character))
            ?? throw new InvalidOperationException("Character persistence mapping is unavailable.");
        var buildType = context.Model.FindEntityType(typeof(CharacterBuildRecord))
            ?? throw new InvalidOperationException("Character build persistence mapping is unavailable.");
        var characterTable = StoreObjectIdentifier.Table(characterType.GetTableName()!, characterType.GetSchema());
        var buildTable = StoreObjectIdentifier.Table(buildType.GetTableName()!, buildType.GetSchema());
        var sql = context.GetService<ISqlGenerationHelper>();

        string Column(IEntityType entityType, StoreObjectIdentifier table, string property, string alias)
        {
            return $"{sql.DelimitIdentifier(alias)}.{sql.DelimitIdentifier(entityType.FindProperty(property)!.GetColumnName(table)!)}";
        }

        string Table(IEntityType entityType)
        {
            return sql.DelimitIdentifier(entityType.GetTableName()!, entityType.GetSchema());
        }

        var characterIdColumn = Column(characterType, characterTable, nameof(Character.Id), "c");
        var ownerIdColumn = Column(characterType, characterTable, nameof(Character.OwnerId), "c");
        var buildCharacterIdColumn = Column(buildType, buildTable, nameof(CharacterBuildRecord.CharacterId), "b");
        var characterAlias = sql.DelimitIdentifier("c");
        var buildAlias = sql.DelimitIdentifier("b");
        var characterIdParameter = sql.GenerateParameterNamePlaceholder("characterId");
        var ownerIdParameter = sql.GenerateParameterNamePlaceholder("ownerId");

        var columns = new[]
        {
            Column(characterType, characterTable, nameof(Character.Name), "c"),
            Column(characterType, characterTable, nameof(Character.RulesetId), "c"),
            buildCharacterIdColumn,
            Column(buildType, buildTable, nameof(CharacterBuildRecord.Composition), "b"),
            Column(buildType, buildTable, nameof(CharacterBuildRecord.PackId), "b"),
            Column(buildType, buildTable, nameof(CharacterBuildRecord.PackVersion), "b"),
            Column(buildType, buildTable, nameof(CharacterBuildRecord.CharacterElementId), "b"),
            Column(buildType, buildTable, nameof(CharacterBuildRecord.NavigationJson), "b"),
            Column(buildType, buildTable, nameof(CharacterBuildRecord.Revision), "b"),
            Column(buildType, buildTable, nameof(CharacterBuildRecord.Status), "b"),
            Column(buildType, buildTable, nameof(CharacterBuildRecord.OperationId), "b"),
            Column(buildType, buildTable, nameof(CharacterBuildRecord.Failure), "b"),
            Column(buildType, buildTable, nameof(CharacterBuildRecord.Sheet), "b"),
            Column(buildType, buildTable, nameof(CharacterBuildRecord.SheetRevision), "b"),
            characterIdColumn,
            ownerIdColumn
        };
        var statement = $"""
            SELECT {string.Join(", ", columns)}
            FROM {Table(characterType)} AS {characterAlias}
            LEFT JOIN {Table(buildType)} AS {buildAlias} ON {buildCharacterIdColumn} = {characterIdColumn}
            WHERE {characterIdColumn} = {characterIdParameter}
              AND {ownerIdColumn} = {ownerIdParameter}
            """;

        await context.Database.OpenConnectionAsync(cancellationToken);
        using var activity = CharactersInstrumentation.ActivitySource.StartActivity("Character.Persistence.ReadSnapshot", ActivityKind.Client);
        try
        {
            SavedState? state;
            try
            {
                await using var command = context.Database.GetDbConnection().CreateCommand();
                command.Transaction = context.Database.CurrentTransaction?.GetDbTransaction();
                command.CommandText = statement;
                AddParameter(command, sql.GenerateParameterName("characterId"), characterId);
                AddParameter(command, sql.GenerateParameterName("ownerId"), ownerId);
                await using var reader = await command.ExecuteReaderAsync(cancellationToken);
                if (!await reader.ReadAsync(cancellationToken))
                {
                    state = null;
                }
                else
                {
                    object? Value(int ordinal)
                    {
                        return reader.IsDBNull(ordinal) ? null : reader.GetValue(ordinal);
                    }

                    state = new SavedState(
                        Value(0), Value(1), Value(2) is not null,
                        Value(3), Value(4), Value(5), Value(6), Value(7),
                        Value(8), Value(9), Value(10), Value(11), Value(12), Value(13), Value(14), Value(15));
                    if (ReadIdentity(state.CharacterId) != characterId || ReadIdentity(state.OwnerId) != ownerId)
                    {
                        throw Invalid("Character snapshot identity");
                    }
                }
            }
            finally
            {
                await context.Database.CloseConnectionAsync();
            }
            activity?.SetStatus(ActivityStatusCode.Ok);
            return state;
        }
        catch (Exception)
        {
            activity?.SetStatus(ActivityStatusCode.Error);
            throw;
        }
    }

    public static string? ReadRulesetId(SavedState state)
    {
        return ReadRulesetIdValue(state.RulesetId);
    }

    internal static string? ReadRulesetIdValue(object? value)
    {
        if (value is null)
        {
            return null;
        }

        if (value is not string rulesetId || string.IsNullOrWhiteSpace(rulesetId))
        {
            throw Invalid("Ruleset identity");
        }

        return rulesetId;
    }

    public static string ReadName(SavedState state)
    {
        return ReadNameValue(state.Name);
    }

    internal static string ReadNameValue(object? value)
    {
        if (value is not string name || string.IsNullOrWhiteSpace(name) || name.Length > 100)
        {
            throw Invalid("Character name");
        }

        return name;
    }

    public static Character Reconstitute(SavedState state, CharacterId id, Guid ownerId,
        ICharacterRuleset ruleset,
        IPersistedCompositionContentValidatorResolver contentValidatorResolver)
    {
        if (ReadRulesetId(state) != ruleset.Id)
        {
            throw Invalid("Character Ruleset identity");
        }
        var decoder = ruleset as IPersistedCharacterCompositionDecoder
            ?? throw new InvalidOperationException("The selected Ruleset does not provide persisted composition decoding.");
        var binding = ReadBinding(state);
        var compositionJson = ReadCompositionJson(state.Composition);
        ICharacterComposition? composition;
        try
        {
            composition = decoder.DeserializePersistedComposition(compositionJson);
        }
        catch (JsonException exception)
        {
            throw Invalid("Character composition", exception);
        }

        if (composition is null || !ruleset.CompositionType.IsInstanceOfType(composition))
        {
            throw new InvalidOperationException("The selected Ruleset returned an incompatible persisted composition.");
        }

        var navigation = ReadNavigation(state.NavigationJson);
        var build = new CharacterBuild(ruleset, binding, composition);
        var characterId = ReadIdentity(state.CharacterId);
        var actualOwner = ReadIdentity(state.OwnerId);
        if (characterId != id.Value || actualOwner != ownerId)
        {
            throw Invalid("Character snapshot identity");
        }
        var revision = state.ReadRevision();
        ValidatePersistedContent(ruleset, binding, composition, contentValidatorResolver,
            contextualFactory: digest => CharacterCompositionValidationContext.Persisted(
                characterId, actualOwner, ruleset.Id, binding, revision, digest));
        return Character.Reconstitute(id, ownerId, ReadName(state), build, navigation);
    }

    internal static async Task<Character> ReconstituteAsync(CharactersContext db, SavedState state,
        CharacterId id, Guid ownerId, ICharacterRuleset ruleset,
        IPersistedCompositionContentValidatorResolver validators, CancellationToken cancellationToken)
    {
        var character = Reconstitute(state, id, ownerId, ruleset, validators);
        var build = character.Build!;
        var evidenceValidator = CharacterOperationEvidenceValidation.Resolve(ruleset, build.Content, validators);
        if (evidenceValidator is not null)
        {
            var validationContext = CharacterCompositionValidationContext.Persisted(id.Value, ownerId,
                ruleset.Id, build.Content, state.ReadRevision(), evidenceValidator.ValidatedRawPackSha256!);
            await CharacterOperationEvidenceValidation.ValidateAsync(db, evidenceValidator, build.Composition,
                validationContext, CharacterOperationEvidencePhase.Persisted, null, null, cancellationToken);
        }
        return character;
    }

    internal static async Task<(SavedState State, Character Character)?> ReadStableAsync(
        CharactersContext db, Guid characterId, Guid ownerId, CharacterRulesets rulesets,
        IPersistedCompositionContentValidatorResolver validators, bool legacyIsMissing, CancellationToken cancellationToken)
    {
        for (var attempt = 0; attempt < 3; attempt++)
        {
            var state = await ReadOwnedAsync(db, characterId, ownerId, cancellationToken);
            if (state is null)
            {
                return null;
            }
            var rulesetId = ReadRulesetId(state);
            ReadName(state);
            if (rulesetId is null)
            {
                return legacyIsMissing ? null
                    : throw new UnsupportedCharacterBuildException("Legacy Characters do not support build operations.");
            }
            if (!state.HasBuildRecord)
            {
                throw new InvalidCharacterStateException("Saved Character initialization state is missing.");
            }
            if (!rulesets.Contains(rulesetId))
            {
                throw new UnsupportedCharacterBuildException("The saved Character's Ruleset policy is unavailable.");
            }
            var ruleset = rulesets.GetRequired(rulesetId);
            if (rulesetId != ruleset.Id)
            {
                throw new InvalidCharacterStateException("Saved Character Ruleset is not canonical.");
            }
            Character? character = null;
            ExceptionDispatchInfo? failure = null;
            try
            {
                character = await ReconstituteAsync(db, state, new CharacterId(characterId),
                    ownerId, ruleset, validators, cancellationToken);
            }
            catch (Exception exception) when (exception is not OperationCanceledException)
            {
                failure = ExceptionDispatchInfo.Capture(exception);
            }
            var latest = await ReadOwnedAsync(db, characterId, ownerId, cancellationToken);
            if (latest is null)
            {
                return null;
            }
            if (!SameAuthority(state, latest))
            {
                continue;
            }
            cancellationToken.ThrowIfCancellationRequested();
            failure?.Throw();
            return (state, character!);
        }
        throw new CharacterOperationConflictException();
    }

    private static bool SameAuthority(SavedState first, SavedState second)
    {
        return first.HasBuildRecord == second.HasBuildRecord
            && SameValue(first.CharacterId, second.CharacterId) && SameValue(first.OwnerId, second.OwnerId)
            && SameValue(first.RulesetId, second.RulesetId) && SameValue(first.PackId, second.PackId)
            && SameValue(first.PackVersion, second.PackVersion)
            && SameValue(first.CharacterElementId, second.CharacterElementId)
            && SameValue(first.Revision, second.Revision);
    }

    private static bool SameValue(object? first, object? second)
    {
        return first is byte[] firstBytes && second is byte[] secondBytes
            ? firstBytes.AsSpan().SequenceEqual(secondBytes)
            : Equals(first, second);
    }

    internal static void ValidatePersistedContent(
        ICharacterRuleset ruleset,
        CharacterContentBinding binding,
        ICharacterComposition composition,
        IPersistedCompositionContentValidatorResolver resolver,
        string? expectedRawPackSha256 = null,
        Func<string, CharacterCompositionValidationContext>? contextualFactory = null)
    {
        var contextualKey = (ruleset as IRequiredContextualCompositionContentValidation)
            ?.RequiredContextualValidatorFor(binding);
        var evidenceKey = (ruleset as IRequiredOperationEvidenceValidation)
            ?.RequiredOperationEvidenceValidatorFor(binding);
        if (ruleset is not IRequiredCompositionContentValidation policy)
        {
            if (contextualKey is not null || evidenceKey is not null)
            {
                throw new CompositionContentValidatorConfigurationException("Contextual validation has no required validator policy.");
            }
            return;
        }

        var requiredKeys = policy.RequiredValidatorKeys;
        if (requiredKeys.Distinct().Count() != requiredKeys.Count)
        {
            throw new CompositionContentValidatorConfigurationException(
                "The Ruleset declares a duplicate persisted-composition validator key.");
        }

        var key = policy.RequiredValidatorFor(binding);
        if (contextualKey is not null && contextualKey != key
            || evidenceKey is not null && (evidenceKey != key || contextualKey != key))
        {
            throw new CompositionContentValidatorConfigurationException("The contextual validator key does not match the exact required key.");
        }
        if (key is null)
        {
            if (requiredKeys.Any(required => required.Content == binding))
            {
                throw new CompositionContentValidatorConfigurationException(
                    "The Ruleset omitted a validator required by the exact saved content binding.");
            }

            return;
        }

        if (key.RulesetId != ruleset.Id
            || key.Content != binding
            || requiredKeys.Count(required => required == key) != 1)
        {
            throw new CompositionContentValidatorConfigurationException(
                "The Ruleset selected a validator for a different content binding or capability.");
        }

        var validator = resolver.ResolveRequired(key, ruleset.CompositionType);
        if (validator.Key != key
            || validator.CompositionType != ruleset.CompositionType
            || expectedRawPackSha256 is not null
                && validator.ExpectedRawPackSha256 != expectedRawPackSha256
            || !StringComparer.Ordinal.Equals(
                validator.ValidatedRawPackSha256,
                validator.ExpectedRawPackSha256))
        {
            throw new CompositionContentValidatorConfigurationException(
                "The resolved persisted-composition validator does not match the exact Ruleset content binding.");
        }
        if ((evidenceKey is not null) != (validator is IOperationEvidenceCompositionValidator))
        {
            throw new CompositionContentValidatorConfigurationException(
                "The exact validator and required operation evidence policy are mismatched.");
        }

        if (contextualKey is not null)
        {
            if (validator is not IContextualPersistedCompositionContentValidator contextual || contextualFactory is null)
            {
                throw new CompositionContentValidatorConfigurationException("The exact binding requires contextual validation on its same validator.");
            }
            var validationContext = contextualFactory(validator.ValidatedRawPackSha256!)
                ?? throw new CompositionContentValidatorConfigurationException("The trusted validation context is missing.");
            if (validationContext.RulesetId != ruleset.Id || validationContext.Content != binding
                || validationContext.RawPackSha256 != validator.ValidatedRawPackSha256)
            {
                throw new CompositionContentValidatorConfigurationException("The trusted context does not match the resolved binding.");
            }
            contextual.ValidatePersistedComposition(composition, validationContext);
        }
        else
        {
            validator.ValidatePersistedComposition(composition);
        }
    }

    private static Guid ReadIdentity(object? value)
    {
        var identity = value switch
        {
            Guid guid => guid,
            string text when Guid.TryParse(text, out var guid) => guid,
            _ => Guid.Empty
        };
        return identity != Guid.Empty ? identity : throw Invalid("Character snapshot identity");
    }

    private static CharacterContentBinding ReadBinding(SavedState state)
    {
        var packId = ReadRequiredText(state.PackId, "content pack identity");
        var packVersion = ReadRequiredText(state.PackVersion, "content pack version");
        var elementId = ReadRequiredText(state.CharacterElementId, "Character Element identity");
        if (!SemanticVersion.TryParse(packVersion, out _))
        {
            throw Invalid("content pack version");
        }

        return new(packId, packVersion, elementId);
    }

    private static CharacterNavigation? ReadNavigation(object? value)
    {
        if (value is null)
        {
            return null;
        }

        if (value is not string json)
        {
            throw Invalid("Character navigation");
        }

        CharacterNavigation? navigation;
        try
        {
            navigation = JsonSerializer.Deserialize<CharacterNavigation>(json, _jsonOptions);
        }
        catch (JsonException exception)
        {
            throw Invalid("Character navigation", exception);
        }

        if (navigation is null)
        {
            throw Invalid("Character navigation");
        }

        try
        {
            return navigation.Validate();
        }
        catch (ArgumentException exception)
        {
            throw Invalid("Character navigation", exception);
        }
    }

    internal static string ReadRequiredText(object? value, string field)
    {
        if (value is not string text || string.IsNullOrWhiteSpace(text))
        {
            throw Invalid(field);
        }

        return text;
    }

    internal static string ReadCompositionJson(object? value)
    {
        return value is string json ? json : throw Invalid("Character composition");
    }

    private static InvalidCharacterStateException Invalid(string field, Exception? inner = null)
    {
        return new($"Saved {field} is invalid.", inner);
    }

    private static void AddParameter(DbCommand command, string name, Guid value)
    {
        var parameter = command.CreateParameter();
        parameter.ParameterName = name;
        parameter.Value = value;
        command.Parameters.Add(parameter);
    }
}
