using System.Collections.Concurrent;
using AwesomeAssertions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Starlights.Application.Content;
using Starlights.Modules.Characters.Data;
using Starlights.Modules.Characters.Data.EntityFramework;
using Starlights.Modules.Characters.Data.EntityFramework.Building;
using Starlights.Modules.Characters.Domain.Building;
using Starlights.Modules.Characters.Domain.Characters;
using Starlights.RuleSets.TEST;

namespace Modules.Characters.Integration.Tests.ContentMigration;

/// <summary>Exercises approved contextual dispatch through real stores and isolated relational fixtures.</summary>
[TestClass]
public sealed class ContextualReconstitutionTests(TestContext testContext)
{
    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public async Task BothStores_ProjectActualOwnerMatchedContext(bool sqlServer)
    {
        // arrange
        await using var fixture = await MigrationFixture.CreateAsync(sqlServer, testContext.CancellationToken);
        await SetTarget(fixture);
        var provider = new ContextProvider(fixture);
        using var services = Services(provider);
        var resolver = services.GetRequiredService<IPersistedCompositionContentValidatorResolver>();
        var rulesets = new CharacterRulesets([new ContextRuleset(provider.Key)]);

        // act
        var character = await Builds(fixture, rulesets, resolver).GetAsync(fixture.CharacterId, fixture.Owner, testContext.CancellationToken);
        var state = await Edits(fixture, rulesets, resolver).ReadAsync(fixture.CharacterId, fixture.Owner, testContext.CancellationToken);
        var other = await Builds(fixture, rulesets, resolver).GetAsync(fixture.CharacterId, Guid.NewGuid(), testContext.CancellationToken);

        // assert
        character.Should().NotBeNull();
        state!.Character.Id.Should().Be(character!.Id);
        other.Should().BeNull();
        provider.Contexts.Should().HaveCount(2);
        provider.Contexts.Should().OnlyContain(context => context.CharacterId == fixture.CharacterId
            && context.OwnerId == fixture.Owner && context.Revision == 0 && context.Acceptance == null
            && context.RawPackSha256 == fixture.Descriptor.Target.Sha256);
    }

