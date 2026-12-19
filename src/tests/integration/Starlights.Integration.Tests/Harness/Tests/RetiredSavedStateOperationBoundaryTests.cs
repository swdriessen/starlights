using System.Text.Json;
using AwesomeAssertions;
using Microsoft.AspNetCore.Diagnostics;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Moq;
using Starlights.Modules.Characters.Data;
using Starlights.Modules.Characters.Domain.Building;
using Starlights.Modules.Characters.Endpoints;
using Starlights.Modules.Characters.Endpoints.Building;
using Starlights.Platform.Hosting;
using Starlights.RuleSets.DND5E5.Building;
using Starlights.RuleSets.DND5E5.Rules;

namespace Starlights.Integration.Harness.Tests;

[TestClass]
public sealed class RetiredSavedStateOperationBoundaryTests
{
    [TestMethod]
    public async Task RejectedSavedStateReadsAndEditsReturnSafeConflictWithoutInvokingMutationStore()
    {
        // arrange
        var ruleset = new Ruleset();
        var retired = new CharacterContentBinding("srd-5.2.1-f05", "99.0.0", "retired:character:unknown");
        var retiredComposition = new CharacterComposition(new BuildPart("awaiting-choices"), BuildFacts.Empty);
        Action rejectRetired = () => ruleset.Validate(retired, retiredComposition);
        var retiredError = rejectRetired.Should().Throw<InvalidSavedBuildCompositionException>().Which;

        Exception pendingFailure = retiredError;
        var snapshots = new Mock<ICharacterOwnedSnapshotReader>(MockBehavior.Strict);
        snapshots.Setup(reader => reader.ReadAsync(It.IsAny<Guid>(), It.IsAny<CancellationToken>()))
            .Returns((Guid _, CancellationToken _) => Task.FromException<CharacterEditState?>(pendingFailure));
        var editStore = new Mock<ICharacterEditStore>(MockBehavior.Strict);
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddOptions();
        services.AddCharacterWorkflows();
        services.RemoveAll<ICharacterOwnedSnapshotReader>();
        services.AddSingleton(snapshots.Object);
        services.AddSingleton(editStore.Object);
        services.AddSingleton(Mock.Of<ICurrentUser>(user => user.UserId == Guid.NewGuid()));
        services.AddSingleton(Mock.Of<ICharacterBuildPolicyResolver>(MockBehavior.Strict));
        services.AddSingleton(Mock.Of<ICharacterSheetCalculation>(MockBehavior.Strict));
        services.AddSingleton(Mock.Of<ICharacterBuildSnapshotProjector>(MockBehavior.Strict));
        using var provider = services.BuildServiceProvider();
        using var scope = provider.CreateScope();
        var workflows = scope.ServiceProvider.GetRequiredService<ICharacterBuildWorkflows>();
        var handler = scope.ServiceProvider.GetServices<IExceptionHandler>().Single();
        var characterId = Guid.NewGuid();

        // act / assert - every rejected read and edit uses the established safe error.
        foreach (var rejection in new[] { retiredError })
        {
            pendingFailure = rejection;
            var read = async () => await workflows.GetAsync(characterId, CancellationToken.None);
            (await read.Should().ThrowAsync<InvalidSavedBuildCompositionException>()).Which.Should().BeSameAs(rejection);
            await AssertSafeError(handler, provider, rejection);

            var edit = async () => await workflows.EditAsync(characterId,
                new NameCharacterRequest(0, Guid.NewGuid(), "Must not be saved"), CancellationToken.None);
            (await edit.Should().ThrowAsync<InvalidSavedBuildCompositionException>()).Which.Should().BeSameAs(rejection);
            await AssertSafeError(handler, provider, rejection);
        }

        snapshots.Verify(reader => reader.ReadAsync(characterId, It.IsAny<CancellationToken>()), Times.Exactly(2));
        snapshots.VerifyNoOtherCalls();
        editStore.VerifyNoOtherCalls();
    }

    private static async Task AssertSafeError(IExceptionHandler handler, IServiceProvider services, Exception exception)
    {
        var context = new DefaultHttpContext();
        context.RequestServices = services;
        await using var body = new MemoryStream();
        context.Response.Body = body;

        // act
        var handled = await handler.TryHandleAsync(context, exception, CancellationToken.None);

        // assert
        handled.Should().BeTrue();
        context.Response.StatusCode.Should().Be(StatusCodes.Status409Conflict);
        context.Response.ContentType.Should().StartWith("application/problem+json");
        body.Position = 0;
        using var problem = await JsonDocument.ParseAsync(body);
        problem.RootElement.GetProperty("code").GetString().Should().Be("character.saved-state-invalid");
        problem.RootElement.GetProperty("detail").GetString()
            .Should().Be("The saved Character cannot be read safely; no changes were made.");
    }
}
