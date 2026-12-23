using System.Net;
using System.Net.Http.Json;
using System.Security.Claims;
using System.Text.Json;
using AwesomeAssertions;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Starlights.Integration.Drivers.Identity;
using Starlights.Integration.Extensions;
using Starlights.Modules.Characters.Data.EntityFramework;
using Starlights.Modules.Characters.Domain.Characters;
using Starlights.Modules.Characters.Domain.Services;
using Starlights.Modules.Identity.Accounts;
using Starlights.Modules.Identity.Features.Antiforgery;
using Starlights.Modules.Identity.Features.Session;
using Starlights.Modules.Identity.Features.SignIn;

namespace Starlights.Integration.Identity;

[TestClass]
public sealed class IdentityEndpointsTests(TestContext testContext) : NewIntegrationTestBase
{
    private const string _password = "Only-for-local-tests-42!";
    private readonly TestClock _clock = new();

    protected override void ConfigureIntegrationHost(IntegrationHostBuilder builder)
    {
        builder.RegisterDriverContext<IdentityDriverContext>().WithRealAuthentication()
            .ConfigureServices(services =>
            {
                services.RemoveAll<TimeProvider>();
                services.AddSingleton<TimeProvider>(_clock);
            });
    }

    [TestMethod]
    public async Task ProvisionSignInAndRestart_PreservesIdentityAndSession()
    {
        var id = await CreateAccount("first");
        using var browser = Host.CreateBrowserClient();
        using var signIn = await SignIn(browser, "first", _password);
        signIn.StatusCode.Should().Be(HttpStatusCode.NoContent);
        var sessionCookie = SessionCookie(signIn);
        signIn.Headers.GetValues("Set-Cookie")
            .Single(cookie => cookie.StartsWith("Starlights.Session=", StringComparison.Ordinal))
            .Should().NotContain("expires=");
        var session = await browser.GetFromJsonAsync<SessionResponse>("/api/identity/session", testContext.CancellationToken);
        session!.UserId.Should().Be(id);
        session.Username.Should().Be("first");

        await RestartIntegrationHostAsync();
        using var restoredBrowser = CookieBrowser(sessionCookie);
        var restored = await restoredBrowser.GetFromJsonAsync<SessionResponse>("/api/identity/session", testContext.CancellationToken);
        restored.Should().Be(session);
    }

    [TestMethod]
    public async Task ApiRequests_RequireAuthenticationAndAntiforgeryWithoutRedirects()
    {
        using var browser = Host.CreateBrowserClient();
        using var anonymous = await browser.GetAsync("/api/characters", testContext.CancellationToken);
        anonymous.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
        anonymous.Headers.Location.Should().BeNull();
        await CreateAccount("first");
        using var noToken = await browser.PostAsJsonAsync("/api/identity/sign-in",
            new SignInRequest { Username = "first", Password = _password }, testContext.CancellationToken);
        noToken.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        using var failedLogin = await SignIn(browser, "first", "Incorrect-password");
        failedLogin.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
        using var login = await SignIn(browser, "first", _password);
        login.StatusCode.Should().Be(HttpStatusCode.NoContent);
        using var missingSignOutToken = await browser.PostAsync("/api/identity/sign-out", null, testContext.CancellationToken);
        missingSignOutToken.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        using var mismatchedToken = new HttpRequestMessage(HttpMethod.Post, "/api/identity/sign-out");
        mismatchedToken.Headers.Add("X-CSRF-TOKEN", "invalid");
        using var invalidSignOut = await browser.SendAsync(mismatchedToken, testContext.CancellationToken);
        invalidSignOut.StatusCode.Should().Be(HttpStatusCode.BadRequest);
    }

    [TestMethod]
    public async Task SignOut_RevokesOnlyCurrentSession_EvenIfItsCookieIsReplayed()
    {
        await CreateAccount("first");
        using var first = Host.CreateBrowserClient();
        using var second = Host.CreateBrowserClient();
        using var firstLogin = await SignIn(first, "first", _password);
        using var secondLogin = await SignIn(second, "first", _password);
        var cookie = SessionCookie(firstLogin);
        using var signOut = await Write(first, "/api/identity/sign-out");
        signOut.StatusCode.Should().Be(HttpStatusCode.NoContent);
        using var replay = CookieBrowser(cookie);
        using var rejected = await replay.GetAsync("/api/identity/session", testContext.CancellationToken);
        rejected.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
        using var remaining = await second.GetAsync("/api/identity/session", testContext.CancellationToken);
        remaining.StatusCode.Should().Be(HttpStatusCode.OK);
    }