    [TestMethod]
    [DataRow("missing-context")]
    [DataRow("separate-context")]
    [DataRow("wrong-type")]
    [DataRow("wrong-key")]
    [DataRow("wrong-digest")]
    public async Task BothStores_RejectMissingOrMismatchedSameValidator(string fault)
    {
        // arrange
        await using var fixture = await MigrationFixture.CreateAsync(false, testContext.CancellationToken);
        await SetTarget(fixture);
        var required = new ContextProvider(fixture);
        var requiredKey = required.Key;
        var provider = fault is "missing-context" or "separate-context" ? new ContextFreeProvider(fixture) : required;
        if (fault == "wrong-type") { provider.Type = typeof(object); }
        if (fault == "wrong-key") { provider.CapabilityKey = new("TEST", "different", "2.0.0", "neutral:character", "context-probe", 1); }
        if (fault == "wrong-digest") { provider.Digest = new string('B', 64); }
        using var services = Services(provider, fault == "separate-context" ? required : null);
        var resolver = services.GetRequiredService<IPersistedCompositionContentValidatorResolver>();
        var rulesets = new CharacterRulesets([new ContextRuleset(requiredKey)]);
        var snapshot = await fixture.SnapshotAsync(testContext.CancellationToken);

        // act
        var buildRead = () => Builds(fixture, rulesets, resolver).GetAsync(fixture.CharacterId, fixture.Owner, testContext.CancellationToken);
        var editRead = () => Edits(fixture, rulesets, resolver).ReadAsync(fixture.CharacterId, fixture.Owner, testContext.CancellationToken);

        // assert
        await buildRead.Should().ThrowAsync<CompositionContentValidatorConfigurationException>();
        await editRead.Should().ThrowAsync<CompositionContentValidatorConfigurationException>();
        provider.ContextFreeCalls.Should().Be(0);
        (await fixture.SnapshotAsync(testContext.CancellationToken)).Should().Be(snapshot);
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public async Task ActualRegistry_RejectsMissingAndDuplicateProvider(bool duplicate)
    {
        // arrange
        await using var fixture = await MigrationFixture.CreateAsync(false, testContext.CancellationToken);
        var provider = new ContextProvider(fixture);
        var services = new ServiceCollection();
        services.AddSingleton(new CapabilityAdvertisement(provider.Key, provider.ExpectedRawPackSha256,
            provider.InterpreterType, provider.CompositionType, provider.AdapterId));
        if (duplicate)
        {
            services.AddSingleton<ICharacterCapabilityProvider>(provider);
            services.AddSingleton<ICharacterCapabilityProvider>(new ContextProvider(fixture));
        }
        services.AddSingleton<CharacterCapabilityRegistry>();
        using var built = services.BuildServiceProvider();

        // act
        Action resolve = () => built.GetRequiredService<CharacterCapabilityRegistry>();

        // assert
        resolve.Should().Throw<InvalidOperationException>();
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public async Task FinalEditCandidate_UsesReceiptIdentity_RejectsWithoutWrite_AndPreviewReplayDoesNotRevalidate(bool sqlServer)
    {
        // arrange
        await using var fixture = await MigrationFixture.CreateAsync(sqlServer, testContext.CancellationToken);
        await SetTarget(fixture);
        var provider = new ContextProvider(fixture);
        using var services = Services(provider);
        var resolver = services.GetRequiredService<IPersistedCompositionContentValidatorResolver>();
        var rulesets = new CharacterRulesets([new ContextRuleset(provider.Key)]);
        var edits = Edits(fixture, rulesets, resolver);
        var operation = new CharacterEditOperationRequest(Guid.NewGuid(), "context-edit", fixture.Pair.Target, 0, new string('A', 64));
        var acceptance = EditAcceptanceCandidate.Create(operation.OperationId, 0);
        var before = (await edits.ReadAsync(fixture.CharacterId, fixture.Owner, testContext.CancellationToken))!.Character;
        before.Rename("Candidate", acceptance);
        provider.RejectCandidate = true;
        var snapshot = await fixture.SnapshotAsync(testContext.CancellationToken);

        // act
        var rejected = () => edits.AcceptAsync(before, operation, testContext.CancellationToken);
        await rejected.Should().ThrowAsync<InvalidOperationException>();
        var unchanged = await fixture.SnapshotAsync(testContext.CancellationToken);
        provider.RejectCandidate = false;
        var accepted = await edits.AcceptAsync(before, operation, testContext.CancellationToken);
        var stale = await edits.AcceptAsync(before, operation, testContext.CancellationToken);
        var receipt = await edits.FindOperationAsync(fixture.CharacterId, fixture.Owner, operation.OperationId, testContext.CancellationToken);
        var preview = new CharacterEditOperationRequest(Guid.NewGuid(), "context-preview", fixture.Pair.Target, 1, new string('C', 64));
        await edits.PreparePreviewAsync(fixture.CharacterId, fixture.Owner, preview, _ => Task.FromResult("payload"), testContext.CancellationToken);
        var current = (await edits.ReadAsync(fixture.CharacterId, fixture.Owner, testContext.CancellationToken))!.Character;
        var calls = 0;
        Task<Character> Apply(Character character, string payload, EditAcceptanceCandidate candidate, CancellationToken token)
        {
            calls++;
            character.Rename("Preview candidate", candidate);
            return Task.FromResult(character);
        }
        var confirmed = await edits.ConfirmPreviewAsync(current, fixture.Owner, preview, Apply, testContext.CancellationToken);
        var count = provider.Contexts.Count;
        var replay = await edits.ConfirmPreviewAsync(current, fixture.Owner, preview, Apply, testContext.CancellationToken);

        // assert
        unchanged.Should().Be(snapshot);
        accepted.Should().BeTrue();
        stale.Should().BeFalse();
        receipt.Should().BeOfType<CharacterAcceptedOperationReceipt>().Which.AcceptedRevision.Should().Be(1);
        calls.Should().Be(1);
        provider.Contexts.Count.Should().Be(count);
        replay.Should().BeEquivalentTo(confirmed);
        provider.Contexts.Should().Contain(context => context.Acceptance == acceptance && context.Revision == 1);
        provider.Contexts.Should().Contain(context => context.Acceptance != null
            && context.Acceptance.OperationId == preview.OperationId && context.Revision == 2);
    }

    [TestMethod]
    public async Task MigrationCandidate_ContextMatchesProtectedOperationAndAtomicReceipt()
    {
        // arrange
        await using var fixture = await MigrationFixture.CreateAsync(false, testContext.CancellationToken);
        var provider = new ContextProvider(fixture);
        using var services = Services(provider);
        var resolver = services.GetRequiredService<IPersistedCompositionContentValidatorResolver>();
        var rulesets = new CharacterRulesets([new ContextRuleset(provider.Key)]);
        var store = fixture.Store(rulesets: rulesets, validators: resolver);

        // act
        var preview = await store.PreviewAsync(fixture.CharacterId, fixture.Owner, fixture.Operation, fixture.Pair, testContext.CancellationToken);
        var confirmed = await store.ConfirmAsync(fixture.CharacterId, fixture.Owner, fixture.Operation,
            preview.ApprovalToken!, testContext.CancellationToken);

        // assert
        provider.Contexts.Where(context => context.IsMigrationCandidate).Should().NotBeEmpty()
            .And.OnlyContain(context => context.CharacterId == fixture.CharacterId && context.OwnerId == fixture.Owner
                && context.Acceptance!.OperationId == fixture.Operation && context.Acceptance.ExpectedRevision == 0
                && context.Revision == 1 && context.RawPackSha256 == fixture.Descriptor.Target.Sha256);
        (await Edits(fixture, rulesets, resolver).FindOperationAsync(
            fixture.CharacterId, fixture.Owner, fixture.Operation, testContext.CancellationToken)).Should().NotBeNull();
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public async Task BothStores_RejectInvalidSavedRevisionBeforeContextValidation(bool malformed)
    {
        // arrange
        await using var fixture = await MigrationFixture.CreateAsync(false, testContext.CancellationToken);
        await SetTarget(fixture);
        var provider = new ContextProvider(fixture);
        using var services = Services(provider);
        var resolver = services.GetRequiredService<IPersistedCompositionContentValidatorResolver>();
        var rulesets = new CharacterRulesets([new ContextRuleset(provider.Key)]);
        await using (var context = new CharactersContext(fixture.Options))
        {
            if (malformed)
            {
                await context.Database.ExecuteSqlRawAsync("UPDATE character_build SET revision = 'malformed'",
                    testContext.CancellationToken);
            }
            else
            {
                await context.Set<CharacterBuildRecord>().ExecuteUpdateAsync(setters =>
                    setters.SetProperty(row => row.Revision, -1L), testContext.CancellationToken);
            }
        }

        // act
        var builds = () => Builds(fixture, rulesets, resolver).GetAsync(fixture.CharacterId, fixture.Owner, testContext.CancellationToken);
        var edits = () => Edits(fixture, rulesets, resolver).ReadAsync(fixture.CharacterId, fixture.Owner, testContext.CancellationToken);

        // assert
        if (malformed)
        {
            await builds.Should().ThrowAsync<InvalidCastException>();
            await edits.Should().ThrowAsync<InvalidCastException>();
        }
        else
        {
            await builds.Should().ThrowAsync<InvalidCharacterStateException>();
            await edits.Should().ThrowAsync<InvalidCharacterStateException>();
        }
        provider.Contexts.Should().BeEmpty();
    }

    private static async Task SetTarget(MigrationFixture fixture)
    {
        await using var context = new CharactersContext(fixture.Options);
        await context.Set<CharacterBuildRecord>().ExecuteUpdateAsync(setters => setters
            .SetProperty(row => row.PackId, fixture.Pair.Target.PackId)
            .SetProperty(row => row.PackVersion, fixture.Pair.Target.PackVersion), CancellationToken.None);
    }

    private static CharacterBuildStore Builds(MigrationFixture fixture, CharacterRulesets rulesets,
        IPersistedCompositionContentValidatorResolver resolver)
    {
        return new(fixture.Factory, rulesets, resolver, NullLogger<CharacterBuildStore>.Instance);
    }

    private static CharacterEditStore Edits(MigrationFixture fixture, CharacterRulesets rulesets,
        IPersistedCompositionContentValidatorResolver resolver)
    {
        return new(fixture.Factory, rulesets, resolver, NullLogger<CharacterEditStore>.Instance);
    }

    private static ServiceProvider Services(ContextFreeProvider provider, ContextProvider? separate = null)
    {
        var services = new ServiceCollection();
        services.AddSingleton(new CapabilityAdvertisement(provider.Key, provider.ExpectedRawPackSha256,
            provider.InterpreterType, provider.CompositionType, provider.AdapterId));
        services.AddSingleton<ICharacterCapabilityProvider>(provider);
        services.AddSingleton<CharacterCapabilityRegistry>();
        if (separate is not null)
        {
            services.AddSingleton<IContextualPersistedCompositionContentValidator>(separate);
        }
        services.AddSingleton<IPersistedCompositionContentValidatorResolver>(sp => sp.GetRequiredService<CharacterCapabilityRegistry>());
        return services.BuildServiceProvider();
    }

    private sealed class ContextRuleset(CharacterCapabilityKey key) : ICharacterRuleset,
        IPersistedCharacterCompositionDecoder, IRequiredCompositionContentValidation,
        IRequiredContextualCompositionContentValidation
    {
        private readonly TestRuleset _inner = new();
        public string Id => _inner.Id;
        public Type CompositionType => _inner.CompositionType;
        public IReadOnlyList<CharacterCapabilityKey> RequiredValidatorKeys => [key];
        public CharacterCapabilityKey? RequiredValidatorFor(CharacterContentBinding content)
        {
            return content == key.Content ? key : null;
        }
        public CharacterCapabilityKey? RequiredContextualValidatorFor(CharacterContentBinding content)
        {
            return RequiredValidatorFor(content);
        }
        public ICharacterComposition Initialize(CharacterContentBinding content)
        {
            return _inner.Initialize(content);
        }
        public void Validate(ICharacterComposition composition)
        {
            _inner.Validate(composition);
        }
        public ICharacterComposition DeserializePersistedComposition(string json)
        {
            return _inner.DeserializePersistedComposition(json);
        }
    }

    private class ContextFreeProvider(MigrationFixture fixture) : ICharacterCapabilityProvider,
        IPersistedCompositionContentValidator, ICharacterCompositionReconciler
    {
        internal CharacterCapabilityKey CapabilityKey = new("TEST", fixture.Pair.Target.PackId, fixture.Pair.Target.PackVersion,
            fixture.Pair.Target.CharacterElementId, "context-probe", 1);
        internal Type Type = typeof(TestCharacterComposition);
        internal string Digest = fixture.Descriptor.Target.Sha256;
        internal int ContextFreeCalls;
        public CharacterCapabilityKey Key => CapabilityKey;
        public Type CompositionType => Type;
        public string ExpectedRawPackSha256 => fixture.Descriptor.Target.Sha256;
        public string? ValidatedRawPackSha256 => Digest;
        public Type InterpreterType => typeof(TestRuleset);
        public string AdapterId => "context-probe";
        public ICharacterCompositionReconciler Reconciler => this;
        public string RulesetId => "TEST";
        public CharacterContentBinding Content => Key.Content;
        public ICharacterComposition Reconcile(ICharacterComposition before, ICharacterComposition candidate, CompositionEditContext context)
        {
            return candidate;
        }
        public void ValidatePersistedComposition(ICharacterComposition composition)
        {
            ContextFreeCalls++;
            throw new InvalidOperationException("Context-free dispatch must not run.");
        }
    }

    private sealed class ContextProvider(MigrationFixture fixture) : ContextFreeProvider(fixture),
        IContextualPersistedCompositionContentValidator
    {
        internal readonly ConcurrentQueue<CharacterCompositionValidationContext> Contexts = new();
        internal bool RejectCandidate;
        public void ValidatePersistedComposition(ICharacterComposition composition, CharacterCompositionValidationContext context)
        {
            Contexts.Enqueue(context);
            if (RejectCandidate && context.Acceptance is not null)
            {
                throw new InvalidOperationException("Rejected final candidate.");
            }
            new TestRuleset().Validate(composition);
        }
    }
}
