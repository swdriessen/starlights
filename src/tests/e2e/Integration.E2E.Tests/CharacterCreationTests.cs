using System.Text.Json;
using Microsoft.Playwright;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Starlights.Integration.E2E.Tests.Hosting;
using Starlights.Integration.E2E.Tests.Pages;

namespace Starlights.Integration.E2E.Tests;

/// <summary>
/// Exercises creation of a saved Character without selecting build Elements.
/// </summary>
[TestClass]
[Ignore("Temporarily disabled while existing E2E tests are reworked for the account gateway.")]
public sealed class CharacterCreationTests(TestContext testContext)
{
    private E2EHost? _host;

    private E2EHost Host => _host ?? throw new InvalidOperationException("The Character browser is not initialized.");

    /// <summary>
    /// Starts an isolated application and signs in to the Character builder.
    /// </summary>
    [TestInitialize]
    public async Task StartBrowserAsync()
    {
        _host = await E2EHost.CreateBuilder(testContext)
            .WithBuilderApp()
            .WithDashboard()
            .WithVideo("create-adventurer.webm")
            .BuildAsync(testContext.CancellationToken);
        var password = $"Aa1!{Guid.NewGuid():N}";
        var dashboard = Host.GetPage<AspireDashboardPage>();
        await dashboard.CreateDemoAccountAsync(password);
        var signIn = Host.GetPage<SignInPage>();
        await signIn.OpenAsync();
        await signIn.SignInAsync("demo", password);
        await Assertions.Expect(signIn.SignOutButton).ToBeVisibleAsync();
    }

    /// <summary>
    /// Finalizes the recording and releases the application.
    /// </summary>
    [TestCleanup]
    public async Task StopBrowserAsync()
    {
        if (_host is not null)
        {
            await _host.DisposeAsync();
        }
    }

    /// <summary>
    /// Creates and reopens an Adventurer using the confirmed SRD catalog version.
    /// </summary>
    [TestMethod]
    // Cold startup, dashboard provisioning and Character creation share this budget.
    [Timeout(300_000, CooperativeCancellation = true)]
    public async Task CreateAdventurer_SavesCharacter()
    {
        // arrange
        const string characterName = "E2E Adventurer";
        var creation = Host.GetPage<CharacterCreationPage>();
        await creation.OpenAsync();

        // act
        var response = await creation.CreateAsync(characterName, "Adventurer / SRD 5.2.1 catalog v3.0.0");

        // assert
        Assert.AreEqual(201, response.Status, await response.TextAsync());
        using var created = JsonDocument.Parse(await response.TextAsync());
        var characterId = created.RootElement.GetProperty("id").GetGuid();
        Assert.AreNotEqual(Guid.Empty, characterId);
        var address = new Uri(Host.Address, $"/characters/{characterId}");
        await Assertions.Expect(Host.Page).ToHaveURLAsync(address.AbsoluteUri);
        var character = Host.GetPage<CharacterPage>();
        await character.OpenAsync(address);
        await Assertions.Expect(character.Name(characterName)).ToBeVisibleAsync();
    }
}
