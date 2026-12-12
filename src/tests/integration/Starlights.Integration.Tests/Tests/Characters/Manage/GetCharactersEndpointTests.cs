using AwesomeAssertions;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Starlights.Integration.Drivers.CharacterCreation;
using Starlights.Integration.Drivers.CharacterCreation.Endpoints;
using Starlights.Integration.Extensions;
using Starlights.Modules.Characters.Data.EntityFramework;

namespace Starlights.Integration.Tests.Characters.Manage;

[TestClass]
public sealed class GetCharactersEndpointTests : IntegrationTestBase
{
    private IntegrationHost _integration = default!;
    private CharacterCreationDriver _driver = default!;
    private string _directory = default!;

    [TestInitialize]
    public async Task Initialize()
    {
        _directory = Path.Combine(Path.GetTempPath(), $"Starlights.GetCharacters.Tests.{Guid.NewGuid():N}");
        Directory.CreateDirectory(_directory);
        await using (var characters = new CharactersContext(new DbContextOptionsBuilder<CharactersContext>()
            .UseSqlite($"Data Source={Path.Combine(_directory, "characters.db")};Pooling=False").Options))
        {
            await characters.Database.EnsureCreatedAsync();
        }
        _integration = IntegrationHost.CreateDefaultBuilder(this)
            .ConfigureServices(services =>
            {
                // Preserve the actual, internally registered ownership interceptor when replacing the provider.
                var ownershipInterceptor = services.Single(descriptor => descriptor.ServiceType.FullName
                    == "Starlights.Modules.Characters.Data.EntityFramework.CharacterOwnershipInterceptor").ServiceType;
                services.RemoveAll<DbContextOptions<CharactersContext>>();
                services.RemoveAll<IDbContextOptionsConfiguration<CharactersContext>>();
                services.AddDbContextFactory<CharactersContext>((provider, options) => options
                    .UseSqlite($"Data Source={Path.Combine(_directory, "characters.db")};Pooling=False")
                    .AddInterceptors((IInterceptor)provider.GetRequiredService(ownershipInterceptor)));
            })
            .Build();

        _driver = _integration.GetDriver<CharacterCreationDriver>();

        await _integration.InitializeElements();
    }

    [TestCleanup]
    public async Task Cleanup()
    {
        if (_integration is not null)
        {
            await _integration.DisposeAsync();
        }
        if (Directory.Exists(_directory))
        {
            Directory.Delete(_directory, recursive: true);
        }
    }

    [TestMethod]
    [Timeout(TestConstants.Timeout, CooperativeCancellation = true)]
    public async Task GetCharacters_Returns_List_Including_Created_Character()
    {
        // Arrange
        var characterId = await CreateCharacter();

        // Act
        var characters = await _driver.GetCharacters();

        // Assert
        characters.Should().Contain(c => c.CharacterId == characterId);
        characters.Should().AllSatisfy(c =>
        {
            c.Name.Should().NotBeNullOrWhiteSpace();
            c.CharacterId.Should().Be(characterId);
            c.PortraitUrl.Should().NotBeNullOrWhiteSpace();
            c.Level.Should().Be(0);
            c.Build.Should().BeEmpty();
        });
    }

    [TestMethod]
    [Timeout(TestConstants.Timeout, CooperativeCancellation = true)]
    public async Task GetCharacter_Returns_Created_Character()
    {
        // Arrange
        var characterId = await CreateCharacter();

        // Act
        var character = await _driver.GetCharacter(characterId);

        // Assert
        character.CharacterId.Should().Be(characterId);
        character.Name.Should().NotBeNullOrWhiteSpace();
        character.PortraitUrl.Should().NotBeNullOrWhiteSpace();
        character.Level.Should().Be(0);
        character.Build.Should().BeEmpty();
    }

    private async Task<Guid> CreateCharacter()
    {
        // These reads need the created row, not completion of unrelated registration events.
        var option = await _integration.GetDriver<CharacterCreationOptionsDriver>()
            .GetDefaultCharacterCreationOptionAsync();
        return await _integration.GetDriver<CharacterCreationEndpointDriver>()
            .CreateCharacterAsync(option.Id, "Integration Character", "/portrait.image");
    }
}