    [TestMethod]
    public async Task ResetPassword_RevokesAllSessionsOnNextRequest_AndPreservesOwnershipId()
    {
        var id = await CreateAccount("first");
        using var first = Host.CreateBrowserClient();
        using var second = Host.CreateBrowserClient();
        using var firstLogin = await SignIn(first, "first", _password);
        using var secondLogin = await SignIn(second, "first", _password);
        using (var scope = Host.Services.CreateScope())
        {
            await scope.ServiceProvider.GetRequiredService<IAccountAdministration>()
                .ResetPasswordAsync("first", _password + "new", CancellationToken.None);
        }
        using var firstRejected = await first.GetAsync("/api/identity/session", testContext.CancellationToken);
        using var secondRejected = await second.GetAsync("/api/identity/session", testContext.CancellationToken);
        firstRejected.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
        secondRejected.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
        using var browser = Host.CreateBrowserClient();
        using var oldLogin = await SignIn(browser, "first", _password);
        oldLogin.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
        using var newLogin = await SignIn(browser, "first", _password + "new");
        newLogin.StatusCode.Should().Be(HttpStatusCode.NoContent);
        var session = await browser.GetFromJsonAsync<SessionResponse>("/api/identity/session", testContext.CancellationToken);
        session!.UserId.Should().Be(id);
    }

    [TestMethod]
    public async Task DisableAndReenable_DoesNotResurrectOldSession()
    {
        await CreateAccount("first");
        using var browser = Host.CreateBrowserClient();
        using var login = await SignIn(browser, "first", _password);
        var cookie = SessionCookie(login);
        using (var scope = Host.Services.CreateScope())
        {
            var accounts = scope.ServiceProvider.GetRequiredService<IAccountAdministration>();
            await accounts.SetDisabledAsync("first", true, CancellationToken.None);
            using var disabledBrowser = Host.CreateBrowserClient();
            using var rejected = await SignIn(disabledBrowser, "first", _password);
            rejected.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
            await accounts.SetDisabledAsync("first", false, CancellationToken.None);
        }
        using var replay = CookieBrowser(cookie);
        using var oldSession = await replay.GetAsync("/api/identity/session", testContext.CancellationToken);
        oldSession.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
        using var newBrowser = Host.CreateBrowserClient();
        using var newSession = await SignIn(newBrowser, "first", _password);
        newSession.StatusCode.Should().Be(HttpStatusCode.NoContent);
    }

    [TestMethod]
    public async Task Session_ExpiresAfterEightHoursWithoutActivity()
    {
        await CreateAccount("first");
        using var browser = Host.CreateBrowserClient();
        using var login = await SignIn(browser, "first", _password);
        _clock.Advance(TimeSpan.FromHours(8) + TimeSpan.FromSeconds(1));
        using var response = await browser.GetAsync("/api/identity/session", testContext.CancellationToken);
        response.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
    }

    [TestMethod]
    public async Task AccountProvisioning_RejectsDuplicatesAndWeakPasswords()
    {
        await CreateAccount("first");
        using var scope = Host.Services.CreateScope();
        var accounts = scope.ServiceProvider.GetRequiredService<IAccountAdministration>();
        var duplicate = () => accounts.CreateAsync("FIRST", _password, CancellationToken.None);
        await duplicate.Should().ThrowAsync<InvalidOperationException>();
        var weak = () => accounts.CreateAsync("second", "weak", CancellationToken.None);
        await weak.Should().ThrowAsync<InvalidOperationException>();
    }

    [TestMethod]
    public async Task LocalCommands_RejectPasswordArguments()
    {
        // act
        var code = await AccountCommands.RunAsync(Host.Services, ["create", "user", "do-not-accept-passwords-here"], testContext.CancellationToken);

        // assert
        code.Should().Be(1);
    }

    [TestMethod]
    public async Task Registration_IsOffUnlessConfigured()
    {
        // arrange
        using var browser = Host.CreateBrowserClient();

        // act
        using var response = await Write(browser, "/api/identity/register",
            new { username = "player", email = "player@example.test", password = _password });

        // assert
        response.StatusCode.Should().Be(HttpStatusCode.Forbidden);
    }

