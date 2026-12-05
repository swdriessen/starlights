using System.Text.Json;
using System.Text.Json.Nodes;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Starlights.Application.Content;
using Starlights.Modules.Characters.Data;
using Starlights.Modules.Characters.Data.EntityFramework;
using Starlights.Modules.Characters.Data.EntityFramework.Building;
using Starlights.Modules.Characters.Domain.Building;
using Starlights.Modules.Characters.Domain.Characters;
using Starlights.RuleSets.Core.Content;
using Starlights.RuleSets.DND5E5.Building;
using Starlights.RuleSets.DND5E5.Content;
using Starlights.RuleSets.DND5E5.Rules;

namespace Modules.Characters.Integration.Tests.ContentMigration;

/// <summary>
/// An intentional strict v5 persisted fixture, with real DND decoding and production capability registration.
/// Reuses owned relational storage only; it does not register or invoke a migration planner.
/// </summary>
internal sealed class PersistedFighterV5Fixture : IAsyncDisposable
{
    internal const string Root = "srd521:character:default";
    internal const string Fighter = "srd521:class:fighter";
    internal const string Source = "source:srd-5.2.1";
    internal const string TargetDigest = "5ABCD0A39402AFCF3E96C0F7F76EFB89BCA254D7D9F87F594DA951BB91259E59";
    internal const string SourceDigest = "D31736058749597DBFB94BD9D7EFFDC56D19E8E56BC002E1E7450A0AA934518C";
    internal static readonly Guid SeedCharacterId = Guid.Parse("12345678-1234-1234-1234-1234567890ab");
    // Independent UUIDv5 vectors from the approved namespace/name, not allocated migration history.
    internal static readonly Guid EntryId = Guid.Parse("a0074c85-cbfe-5739-a3a4-d50ff9c7117c");
    internal static readonly Guid BaselineId = Guid.Parse("6dc7ae52-819f-531c-b760-6d37cb4aa46f");
    internal static readonly CharacterContentBinding Target = new("srd-5.2.1-f05", "1.3.0", Root);
    internal readonly Ruleset Ruleset = new();
    internal MigrationFixture Storage { get; private set; } = null!;
    internal ServiceProvider Services { get; private set; } = null!;
    internal Guid CharacterId { get; private set; }
    internal BuildRules Rules { get; private set; } = null!;
    internal CharacterAdvancementCapabilityProvider Provider { get; private set; } = null!;
    internal CharacterRulesets Rulesets { get; private set; } = null!;
    internal IPersistedCompositionContentValidatorResolver Resolver { get; private set; } = null!;
    internal CharacterBuildStore Builds => new(Storage.Factory, Rulesets, Resolver, NullLogger<CharacterBuildStore>.Instance);
    internal CharacterEditStore Edits => new(Storage.Factory, Rulesets, Resolver, NullLogger<CharacterEditStore>.Instance);
    internal Guid Owner => Storage.Owner;
    internal string Mastery => FighterChoiceIdentity.Selection(EntryId, [$"{Root}/class", Fighter], "masteries");

    internal static async Task<PersistedFighterV5Fixture> CreateAsync(bool sqlServer, CancellationToken token,
        bool inactive = false, int masteryState = 2, bool copiedCharacter = false)
    {
        var fixture = new PersistedFighterV5Fixture();
        try
        {
            fixture.Storage = await MigrationFixture.CreateAsync(sqlServer, token);
            fixture.CharacterId = copiedCharacter ? Guid.NewGuid() : SeedCharacterId;
            var services = new ServiceCollection();
            services.AddSingleton<ICharacterRuleset>(fixture.Ruleset);
            services.AddSingleton<CharacterRulesets>();
            services.AddSingleton<ContentPackInterpreter>();
            services.AddSingleton<IRulesetContentInterpreter<ContentPack>>(sp => sp.GetRequiredService<ContentPackInterpreter>());
            services.AddSingleton<IRulesetContentRegistration>(sp => sp.GetRequiredService<ContentPackInterpreter>());
            services.AddSingleton<RulesetContentRegistry>();
            services.AddSingleton<ContentPackReader>();
            F05CharacterAdvancementContent.AddTo(services);
            fixture.Services = services.BuildServiceProvider();
            fixture.Rulesets = fixture.Services.GetRequiredService<CharacterRulesets>();
            fixture.Resolver = fixture.Services.GetRequiredService<IPersistedCompositionContentValidatorResolver>();
            fixture.Provider = (CharacterAdvancementCapabilityProvider)fixture.Services
                .GetServices<ICharacterCapabilityProvider>().Single(provider => provider.Key == F05CharacterAdvancementContent.FighterSuccessorKey);
            using var stream = typeof(Ruleset).Assembly.GetManifestResourceStream(F05CharacterAdvancementContent.FighterSuccessorResourceName)!;
            var pack = fixture.Services.GetRequiredService<ContentPackInterpreter>()
                .Interpret(fixture.Services.GetRequiredService<ContentPackReader>().Read(stream));
            fixture.Rules = new(pack, Target);
            var json = fixture.Seed(inactive, masteryState).ToJsonString();
            // Genuine production decoder, including constructor and strict migration codec.
            var composition = fixture.Ruleset.DeserializePersistedComposition(json);
            var character = Character.Reconstitute(new(fixture.CharacterId), fixture.Owner, "Persisted Fighter v5",
                new(fixture.Ruleset, Target, composition), CharacterNavigation.Initial("concept"));
            await using var context = new CharactersContext(fixture.Storage.Options);
            await context.Set<CharacterBuildRecord>().ExecuteDeleteAsync(token);
            await context.Set<Character>().ExecuteDeleteAsync(token);
            context.Add(character);
            context.Add(new CharacterBuildRecord
            {
                CharacterId = character.Id, Character = character,
                PackId = Target.PackId, PackVersion = Target.PackVersion, CharacterElementId = Root,
                Composition = json, NavigationJson = JsonSerializer.Serialize(character.Navigation),
                Revision = 7, Status = "ready", OperationId = fixture.Storage.Operation,
                Sheet = "prior-sheet", SheetRevision = 7
            });
            await context.SaveChangesAsync(token);
            return fixture;
        }
        catch
        {
            await fixture.DisposeAsync();
            throw;
        }
    }

