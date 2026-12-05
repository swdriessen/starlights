using AwesomeAssertions;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.DataProtection.KeyManagement;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Moq;
using Starlights.Modules.Characters.Domain.Building;
using Starlights.Modules.Characters.Data;
using Starlights.Modules.Characters.Data.EntityFramework;
using Starlights.Modules.Characters.Data.EntityFramework.Building;
using Starlights.Modules.Characters.Data.EntityFramework.Building.Migration;
using Starlights.Modules.Characters.Domain.Building.Migration;

namespace Modules.Characters.Integration.Tests.ContentMigration;

[TestClass]
public sealed class CharacterMigrationPersistenceTests(TestContext testContext)
{
    [TestMethod]
    public async Task Preview_ReturnsProtectedOwnerFacingDetailsWithoutWriting()
    {
        // arrange
        await using var fixture = await MigrationFixture.CreateAsync(false, testContext.CancellationToken);
        var before = await fixture.SnapshotAsync(testContext.CancellationToken);

        // act
        var preview = await fixture.Store().PreviewAsync(fixture.CharacterId, fixture.Owner, fixture.Operation,
            fixture.Pair, testContext.CancellationToken);
        var otherOwner = await fixture.Store().PreviewAsync(fixture.CharacterId, Guid.NewGuid(), fixture.Operation,
            fixture.Pair, testContext.CancellationToken);

        // assert
        preview.ApprovalToken.Should().NotBeNullOrWhiteSpace();
        preview.Context.Should().NotBeNull();
        preview.Context!.Pair.Should().Be(fixture.Pair);
        preview.Context.SourceRevision.Should().Be(0);
        preview.Context.SourceDigest.Should().Be(fixture.Descriptor.Source.Sha256);
        preview.Context.TargetDigest.Should().Be(fixture.Descriptor.Target.Sha256);
        preview.Context.Readiness.Should().Be("ready");
        preview.Context.Information.SourceClassification.Should().Be("applicable");
        preview.Context.Information.TargetValidation.Should().Be("valid");
        preview.Context.Information.Detail.GetProperty("Label").GetString().Should().Be("neutral preview");
        otherOwner.Context.Should().BeNull();
        otherOwner.ApprovalToken.Should().BeNull();
        (await fixture.SnapshotAsync(testContext.CancellationToken)).Should().Be(before);
    }

    [TestMethod]
    public async Task ChangedPreviewDetails_RejectConfirmationWithoutWriting()
    {
        // arrange
        await using var fixture = await MigrationFixture.CreateAsync(false, testContext.CancellationToken);
        var token = await fixture.PreviewAsync(testContext.CancellationToken);
        var before = await fixture.SnapshotAsync(testContext.CancellationToken);
        fixture.Planner.PreviewLabel = "changed";

        // act
        Func<Task> confirm = () => fixture.Store().ConfirmAsync(fixture.CharacterId, fixture.Owner,
            fixture.Operation, token, testContext.CancellationToken);

        // assert
        await confirm.Should().ThrowAsync<CharacterOperationConflictException>();
        (await fixture.SnapshotAsync(testContext.CancellationToken)).Should().Be(before);
    }

    [TestMethod]
    [DataRow("unresolved", "valid")]
    [DataRow("applicable", "unresolved")]
    public async Task UnresolvedPreview_CannotIssueApproval(string classification, string validation)
    {
        // arrange
        await using var fixture = await MigrationFixture.CreateAsync(false, testContext.CancellationToken);
        fixture.Planner.Classification = classification;
        fixture.Planner.Validation = validation;
        var before = await fixture.SnapshotAsync(testContext.CancellationToken);

        // act
        var preview = await fixture.Store().PreviewAsync(fixture.CharacterId, fixture.Owner, fixture.Operation,
            fixture.Pair, testContext.CancellationToken);

        // assert
        preview.ApprovalToken.Should().BeNull();
        preview.Context!.Readiness.Should().Be("blocked");
        preview.Issues.Should().ContainSingle(issue => issue.Blocking);
        (await fixture.SnapshotAsync(testContext.CancellationToken)).Should().Be(before);
    }

