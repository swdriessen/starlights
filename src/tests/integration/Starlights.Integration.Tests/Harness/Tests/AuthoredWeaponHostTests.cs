using System.Net;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using AwesomeAssertions;
using Microsoft.Extensions.DependencyInjection;
using Starlights.Integration.Extensions;
using Starlights.Modules.Identity.Accounts;
using Starlights.Modules.Identity.Features.Antiforgery;

namespace Starlights.Integration.Harness.Tests;

/// <summary>Exercises the candidate through an owned, isolated application host.</summary>
[TestClass]
public sealed class AuthoredWeaponHostTests : NewIntegrationTestBase
{
    protected override void ConfigureIntegrationHost(IntegrationHostBuilder builder)
    {
        builder.WithDriverAssemblies(typeof(AuthoredWeaponHostTests).Assembly)
            .WithAuthoredWeaponCandidate();
    }

    [TestMethod]
    public async Task WieldCommandUsesOwnerRevisionCanonicalReplayAndReadback()
    {
        using var client = Host.CreateClient();
        const string rootId = "srd521:character:authored-fighter";
        const string fighter = rootId + "/class/srd521:class:fighter";
        var content = new { packId = "srd-5.2.1-fighter-authored", packVersion = "1.8.0", characterElementId = rootId };
        using var created = await client.PostAsJsonAsync("/api/characters", new
        {
            name = "Weapon test", rulesetId = "DND5E5", content.packId, content.packVersion, content.characterElementId
        }, TestContext.CancellationToken);
        created.StatusCode.Should().Be(HttpStatusCode.Created, await created.Content.ReadAsStringAsync(TestContext.CancellationToken));
        using var createdJson = JsonDocument.Parse(await created.Content.ReadAsStringAsync(TestContext.CancellationToken));
        var root = $"/api/characters/{createdJson.RootElement.GetProperty("id").GetGuid()}";
        async Task Post(string suffix, object body)
        {
            using var response = await client.PostAsJsonAsync($"{root}/{suffix}", body, TestContext.CancellationToken);
            response.StatusCode.Should().Be(HttpStatusCode.OK, await response.Content.ReadAsStringAsync(TestContext.CancellationToken));
        }
        await Post("ability-generation", new
        {
            expectedRevision = 0, operationId = Guid.NewGuid(), method = "physical-dice", confirmReplacement = true
        });
        await Post("ability-scores", new
        {
            expectedRevision = 1, operationId = Guid.NewGuid(),
            inputs = new { strength = 15, dexterity = 13, constitution = 15, intelligence = 12, wisdom = 10, charisma = 8 }
        });
        await Post("choices", new
        {
            expectedRevision = 2, operationId = Guid.NewGuid(), selectionId = rootId + "/class",
            answers = new[] { "srd521:class:fighter" }
        });
        await Post("choices", new
        {
            expectedRevision = 3, operationId = Guid.NewGuid(), selectionId = fighter + "/fighting-style",
            answers = new[] { "srd521:fighting-style:archery" }
        });
        await Post("choices", new
        {
            expectedRevision = 4, operationId = Guid.NewGuid(), selectionId = fighter + "/equipment",
            answers = new[] { "srd521:fighter-package:b" }
        });
        await Post("equipment-claims", new { expectedRevision = 5, operationId = Guid.NewGuid(), selectionId = fighter + "/equipment" });
        using var build = JsonDocument.Parse(await client.GetStringAsync($"{root}/build", TestContext.CancellationToken));
        var bow = build.RootElement.GetProperty("ownedItems").EnumerateArray()
            .Single(item => item.GetProperty("name").GetString() == "Longbow").GetProperty("id").GetString()!;
        var operation = Guid.NewGuid();
        var request = new
        {
            operationId = operation, expectedRevision = 6, expectedContent = content,
            allocations = new[] { new { ownedItemId = bow, useId = "ranged", handIds = new[] { "right-hand", "left-hand" } } }
        };
        using var first = await client.PostAsJsonAsync($"{root}/authored-wield", request, TestContext.CancellationToken);
        first.StatusCode.Should().Be(HttpStatusCode.OK, await first.Content.ReadAsStringAsync(TestContext.CancellationToken));
        using var accepted = JsonDocument.Parse(await first.Content.ReadAsStringAsync(TestContext.CancellationToken));
        accepted.RootElement.GetProperty("acceptedRevision").GetInt64().Should().Be(7);
        var attack = accepted.RootElement.GetProperty("build").GetProperty("attacks")[0];
        attack.GetProperty("toHit").GetInt32().Should().Be(5);
        attack.GetProperty("damage").GetString().Should().Be("1d8+1 piercing");
        using var replay = await client.PostAsJsonAsync($"{root}/authored-wield", new
        {
            operationId = operation, expectedRevision = 6, expectedContent = content,
            allocations = new[] { new { ownedItemId = bow, useId = "ranged", handIds = new[] { "left-hand", "right-hand" } } }
        }, TestContext.CancellationToken);
        replay.StatusCode.Should().Be(HttpStatusCode.OK);
        using var collision = await client.PostAsJsonAsync($"{root}/authored-wield", new
        {
            operationId = operation, expectedRevision = 6, expectedContent = content, allocations = Array.Empty<object>()
        }, TestContext.CancellationToken);
        collision.StatusCode.Should().Be(HttpStatusCode.Conflict);
        using var stale = await client.PostAsJsonAsync($"{root}/authored-wield", new
        {
            operationId = Guid.NewGuid(), expectedRevision = 6, expectedContent = content, allocations = Array.Empty<object>()
        }, TestContext.CancellationToken);
        stale.StatusCode.Should().Be(HttpStatusCode.Conflict);
        using var malformed = await client.PostAsync($"{root}/authored-wield",
            new StringContent("""{"operationId":"00000000-0000-0000-0000-000000000001","expectedRevision":7,"expectedRevision":7,"expectedContent":{},"allocations":[]}""",
                Encoding.UTF8, "application/json"), TestContext.CancellationToken);
        malformed.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        using var read = JsonDocument.Parse(await client.GetStringAsync($"{root}/authored-wield", TestContext.CancellationToken));
        read.RootElement.GetProperty("revision").GetInt64().Should().Be(7);
        read.RootElement.GetProperty("allocations")[0].GetProperty("valid").GetBoolean().Should().BeTrue();
    }
}
