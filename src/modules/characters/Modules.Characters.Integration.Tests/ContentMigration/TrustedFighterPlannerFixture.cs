using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Starlights.Application.Content;
using Starlights.Modules.Characters.Data;
using Starlights.Modules.Characters.Data.ContentMigration;
using Starlights.Modules.Characters.Data.EntityFramework;
using Starlights.Modules.Characters.Data.EntityFramework.Building;
using Starlights.Modules.Characters.Data.EntityFramework.Building.Migration;
using Starlights.Modules.Characters.Domain.Building;
using Starlights.Modules.Characters.Domain.Building.Migration;
using Starlights.Modules.Characters.Domain.Characters;
using Starlights.RuleSets.Core.Content;
using Starlights.RuleSets.DND5E5.Building;
using Starlights.RuleSets.DND5E5.Content;
using Starlights.RuleSets.DND5E5.Rules;

namespace Modules.Characters.Integration.Tests.ContentMigration;

// Real application trust factory, Ruleset decoder/providers, and existing owned storage.
// The neutral fixture supplies relational resources only; its fake planner is never used.
internal sealed class TrustedFighterPlannerFixture : IAsyncDisposable
{
    internal MigrationFixture Storage { get; private set; } = null!;
    internal ServiceProvider Services { get; private set; } = null!;
    internal ICharacterMigrationPlanner Planner { get; private set; } = null!;
    internal CharacterMigrationDescriptor Descriptor { get; private set; } = null!;
    internal ICharacterMigrationPreviewDetailValidator DetailValidator { get; private set; } = null!;
    internal CharacterRulesets Rulesets { get; private set; } = null!;
    internal IPersistedCompositionContentValidatorResolver Resolver { get; private set; } = null!;
    internal BuildRules TargetRules { get; private set; } = null!;
    internal CharacterAdvancementCapabilityProvider Provider { get; private set; } = null!;
    internal Ruleset Ruleset { get; } = new();
    internal CharacterBuildStore Builds => new(Storage.Factory, Rulesets, Resolver, NullLogger<CharacterBuildStore>.Instance);
    internal CharacterEditStore Edits => new(Storage.Factory, Rulesets, Resolver, NullLogger<CharacterEditStore>.Instance);
    internal CharacterMigrationStore Store(DbContextOptions<CharactersContext>? options = null,
        IEnumerable<ICharacterMigrationPlanner>? planners = null, IEnumerable<ICharacterMigrationPreviewDetailValidator>? validators = null)
    {
        return Storage.Store(planners ?? [Planner], [Descriptor], options: options, rulesets: Rulesets,
            validators: Resolver, detailValidators: validators ?? [DetailValidator]);
    }

    internal static async Task<TrustedFighterPlannerFixture> CreateAsync(bool sqlServer, CancellationToken token,
        int? input = null, bool inactive = false, int mastery = 0, bool weapon = false, bool increase = false, bool soldierReceipt = false)
    {
        var fixture = new TrustedFighterPlannerFixture();
        try
        {
            fixture.Storage = await MigrationFixture.CreateAsync(sqlServer, token);
            var registration = FighterMigrationTrustRegistration.CreateVerified();
            fixture.Planner = registration.Planner;
            fixture.Descriptor = registration.Descriptor;
            fixture.DetailValidator = registration.DetailValidator;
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
            fixture.Provider = (CharacterAdvancementCapabilityProvider)fixture.Services.GetServices<ICharacterCapabilityProvider>()
                .Single(provider => provider.Key == F05CharacterAdvancementContent.FighterSuccessorKey);
            ContentPack Pack(byte[] bytes)
            {
                using var stream = new MemoryStream(bytes);
                return fixture.Services.GetRequiredService<ContentPackInterpreter>()
                    .Interpret(fixture.Services.GetRequiredService<ContentPackReader>().Read(stream));
            }
            fixture.TargetRules = new(Pack(await fixture.Descriptor.Target.LoadAsync(token)), fixture.Planner.Pair.Target);
            var sourceRules = new BuildRules(Pack(await fixture.Descriptor.Source.LoadAsync(token)), fixture.Planner.Pair.Source);
            ICharacterComposition source = fixture.Ruleset.Initialize(fixture.Planner.Pair.Source);
            const string root = PersistedFighterV5Fixture.Root;
            const string fighter = PersistedFighterV5Fixture.Fighter;
            source = sourceRules.RecordChoice(source, root + "/class", [fighter]);
            if (mastery != 0)
            {
                source = sourceRules.RecordChoice(source, root + "/class/" + fighter + "/masteries",
                    mastery == 1 ? [] : ["srd521:mastery:javelin", "srd521:mastery:flail"]);
            }
            if (increase)
            {
                source = sourceRules.RecordChoice(source, root + "/background", ["srd521:background:soldier"]);
                source = sourceRules.RecordChoice(source, root + "/background/srd521:background:soldier/ability-increases",
                    ["srd521:soldier-increases:con-str"]);
            }
            if (input.HasValue)
            {
                source = sourceRules.AssignAbilities(source, new Dictionary<string, int> { ["constitution"] = input.Value });
            }
            if (soldierReceipt)
            {
                source = sourceRules.RecordChoice(source, root + "/background", ["srd521:background:soldier"]);
                var equipment = root + "/background/srd521:background:soldier/equipment";
                source = sourceRules.RecordChoice(source, root + "/background/srd521:background:soldier/gaming-set", ["srd521:gaming-set:dice"]);
                source = sourceRules.RecordChoice(source, equipment, ["srd521:soldier-package:a"]);
                source = sourceRules.ClaimEquipment(source, equipment);
                // Receipt history remains independent from the subsequently changed choice.
                source = sourceRules.RecordChoice(source, equipment, ["srd521:soldier-package:b"]);
            }
            if (weapon)
            {
                var equipment = root + "/class/" + fighter + "/equipment";
                source = sourceRules.RecordChoice(source, equipment, ["srd521:fighter-package:a"]);
                source = sourceRules.ClaimEquipment(source, equipment);
                var weaponId = BuildRules.Facts(source).Receipts.SelectMany(receipt => receipt.Items)
                    .First(item => item.ElementId == "srd521:item:greatsword").Id;
                source = sourceRules.Equip(source, null, weaponId);
            }
            if (inactive)
            {
                source = sourceRules.SetSourceRestrictions(source, []);
            }
            var character = Character.Reconstitute(new(fixture.Storage.CharacterId), fixture.Storage.Owner, "Trusted Fighter planner",
                new(fixture.Ruleset, fixture.Planner.Pair.Source, source), CharacterNavigation.Initial("concept"));
            await using (var context = new CharactersContext(fixture.Storage.Options))
            {
                await context.Set<CharacterBuildRecord>().ExecuteDeleteAsync(token);
                await context.Set<Character>().ExecuteDeleteAsync(token);
            }
            await fixture.Builds.CreateAsync(character, token);
            await using (var context = new CharactersContext(fixture.Storage.Options))
            {
                await context.Set<CharacterBuildRecord>().ExecuteUpdateAsync(setters => setters
                    .SetProperty(row => row.Revision, 6L).SetProperty(row => row.Sheet, "prior-source-sheet")
                    .SetProperty(row => row.SheetRevision, 6L).SetProperty(row => row.OperationId, fixture.Storage.Operation), token);
            }
            return fixture;
        }
        catch
        {
            await fixture.DisposeAsync();
            throw;
        }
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
