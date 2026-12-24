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
public sealed class AuthoredWeaponBrowserHostTests : BrowserIntegrationTestBase
{
    protected override void ConfigureIntegrationHost(IntegrationHostBuilder builder)
    {
        builder.WithDriverAssemblies(typeof(AuthoredWeaponBrowserHostTests).Assembly)
            .WithAuthoredWeaponCandidate();
    }

    [TestMethod]
    public async Task WieldRoutesHideForeignCharactersAndRequireAuthentication()
    {
        const string password = "Test-fixture-password-42!";
        using (var scope = Host.Services.CreateScope())
        {
            var accounts = scope.ServiceProvider.GetRequiredService<IAccountAdministration>();
            await accounts.CreateAsync("weapon-owner", password, TestContext.CancellationToken);
            await accounts.CreateAsync("weapon-foreign", password, TestContext.CancellationToken);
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
        using (var login = await Post(owner, "/api/identity/sign-in", new { username = "weapon-owner", password }))
        {
            login.StatusCode.Should().Be(HttpStatusCode.NoContent);
        }
        using (var login = await Post(foreign, "/api/identity/sign-in", new { username = "weapon-foreign", password }))
        {
            login.StatusCode.Should().Be(HttpStatusCode.NoContent);
        }
        var binding = new
        {
            packId = "srd-5.2.1-fighter-authored", packVersion = "1.8.0",
            characterElementId = "srd521:character:authored-fighter"
        };
        using var creation = await Post(owner, "/api/characters", new
        {
            name = "Owner-only weapon", rulesetId = "DND5E5",
            binding.packId, binding.packVersion, binding.characterElementId
        });
        creation.StatusCode.Should().Be(HttpStatusCode.Created, await creation.Content.ReadAsStringAsync(TestContext.CancellationToken));
        using var created = JsonDocument.Parse(await creation.Content.ReadAsStringAsync(TestContext.CancellationToken));
        var route = $"/api/characters/{created.RootElement.GetProperty("id").GetGuid()}/authored-wield";
        using var hiddenRead = await foreign.GetAsync(route, TestContext.CancellationToken);
        hiddenRead.StatusCode.Should().Be(HttpStatusCode.NotFound);
        using var anonymousRead = await anonymous.GetAsync(route, TestContext.CancellationToken);
        anonymousRead.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
        var intent = new { operationId = Guid.NewGuid(), expectedRevision = 0, expectedContent = binding,
            allocations = Array.Empty<object>() };
        using var hiddenEdit = await Post(foreign, route, intent);
        hiddenEdit.StatusCode.Should().Be(HttpStatusCode.NotFound);
        using var anonymousEdit = await Post(anonymous, route, intent);
        anonymousEdit.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
        using var ownerRead = await owner.GetAsync(route, TestContext.CancellationToken);
        ownerRead.StatusCode.Should().Be(HttpStatusCode.OK);
        ownerRead.Headers.CacheControl!.NoStore.Should().BeTrue();
    }
}