    [TestMethod]
    public async Task MissingPlannerPreview_FailsClosedWithoutWriting()
    {
        // arrange
        await using var fixture = await MigrationFixture.CreateAsync(false, testContext.CancellationToken);
        fixture.Planner.OmitPreview = true;
        var before = await fixture.SnapshotAsync(testContext.CancellationToken);

        // act
        var preview = await fixture.Store().PreviewAsync(fixture.CharacterId, fixture.Owner, fixture.Operation,
            fixture.Pair, testContext.CancellationToken);

        // assert
        preview.ApprovalToken.Should().BeNull();
        preview.Context.Should().BeNull();
        preview.Issues.Should().ContainSingle(issue => issue.Blocking);
        (await fixture.SnapshotAsync(testContext.CancellationToken)).Should().Be(before);
    }

    [TestMethod]
    [DataRow("other", 1, "{\"Label\":\"ok\"}", false)]
    [DataRow("test-neutral", 2, "{\"Label\":\"ok\"}", false)]
    [DataRow("test-neutral", 1, "{\"Label\":\"ok\",\"Composition\":{}}", false)]
    [DataRow("test-neutral", 1, "{\"Label\":\"ok\",\"extra\":1}", false)]
    [DataRow("test-neutral", 1, "{\"Label\":\"a\",\"Label\":\"b\"}", false)]
    [DataRow("test-neutral", 1, "{\"Label\":42}", false)]
    [DataRow("test-neutral", 1, "{\"Composition\":{}}", true)]
    public async Task UnsupportedPreviewDetail_IsNotExposedOrApproved(string kind, int version, string detail, bool blocking)
    {
        // arrange
        await using var fixture = await MigrationFixture.CreateAsync(false, testContext.CancellationToken);
        fixture.Planner.PreviewKind = kind;
        fixture.Planner.PreviewVersion = version;
        fixture.Planner.PreviewJson = detail;
        fixture.Planner.Blocking = blocking;
        var before = await fixture.SnapshotAsync(testContext.CancellationToken);

        // act
        var preview = await fixture.Store().PreviewAsync(fixture.CharacterId, fixture.Owner, fixture.Operation,
            fixture.Pair, testContext.CancellationToken);

        // assert
        preview.ApprovalToken.Should().BeNull();
        preview.Context.Should().BeNull();
        preview.Issues.Should().ContainSingle(issue => issue.Blocking);
        (await fixture.SnapshotAsync(testContext.CancellationToken)).Should().Be(before);
    }

    [TestMethod]
    public async Task ValidatorRegistrations_RequireOneExactPairThroughDependencyInjection()
    {
        // arrange
        await using var fixture = await MigrationFixture.CreateAsync(false, testContext.CancellationToken);
        var before = await fixture.SnapshotAsync(testContext.CancellationToken);
        ICharacterMigrationPreviewDetailValidator[][] registrations =
        [
            [], [fixture.DetailValidator, fixture.DetailValidator],
            [new NeutralMigrationPreviewDetailValidator(fixture.Pair with { PolicyVersion = "other-policy" })]
        ];

        // act
        foreach (var validators in registrations)
        {
            await using var services = fixture.Services(validators);
            var preview = await services.GetRequiredService<CharacterMigrationStore>().PreviewAsync(fixture.CharacterId,
                fixture.Owner, fixture.Operation, fixture.Pair, testContext.CancellationToken);

            // assert
            preview.ApprovalToken.Should().BeNull();
            preview.Context.Should().BeNull();
            preview.Issues.Should().ContainSingle(issue => issue.Blocking);
        }
        (await fixture.SnapshotAsync(testContext.CancellationToken)).Should().Be(before);
    }