    [TestMethod]
    public async Task RetainedCharacters_ExcludeOtherOwners_AndHideTheirReadRoutes()
    {
        var firstId = await CreateAccount("first");
        var secondId = await CreateAccount("second");
        var own = await SeedCharacter(firstId, "First private character");
        var other = await SeedCharacter(secondId, "Second private character");
        using var first = Host.CreateBrowserClient();
        using var second = Host.CreateBrowserClient();
        using var firstLogin = await SignIn(first, "first", _password);
        using var secondLogin = await SignIn(second, "second", _password);

        var list = await first.GetFromJsonAsync<JsonElement>("/api/characters", testContext.CancellationToken);
        list.GetProperty("characters").EnumerateArray().Select(character => character.GetProperty("name").GetString())
            .Should().Equal("First private character");
        using var ownDetails = await first.GetAsync($"/api/characters/{own.Id.Value}", testContext.CancellationToken);
        ownDetails.StatusCode.Should().Be(HttpStatusCode.OK);
        using var hiddenDetails = await first.GetAsync($"/api/characters/{other.Id.Value}", testContext.CancellationToken);
        using var missingDetails = await first.GetAsync($"/api/characters/{Guid.NewGuid()}", testContext.CancellationToken);
        hiddenDetails.StatusCode.Should().Be(HttpStatusCode.NotFound);
        missingDetails.StatusCode.Should().Be(HttpStatusCode.NotFound);
        using var preserved = await second.GetAsync($"/api/characters/{other.Id.Value}", testContext.CancellationToken);
        preserved.StatusCode.Should().Be(HttpStatusCode.OK);
    }

    private async Task<Character> SeedCharacter(Guid owner, string name)
    {
        using var scope = Host.Services.CreateScope();
        var accessor = scope.ServiceProvider.GetRequiredService<IHttpContextAccessor>();
        var previous = accessor.HttpContext;
        try
        {
            accessor.HttpContext = new DefaultHttpContext
            {
                User = new ClaimsPrincipal(new ClaimsIdentity([new Claim(ClaimTypes.NameIdentifier, owner.ToString())], "TestSeed"))
            };
            var character = scope.ServiceProvider.GetRequiredService<ICharacterCreationService>().Create(name);
            await using var context = await scope.ServiceProvider.GetRequiredService<IDbContextFactory<CharactersContext>>().CreateDbContextAsync(testContext.CancellationToken);
            context.Add(character);
            await context.SaveChangesAsync(testContext.CancellationToken);
            return character;
        }
        finally
        {
            accessor.HttpContext = previous;
        }
    }

    private async Task<Guid> CreateAccount(string username)
    {
        return await Host.GetDriver<IdentityDriver>().CreateAccount(username, _password);
    }

    private async Task<HttpResponseMessage> SignIn(HttpClient browser, string username, string password)
    {
        return await Write(browser, "/api/identity/sign-in", new SignInRequest { Username = username, Password = password });
    }

    private async Task<HttpResponseMessage> Write(HttpClient browser, string path, object? credentials = null, HttpMethod? method = null)
    {
        var tokens = await browser.GetFromJsonAsync<AntiforgeryResponse>("/api/identity/antiforgery", testContext.CancellationToken)
            ?? throw new InvalidOperationException("The antiforgery response is missing.");
        using var request = new HttpRequestMessage(method ?? HttpMethod.Post, path);
        request.Headers.Add(tokens.HeaderName, tokens.RequestToken);
        if (credentials is not null)
        {
            request.Content = JsonContent.Create(credentials);
        }
        return await browser.SendAsync(request, testContext.CancellationToken);
    }

    private static string SessionCookie(HttpResponseMessage response)
    {
        return response.Headers.GetValues("Set-Cookie")
                .Single(cookie => cookie.StartsWith("Starlights.Session=", StringComparison.Ordinal))
                .Split(';')[0];
    }

    private HttpClient CookieBrowser(string cookie)
    {
        var browser = Host.CreateBrowserClient(handleCookies: false);
        browser.DefaultRequestHeaders.Add("Cookie", cookie);
        return browser;
    }
}
