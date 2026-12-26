using System.Text.Json;
using Microsoft.Playwright;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Starlights.Integration.Drivers.Identity;
using Starlights.Integration.E2E.Tests.Hosting;
using Starlights.Integration.E2E.Tests.Pages;
using Starlights.Integration.Extensions;

namespace Starlights.Integration.E2E.Tests;

/// <summary>
/// Exercises creation of a saved Character without selecting build Elements.
/// </summary>
[TestClass]
[Ignore("Temporarily disabled while existing E2E tests are reworked for the account gateway.")]
public sealed class CharacterCreationTests(TestContext testContext) : BrowserIntegrationTestBase
{
    private E2EHost? _browser;

    private E2EHost Browser => _browser ?? throw new InvalidOperationException("The Character browser is not initialized.");

    protected override bool UseAspire => true;

    protected override void ConfigureIntegrationHost(IntegrationHostBuilder builder)
    {
        builder.WithStarlightsAspireAppHost().WithDriver<IdentityDriver>().WithAspireBuilder();
    }

    /// <summary>
    /// Starts an isolated application and signs in to the Character builder.
    /// </summary>
    [TestInitialize]
    public async Task StartBrowserAsync()
    {
        _browser = await E2EHost.CreateBuilder(testContext)
            .WithIntegrationHost(Host)
            .WithVideo("create-adventurer.webm")
            .BuildAsync(testContext.CancellationToken);
        var password = $"Aa1!{Guid.NewGuid():N}";
        var username = "character-" + Guid.NewGuid().ToString("N");
        await Host.GetDriver<IdentityDriver>().CreateAccount(username, password);
        var signIn = Browser.GetPage<SignInPage>();
        await signIn.OpenAsync();
        await signIn.SignInAsync(username, password);
        await Assertions.Expect(signIn.SignOutButton).ToBeVisibleAsync();
    }

    /// <summary>
    /// Finalizes the recording and releases the application.
    /// </summary>
    [TestCleanup]
    public async Task StopBrowserAsync()
    {
        if (_browser is not null)
        {
            await _browser.DisposeAsync();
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
        var creation = Browser.GetPage<CharacterCreationPage>();
        await creation.OpenAsync();

        // act
        var response = await creation.CreateAsync(characterName, "Adventurer / SRD 5.2.1 catalog v3.0.0");

        // assert
        Assert.AreEqual(201, response.Status, await response.TextAsync());
        using var created = JsonDocument.Parse(await response.TextAsync());
        var characterId = created.RootElement.GetProperty("id").GetGuid();
        Assert.AreNotEqual(Guid.Empty, characterId);
        var address = new Uri(Browser.Address, $"/characters/{characterId}");
        await Assertions.Expect(Browser.Page).ToHaveURLAsync(address.AbsoluteUri);
        var character = Browser.GetPage<CharacterPage>();
        await character.OpenAsync(address);
        await Assertions.Expect(character.Name(characterName)).ToBeVisibleAsync();
    }
}