    [TestMethod]
    public async Task InvalidDetailDuringConfirmation_RejectsWithoutWriting()
    {
        // arrange
        await using var fixture = await MigrationFixture.CreateAsync(false, testContext.CancellationToken);
        var token = await fixture.PreviewAsync(testContext.CancellationToken);
        var before = await fixture.SnapshotAsync(testContext.CancellationToken);
        fixture.Planner.PreviewJson = "{\"Label\":\"ok\",\"Composition\":{}}";

        // act
        Func<Task> confirm = () => fixture.Store().ConfirmAsync(fixture.CharacterId, fixture.Owner,
            fixture.Operation, token, testContext.CancellationToken);

        // assert
        await confirm.Should().ThrowAsync<CharacterOperationConflictException>();
        (await fixture.SnapshotAsync(testContext.CancellationToken)).Should().Be(before);
    }

    [TestMethod]
    public async Task AcceptedReceipt_ReplaysThroughDependencyInjectionWithoutValidator()
    {
        // arrange
        await using var fixture = await MigrationFixture.CreateAsync(false, testContext.CancellationToken);
        var token = await fixture.PreviewAsync(testContext.CancellationToken);
        var receipt = await fixture.Store().ConfirmAsync(fixture.CharacterId, fixture.Owner, fixture.Operation,
            token, testContext.CancellationToken);
        var before = await fixture.SnapshotAsync(testContext.CancellationToken);
        await using var services = fixture.Services([]);

        // act
        var replay = await services.GetRequiredService<CharacterMigrationStore>().ConfirmAsync(fixture.CharacterId,
            fixture.Owner, fixture.Operation, token, testContext.CancellationToken);

        // assert
        replay.Should().Be(receipt);
        fixture.Planner.Calls.Should().Be(2);
        (await fixture.SnapshotAsync(testContext.CancellationToken)).Should().Be(before);
    }

