using System.Net;
using System.Net.Http.Json;
using AwesomeAssertions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Starlights.Modules.Characters.Data;
using Starlights.Modules.Characters.Data.EntityFramework;
using Starlights.Modules.Characters.Data.EntityFramework.Building;
using Starlights.Modules.Characters.Domain.Characters;
using Starlights.Modules.Characters.Domain.Classes;
using Starlights.Modules.Characters.Domain.Registrations;
using Starlights.Modules.Characters.Endpoints.Building;
using Starlights.Modules.Characters.Endpoints.Characters.CreateCharacter;
using Starlights.RuleSets.DND5E5.Building;
using Starlights.RuleSets.DND5E5.Rules;

namespace Starlights.Modules.Characters.Integration.Tests;

public sealed partial class FighterChoiceIntegrationTests
{
    [TestMethod]
    public async Task G04_PinnedFighterRejectsLegacyWriters_ButDatabaseInjectionCanCoexist()
    {
        // arrange - create a real old-content Fighter through the authenticated production writer
        await UseReferenceHost();
        using var owner = await SignIn("owner");
        using var create = await Write(owner, "/api/characters", new CreateCharacterRequest
        {
            RulesetId = "DND5E5", PackId = "srd-5.2.1", PackVersion = "0.2.0",
            CharacterElementId = "srd521:character:default", Name = "G04 class authority"
        });
        create.StatusCode.Should().Be(HttpStatusCode.Created, await create.Content.ReadAsStringAsync(testContext.CancellationToken));
        var id = (await create.Content.ReadFromJsonAsync<CreateCharacterResponse>(testContext.CancellationToken))!.Id;
        id.Should().NotBeEmpty();
        await Action(owner, id, "choices", new RecordCharacterChoiceRequest(0, Guid.NewGuid(), _selection, [_fighter]));
        var before = await ReadStored(id);
        BuildRules.Facts(new Ruleset().DeserializePersistedComposition(before.Composition))
            .Choices[_selection].Should().Equal(_fighter);

        var factory = _host.Services.GetRequiredService<IDbContextFactory<CharactersContext>>();
        Guid ownerId;
        await using (var context = await factory.CreateDbContextAsync(testContext.CancellationToken))
        {
            var root = await context.Set<Character>().SingleAsync(row => row.Id == new CharacterId(id), testContext.CancellationToken);
            ownerId = root.OwnerId;
            root.RulesetId.Should().Be("DND5E5");
            (await context.Set<ClassComponent>().CountAsync(row => row.ParentCharacter == root.Id, testContext.CancellationToken)).Should().Be(0);
            var record = await context.Set<CharacterBuildRecord>().SingleAsync(row => row.CharacterId == root.Id, testContext.CancellationToken);
            record.PackVersion.Should().Be("0.2.0");
        }

        // act - legacy registration and level endpoints are blocked on the pinned Character
        using var register = await Write(owner, $"/api/characters/{id}/builder/selection-rules/{Guid.NewGuid()}/register",
            new { parentRegistration = Guid.NewGuid(), elementId = Guid.NewGuid() });
        using var level = await Write(owner, $"/api/characters/{id}/classes/{Guid.NewGuid()}/level", new { newLevel = 2 });
        register.StatusCode.Should().Be(HttpStatusCode.Conflict);
        level.StatusCode.Should().Be(HttpStatusCode.Conflict);
        using var mixedCreate = await Write(owner, "/api/characters", new CreateCharacterRequest
        {
            CharacterCreationOptionId = Guid.NewGuid(), RulesetId = "DND5E5", Name = "Mixed request"
        });
        mixedCreate.StatusCode.Should().Be(HttpStatusCode.BadRequest);

        // assert - save/reopen uses a component-free aggregate, and AddComponent enforces the invariant
        await UseReferenceHost();
        using var reopened = await SignIn("owner");
        (await ReadG04Build(reopened, id)).Content.PackVersion.Should().Be("0.2.0");
        (await ReadStored(id)).Should().Be(before);
        factory = _host.Services.GetRequiredService<IDbContextFactory<CharactersContext>>();
        using (var scope = _host.Services.CreateScope())
        {
            var store = scope.ServiceProvider.GetRequiredService<ICharacterBuildStore>();
            var restored = (await store.GetAsync(id, ownerId, testContext.CancellationToken))!;
            restored.Components.Should().BeEmpty();
            Action add = () => restored.AddComponent(ClassComponent.Create(restored.Id));
            add.Should().Throw<InvalidOperationException>().WithMessage("*Legacy components cannot be attached*");
        }

        // act - intentionally bypass the aggregate writer using EF to probe database constraints
        var injected = ClassComponent.Create(new CharacterId(id));
        injected.CreateClass(RegistrationId.New(), "Fighter");
        await using (var context = await factory.CreateDbContextAsync(testContext.CancellationToken))
        {
            context.Add(injected);
            await context.SaveChangesAsync(testContext.CancellationToken);
        }

        // assert - relational coexistence is not a production-created valid mixed aggregate
        await using (var context = await factory.CreateDbContextAsync(testContext.CancellationToken))
        {
            var storedClass = await context.Set<ClassComponent>().Include(component => component.Classes)
                .SingleAsync(component => component.ParentCharacter == new CharacterId(id), testContext.CancellationToken);
            storedClass.Classes.Should().ContainSingle(item => item.Name == "Fighter");
            (await context.Set<CharacterBuildRecord>().SingleAsync(record => record.CharacterId == new CharacterId(id),
                testContext.CancellationToken)).PackVersion.Should().Be("0.2.0");
        }
        using (var scope = _host.Services.CreateScope())
        {
            var restored = await scope.ServiceProvider.GetRequiredService<ICharacterBuildStore>()
                .GetAsync(id, ownerId, testContext.CancellationToken);
            restored!.Components.Should().BeEmpty();
        }
        (await ReadStored(id)).Should().Be(before);
    }
}