    private JsonNode Seed(bool inactive, int masteryState)
    {
        var root = JsonSerializer.SerializeToNode(Ruleset.Initialize(Target), typeof(CharacterComposition))!;
        var facts = root["Facts"]!;
        facts["Choices"] = JsonSerializer.SerializeToNode(new Dictionary<string, string[]> { [$"{Root}/class"] = [Fighter] });
        facts["SourceIds"] = JsonSerializer.SerializeToNode(inactive ? Array.Empty<string>() : new[] { Source });
        var choices = masteryState == 0 ? Array.Empty<object>() : new object[]
        {
            new { EntryId, GrantPath = new[] { $"{Root}/class", Fighter }, DecisionId = "masteries",
                Answers = masteryState == 1 ? Array.Empty<string>() : new[] { "srd521:mastery:javelin", "srd521:mastery:flail" } }
        };
        facts["Advancement"] = JsonSerializer.SerializeToNode(new
        {
            Version = 5,
            Entries = new[] { new { EntryId, ClassElementId = Fighter, GrantOccurrence = $"{Root}/class", Order = 0, ClassLevel = 1, Active = !inactive } },
            ClassChoices = choices, HitPointGains = Array.Empty<object>(), AbilityIncreases = Array.Empty<object>(),
            MigrationBaseline = new
            {
                EntryId, BaselineId, Method = "starting-migration-baseline",
                RuleInput = new { Kind = "rule-constant", Value = 10, Origin = "ruleset" },
                HistoricalGainTimeModifier = new { State = "unknown" },
                HistoricalPlayerRawInput = new { State = "not-recorded" },
                Status = "pending",
                Approval = new
                {
                    CharacterId = SeedCharacterId, OwnerId = Owner, OperationId = Storage.Operation,
                    ExpectedSourceRevision = 6, CommittedTargetRevision = 7,
                    Source = new { RulesetId = "DND5E5", Content = new CharacterContentBinding("srd-5.2.1", "0.2.0", Root), RawPackSha256 = SourceDigest },
                    Target = new { RulesetId = "DND5E5", Content = PersistedFighterV5Fixture.Target, RawPackSha256 = TargetDigest },
                    SourceStateSha256 = new string('A', 64), PolicyVersion = 1, SchemaVersion = 1,
                    ConstitutionAtApproval = new { State = "absent", Value = (int?)null },
                    FighterContextAtApproval = new { State = inactive ? "invalid" : "active", Reason = inactive ? "candidate.source-excluded" : null },
                    MasteryContextAtApproval = new { State = inactive ? "dormant" : "offered", Reason = inactive ? "decision.unavailable" : null },
                    SourceSetAtApproval = inactive ? "explicit-empty" : "defaulted",
                    MasteryPresentAtApproval = masteryState != 0,
                    SourceMasterySelectionId = $"{Root}/class/{Fighter}/masteries", TargetMasterySelectionId = Mastery
                },
                PendingReasonsAtApproval = inactive
                    ? new[] { "constitution-input-absent", "fighter-context-unavailable" }
                    : new[] { "constitution-input-absent" }
            }
        });
        return root;
    }

    internal async Task ReplaceAsync(string json, CancellationToken token, long? revision = null, string? version = null)
    {
        await using var context = new CharactersContext(Storage.Options);
        await context.Set<CharacterBuildRecord>().ExecuteUpdateAsync(setters => setters
            .SetProperty(row => row.Composition, json)
            .SetProperty(row => row.Revision, revision ?? 7)
            .SetProperty(row => row.PackVersion, version ?? Target.PackVersion), token);
    }

    internal async Task<string> JsonAsync(CancellationToken token)
    {
        await using var context = new CharactersContext(Storage.Options);
        return await context.Set<CharacterBuildRecord>().Select(row => row.Composition).SingleAsync(token);
    }

    internal static JsonNode Baseline(ICharacterComposition composition)
    {
        return JsonSerializer.SerializeToNode(composition, composition.GetType())!["Facts"]!["Advancement"]!["MigrationBaseline"]!;
    }

    public async ValueTask DisposeAsync()
    {
        if (Services is not null)
        {
            await Services.DisposeAsync();
        }
        if (Storage is not null)
        {
            await Storage.DisposeAsync();
        }
    }
}