    [TestMethod]
    public async Task AcceptedReceipt_ReplaysWithoutConstructingBrokenValidator()
    {
        // arrange
        await using var fixture = await MigrationFixture.CreateAsync(false, testContext.CancellationToken);
        var token = await fixture.PreviewAsync(testContext.CancellationToken);
        var receipt = await fixture.Store().ConfirmAsync(fixture.CharacterId, fixture.Owner, fixture.Operation,
            token, testContext.CancellationToken);
        var before = await fixture.SnapshotAsync(testContext.CancellationToken);
        var registrations = new ServiceCollection();
        registrations.AddSingleton<IDbContextFactory<CharactersContext>>(fixture.Factory);
        registrations.AddSingleton(fixture.Rulesets);
        registrations.AddSingleton(fixture.Validators);
        registrations.AddSingleton(fixture.Descriptor);
        registrations.AddSingleton<ICharacterMigrationPlanner>(fixture.Planner);
        registrations.AddSingleton<ICharacterMigrationPreviewDetailValidator>(_ =>
            throw new InvalidOperationException("Validator construction should not occur during replay."));
        registrations.AddSingleton(fixture.Protection);
        registrations.AddSingleton<TimeProvider>(fixture.Clock);
        registrations.AddTransient<CharacterMigrationStore>();
        await using var services = registrations.BuildServiceProvider();

        // act
        var replay = await services.GetRequiredService<CharacterMigrationStore>().ConfirmAsync(fixture.CharacterId,
            fixture.Owner, fixture.Operation, token, testContext.CancellationToken);

        // assert
        replay.Should().Be(receipt);
        fixture.Planner.Calls.Should().Be(2);
        (await fixture.SnapshotAsync(testContext.CancellationToken)).Should().Be(before);
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public async Task PreviewDeclineBlockingAndFailure_WriteNoCharacterOrOperationState(bool sqlServer)
    {
        await using var fixture = await MigrationFixture.CreateAsync(sqlServer, testContext.CancellationToken);
        var before = await fixture.SnapshotAsync(testContext.CancellationToken);
        await fixture.PreviewAsync(testContext.CancellationToken); // Discarding the token is decline.
        fixture.Planner.Blocking = true;
        (await fixture.Store().PreviewAsync(fixture.CharacterId, fixture.Owner, fixture.Operation,
            fixture.Pair, testContext.CancellationToken)).ApprovalToken.Should().BeNull();
        fixture.Planner.Fail = true;
        Func<Task> failure = () => fixture.PreviewAsync(testContext.CancellationToken);
        await failure.Should().ThrowAsync<InvalidOperationException>();
        (await fixture.SnapshotAsync(testContext.CancellationToken)).Should().Be(before);
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public async Task ApproveAtomicallyChangesPinAndFactsInvalidatesSheet_AndReplaysOriginalAfterLaterEdit(bool sqlServer)
    {
        await using var fixture = await MigrationFixture.CreateAsync(sqlServer, testContext.CancellationToken);
        var token = await fixture.PreviewAsync(testContext.CancellationToken);
        var before = await fixture.Factory.CreateDbContextAsync(testContext.CancellationToken);
        await using (before)
        {
            var old = await before.Set<CharacterBuildRecord>().SingleAsync(testContext.CancellationToken);
            var navigation = old.NavigationJson;
            var composition = old.Composition;
            var receipt = await fixture.Store().ConfirmAsync(fixture.CharacterId, fixture.Owner, fixture.Operation,
                token, testContext.CancellationToken);
            receipt.AcceptedRevision.Should().Be(1);
            receipt.FingerprintVersion.Should().Be(3);
            receipt.OwnerIdAtAcceptance.Should().Be(fixture.Owner);
            await using var verify = new CharactersContext(fixture.Options);
            var current = await verify.Set<CharacterBuildRecord>().SingleAsync(testContext.CancellationToken);
            current.PackId.Should().Be(fixture.Pair.Target.PackId);
            current.PackVersion.Should().Be(fixture.Pair.Target.PackVersion);
            current.NavigationJson.Should().Be(navigation);
            current.Composition.Should().Be(composition);
            current.Status.Should().Be("pending");
            current.Sheet.Should().BeNull();
            current.SheetRevision.Should().BeNull();
            await verify.Set<CharacterBuildRecord>().ExecuteUpdateAsync(setters => setters
                .SetProperty(row => row.Revision, 2L).SetProperty(row => row.Sheet, "later-target-sheet")
                .SetProperty(row => row.SheetRevision, 2L), testContext.CancellationToken);
            var later = await fixture.SnapshotAsync(testContext.CancellationToken);
            fixture.Clock.Now = fixture.Clock.Now.AddHours(1);
            var replay = await fixture.Store().ConfirmAsync(fixture.CharacterId, fixture.Owner, fixture.Operation,
                token, testContext.CancellationToken);
            replay.Should().Be(receipt);
            fixture.Planner.Calls.Should().Be(2);
            (await fixture.SnapshotAsync(testContext.CancellationToken)).Should().Be(later);
        }
    }

    [TestMethod]
    [DataRow("owner")]
    [DataRow("tamper")]
    [DataRow("expiry")]
    [DataRow("key")]
    public async Task UnacceptedInvalidApproval_CannotWrite(string invalidity)
    {
        await using var fixture = await MigrationFixture.CreateAsync(false, testContext.CancellationToken);
        var token = await fixture.PreviewAsync(testContext.CancellationToken);
        var before = await fixture.SnapshotAsync(testContext.CancellationToken);
        var owner = invalidity == "owner" ? Guid.NewGuid() : fixture.Owner;
        if (invalidity == "tamper") { token = token[..^10] + "AAAAAAAAAA"; }
        if (invalidity == "expiry") { fixture.Clock.Now = fixture.Clock.Now.AddHours(1); }
        var store = invalidity == "key"
            ? fixture.Store(protection: DataProtectionProvider.Create(new DirectoryInfo(Path.Combine(fixture.DirectoryPath, "other-keys"))))
            : fixture.Store();
        Func<Task> confirm = () => store.ConfirmAsync(fixture.CharacterId, owner, fixture.Operation,
            token, testContext.CancellationToken);
        await confirm.Should().ThrowAsync<CharacterOperationConflictException>();
        (await fixture.SnapshotAsync(testContext.CancellationToken)).Should().Be(before);
    }

    [TestMethod]
    [DataRow("pin")]
    [DataRow("revision")]
    [DataRow("name")]
    [DataRow("navigation")]
    [DataRow("sheet")]
    public async Task ChangedProtectedSource_IsStaleNoWrite(string change)
    {
        await using var fixture = await MigrationFixture.CreateAsync(false, testContext.CancellationToken);
        var token = await fixture.PreviewAsync(testContext.CancellationToken);
        await using (var edit = new CharactersContext(fixture.Options))
        {
            var build = await edit.Set<CharacterBuildRecord>().Include(row => row.Character).SingleAsync(testContext.CancellationToken);
            switch (change)
            {
                case "pin": build.PackVersion = "1.1.0"; break;
                case "revision": build.Revision++; break;
                case "name": edit.Entry(build.Character).Property(row => row.Name).CurrentValue = "Changed"; break;
                case "navigation": build.NavigationJson = "{}"; break;
                case "sheet": build.Sheet = "background-sheet-change"; break;
            }
            await edit.SaveChangesAsync(testContext.CancellationToken);
        }
        var before = await fixture.SnapshotAsync(testContext.CancellationToken);
        Func<Task> confirm = () => fixture.Store().ConfirmAsync(fixture.CharacterId, fixture.Owner, fixture.Operation,
            token, testContext.CancellationToken);
        await confirm.Should().ThrowAsync<CharacterOperationConflictException>();
        (await fixture.SnapshotAsync(testContext.CancellationToken)).Should().Be(before);
    }

    [TestMethod]
    public async Task MissingDuplicateMismatchedAndUntrustedPlannerRegistrations_FailClosed()
    {
        await using var fixture = await MigrationFixture.CreateAsync(false, testContext.CancellationToken);
        var before = await fixture.SnapshotAsync(testContext.CancellationToken);
        foreach (var planners in new ICharacterMigrationPlanner[][]
        {
            [], [fixture.Planner, fixture.Planner],
            [new NeutralMigrationPlanner(fixture.Pair with { PolicyVersion = "other-policy" })]
        })
        {
            (await fixture.Store(planners: planners).PreviewAsync(fixture.CharacterId, fixture.Owner,
                fixture.Operation, fixture.Pair, testContext.CancellationToken)).ApprovalToken.Should().BeNull();
        }
        (await fixture.Store(descriptors: []).PreviewAsync(fixture.CharacterId, fixture.Owner,
            fixture.Operation, fixture.Pair, testContext.CancellationToken)).ApprovalToken.Should().BeNull();
        (await fixture.Store(descriptors: [fixture.Descriptor, fixture.Descriptor]).PreviewAsync(fixture.CharacterId,
            fixture.Owner, fixture.Operation, fixture.Pair, testContext.CancellationToken)).ApprovalToken.Should().BeNull();
        var untrusted = fixture.Descriptor with { Source = fixture.Descriptor.Source with { Sha256 = new string('0', 64) } };
        Func<Task> preview = () => fixture.Store(descriptors: [untrusted]).PreviewAsync(fixture.CharacterId,
            fixture.Owner, fixture.Operation, fixture.Pair, testContext.CancellationToken);
        await preview.Should().ThrowAsync<CharacterOperationConflictException>();
        (await fixture.SnapshotAsync(testContext.CancellationToken)).Should().Be(before);
    }

    [TestMethod]
    public async Task SameOperationWithChangedFingerprint_IsConflict_NotAnotherMigration()
    {
        await using var fixture = await MigrationFixture.CreateAsync(false, testContext.CancellationToken);
        var oldToken = await fixture.PreviewAsync(testContext.CancellationToken);
        await using (var edit = new CharactersContext(fixture.Options))
        {
            await edit.Set<CharacterBuildRecord>().ExecuteUpdateAsync(setters =>
                setters.SetProperty(row => row.Sheet, "new-source-sheet"), testContext.CancellationToken);
        }
        var newToken = await fixture.PreviewAsync(testContext.CancellationToken);
        await fixture.Store().ConfirmAsync(fixture.CharacterId, fixture.Owner, fixture.Operation, newToken, testContext.CancellationToken);
        var accepted = await fixture.SnapshotAsync(testContext.CancellationToken);
        Func<Task> replay = () => fixture.Store().ConfirmAsync(fixture.CharacterId, fixture.Owner,
            fixture.Operation, oldToken, testContext.CancellationToken);
        await replay.Should().ThrowAsync<CharacterOperationConflictException>();
        (await fixture.SnapshotAsync(testContext.CancellationToken)).Should().Be(accepted);
    }

    [TestMethod]
    public async Task PersistedKeyRingRestartAndRotation_PreserveIntegrity_IndependentLookupNeedsNoToken()
    {
        await using var fixture = await MigrationFixture.CreateAsync(false, testContext.CancellationToken);
        var token = await fixture.PreviewAsync(testContext.CancellationToken);
        fixture.KeyServices.GetRequiredService<IKeyManager>().CreateNewKey(DateTimeOffset.UtcNow.AddSeconds(-1),
            DateTimeOffset.UtcNow.AddDays(90));
        var restarted = DataProtectionProvider.Create(new DirectoryInfo(Path.Combine(fixture.DirectoryPath, "keys")));
        var receipt = await fixture.Store(protection: restarted).ConfirmAsync(fixture.CharacterId, fixture.Owner,
            fixture.Operation, token, testContext.CancellationToken);
        (await fixture.Store().FindReceiptAsync(fixture.CharacterId, fixture.Owner, fixture.Operation,
            testContext.CancellationToken)).Should().Be(receipt);
        (await fixture.Store().FindReceiptAsync(fixture.CharacterId, Guid.NewGuid(), fixture.Operation,
            testContext.CancellationToken)).Should().BeNull();
    }

    [TestMethod]
    public async Task SQLiteImmediateTransaction_ExcludesAnotherWriterBeforeAnyProtectedRead()
    {
        await using var fixture = await MigrationFixture.CreateAsync(false, testContext.CancellationToken);
        await using var context = new CharactersContext(fixture.Options);
        await using (var transaction = await MigrationLocks.BeginAsync(context, testContext.CancellationToken))
        {
            await using var competitor = new SqliteConnection(fixture.ConnectionString);
            await competitor.OpenAsync(testContext.CancellationToken);
            Action acquire = () => { using var blocked = competitor.BeginTransaction(deferred: false); };
            acquire.Should().Throw<SqliteException>().Which.SqliteErrorCode.Should().Be(5);
        }
        await using var released = new SqliteConnection(fixture.ConnectionString);
        await released.OpenAsync(testContext.CancellationToken);
        using var permitted = released.BeginTransaction(deferred: false);
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public async Task ReceiptInsertFailure_RollsBackPinRevisionSheetAndReceipt_ThenSameOperationCanResolve(bool sqlServer)
    {
        await using var fixture = await MigrationFixture.CreateAsync(sqlServer, testContext.CancellationToken);
        var token = await fixture.PreviewAsync(testContext.CancellationToken);
        var before = await fixture.SnapshotAsync(testContext.CancellationToken);
        await using (var fault = new CharactersContext(fixture.Options))
        {
            await fault.Database.ExecuteSqlRawAsync(sqlServer
                ? "CREATE TRIGGER [characters].[migration_receipt_fault] ON [characters].[character_edit_operations] AFTER INSERT AS THROW 51000, 'Injected receipt failure', 1;"
                : "CREATE TRIGGER migration_receipt_fault BEFORE INSERT ON character_edit_operations BEGIN SELECT RAISE(ABORT, 'Injected receipt failure'); END;", testContext.CancellationToken);
        }
        Func<Task> approve = () => fixture.Store().ConfirmAsync(fixture.CharacterId, fixture.Owner, fixture.Operation,
            token, testContext.CancellationToken);
        await approve.Should().ThrowAsync<DbUpdateException>();
        (await fixture.SnapshotAsync(testContext.CancellationToken)).Should().Be(before);
        await using (var repair = new CharactersContext(fixture.Options))
        {
            await repair.Database.ExecuteSqlRawAsync(sqlServer
                ? "DROP TRIGGER [characters].[migration_receipt_fault]" : "DROP TRIGGER migration_receipt_fault",
                testContext.CancellationToken);
        }
        (await fixture.Store().ConfirmAsync(fixture.CharacterId, fixture.Owner, fixture.Operation,
            token, testContext.CancellationToken)).AcceptedRevision.Should().Be(1);
    }

    [TestMethod]
    public async Task RequiredTargetValidator_MustMatchTrustedArtifactDigest_NotJustProviderValidationClaim()
    {
        await using var fixture = await MigrationFixture.CreateAsync(false, testContext.CancellationToken);
        var validator = new Mock<IPersistedCompositionContentValidator>();
        validator.SetupGet(value => value.Key).Returns(RequiredMigrationTestRuleset.RequiredKey);
        validator.SetupGet(value => value.CompositionType).Returns(typeof(Starlights.RuleSets.TEST.TestCharacterComposition));
        // Internally matching digests are still not the administrator-trusted target digest.
        validator.SetupGet(value => value.ExpectedRawPackSha256).Returns(new string('0', 64));
        validator.SetupGet(value => value.ValidatedRawPackSha256).Returns(new string('0', 64));
        var resolver = new Mock<IPersistedCompositionContentValidatorResolver>();
        resolver.Setup(value => value.ResolveRequired(RequiredMigrationTestRuleset.RequiredKey,
            typeof(Starlights.RuleSets.TEST.TestCharacterComposition))).Returns(validator.Object);
        var store = fixture.Store(rulesets: new CharacterRulesets([new RequiredMigrationTestRuleset()]), validators: resolver.Object);
        var before = await fixture.SnapshotAsync(testContext.CancellationToken);
        Func<Task> preview = () => store.PreviewAsync(fixture.CharacterId, fixture.Owner, fixture.Operation,
            fixture.Pair, testContext.CancellationToken);
        await preview.Should().ThrowAsync<CompositionContentValidatorConfigurationException>();
        (await fixture.SnapshotAsync(testContext.CancellationToken)).Should().Be(before);
    }

    [TestMethod]
    public async Task CasAffectedRowsMustBeOne_ZeroRowsNeverCreatesReceipt()
    {
        await using var fixture = await MigrationFixture.CreateAsync(false, testContext.CancellationToken);
        var token = await fixture.PreviewAsync(testContext.CancellationToken);
        var before = await fixture.SnapshotAsync(testContext.CancellationToken);
        await using var context = new CharactersContext(fixture.Options);
        await context.Database.ExecuteSqlRawAsync(
            "CREATE TRIGGER migration_cas_zero BEFORE UPDATE ON character_build BEGIN SELECT RAISE(IGNORE); END;",
            testContext.CancellationToken);
        Func<Task> confirm = () => fixture.Store().ConfirmAsync(fixture.CharacterId, fixture.Owner, fixture.Operation,
            token, testContext.CancellationToken);
        await confirm.Should().ThrowAsync<CharacterOperationConflictException>();
        (await fixture.SnapshotAsync(testContext.CancellationToken)).Should().Be(before);
    }

    [TestMethod]
    public async Task ArtifactChangesBetweenPreviewAndConfirmation_AreNoWrite()
    {
        await using var fixture = await MigrationFixture.CreateAsync(false, testContext.CancellationToken);
        var token = await fixture.PreviewAsync(testContext.CancellationToken);
        var changed = fixture.Descriptor with
        {
            Target = fixture.Descriptor.Target with { LoadAsync = _ => Task.FromResult(System.Text.Encoding.UTF8.GetBytes("changed-target")) }
        };
        var before = await fixture.SnapshotAsync(testContext.CancellationToken);
        Func<Task> confirm = () => fixture.Store(descriptors: [changed]).ConfirmAsync(fixture.CharacterId, fixture.Owner,
            fixture.Operation, token, testContext.CancellationToken);
        await confirm.Should().ThrowAsync<CharacterOperationConflictException>();
        (await fixture.SnapshotAsync(testContext.CancellationToken)).Should().Be(before);
    }
}
