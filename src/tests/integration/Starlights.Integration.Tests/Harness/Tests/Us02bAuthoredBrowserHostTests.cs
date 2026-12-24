using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using AwesomeAssertions;
using Microsoft.Extensions.DependencyInjection;
using Starlights.Integration.Extensions;
using Starlights.Modules.Identity.Accounts;
using Starlights.Modules.Identity.Features.Antiforgery;

namespace Starlights.Integration.Harness.Tests;

[TestClass]
public sealed class Us02bAuthoredBrowserHostTests : BrowserIntegrationTestBase
{
    protected override void ConfigureIntegrationHost(IntegrationHostBuilder builder)
    {
        builder.WithDriverAssemblies(typeof(Us02bAuthoredBrowserHostTests).Assembly)
            .WithAuthoredProgressionTestPack();
    }

    [TestMethod]
    public async Task DiscoveryAndAuthoredRoutes_HideForeignCharactersAndRequireAuthentication()
    {
        const string password = "Test-fixture-password-42!";
        using (var scope = Host.Services.CreateScope())
        {
            var accounts = scope.ServiceProvider.GetRequiredService<IAccountAdministration>();
            await accounts.CreateAsync("us02b-owner", password, TestContext.CancellationToken);
            await accounts.CreateAsync("us02b-foreign", password, TestContext.CancellationToken);
        }
        using var owner = KestrelHost.CreateBrowserClient();
        using var foreign = KestrelHost.CreateBrowserClient();
        using var anonymous = KestrelHost.CreateBrowserClient();
        async Task<HttpResponseMessage> Post(HttpClient client, string path, object payload)
        {
            var token = await client.GetFromJsonAsync<AntiforgeryResponse>("/api/identity/antiforgery",
                TestContext.CancellationToken) ?? throw new InvalidOperationException("Missing antiforgery token.");
            using var request = new HttpRequestMessage(HttpMethod.Post, path) { Content = JsonContent.Create(payload) };
            request.Headers.Add(token.HeaderName, token.RequestToken);
            return await client.SendAsync(request, TestContext.CancellationToken);
        }
        using (var login = await Post(owner, "/api/identity/sign-in", new { username = "us02b-owner", password }))
        {
            login.StatusCode.Should().Be(HttpStatusCode.NoContent);
        }
        using (var login = await Post(foreign, "/api/identity/sign-in", new { username = "us02b-foreign", password }))
        {
            login.StatusCode.Should().Be(HttpStatusCode.NoContent);
        }
        using var create = await Post(owner, "/api/characters", new
        {
            name = "Owner-only authored build", rulesetId = "DND5E5",
            packId = AuthoredTestPackExtensions.Content.PackId,
            packVersion = AuthoredTestPackExtensions.Content.PackVersion,
            characterElementId = AuthoredTestPackExtensions.Content.CharacterElementId
        });
        create.StatusCode.Should().Be(HttpStatusCode.Created, await create.Content.ReadAsStringAsync(TestContext.CancellationToken));
        using var created = JsonDocument.Parse(await create.Content.ReadAsStringAsync(TestContext.CancellationToken));
        var id = created.RootElement.GetProperty("id").GetGuid();
        foreach (var suffix in new[] { "build/capabilities", "authored-advancement/build",
            $"authored-advancement/options?entryId={Guid.NewGuid()}&targetLevel=2&expectedRevision=0" })
        {
            using var noSession = await anonymous.GetAsync($"/api/characters/{id}/{suffix}", TestContext.CancellationToken);
            noSession.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
            using var otherOwner = await foreign.GetAsync($"/api/characters/{id}/{suffix}", TestContext.CancellationToken);
            otherOwner.StatusCode.Should().Be(HttpStatusCode.NotFound);
        }
        var intent = new { operationId = Guid.NewGuid(), expectedRevision = 0,
            expectedContent = AuthoredTestPackExtensions.Content, entryId = Guid.NewGuid(), targetLevel = 2,
            newGains = new[] { new { attainedLevel = 2, method = "application-roll", rawInput = (int?)null } } };
        using (var hidden = await Post(foreign, $"/api/characters/{id}/authored-advancement/gains/preview", intent))
        {
            hidden.StatusCode.Should().Be(HttpStatusCode.NotFound);
        }
        using (var noSession = await Post(anonymous, $"/api/characters/{id}/authored-advancement/gains/preview", intent))
        {
            noSession.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
        }
        using var discovery = await owner.GetAsync($"/api/characters/{id}/build/capabilities", TestContext.CancellationToken);
        discovery.StatusCode.Should().Be(HttpStatusCode.OK);
        discovery.Headers.CacheControl!.NoStore.Should().BeTrue();
    }
}
