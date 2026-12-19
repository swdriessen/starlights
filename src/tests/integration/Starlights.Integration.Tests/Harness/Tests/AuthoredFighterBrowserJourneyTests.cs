using System.Collections.Concurrent;
using System.Diagnostics;
using System.Security.Cryptography;
using System.Text.Json;
using AwesomeAssertions;
using Microsoft.Extensions.DependencyInjection;
using Starlights.Integration.Extensions;
using Starlights.Integration.Harness.Tests.Browser;
using Starlights.Modules.Identity.Accounts;
using Starlights.Modules.Characters.Domain;

namespace Starlights.Integration.Harness.Tests;

[TestClass]
public sealed class AuthoredFighterBrowserJourneyTests : NewIntegrationTestBase
{
    protected override void ConfigureIntegrationHost(IntegrationHostBuilder builder)
    {
        builder.WithDriverAssemblies(typeof(AuthoredFighterBrowserJourneyTests).Assembly)
            .WithBrowserEnvironment();
    }

    protected override Task ConfigureIntegrationStorageAsync(IntegrationHostBuilder builder)
    {
        return Task.CompletedTask;
    }

    protected override Task<IntegrationHost> BuildIntegrationHostAsync(IntegrationHostBuilder builder)
    {
        return builder.BuildAsync(TestContext.CancellationToken);
    }

    [TestMethod]
    [TestCategory("BrowserContracts")]
    public async Task BundledFighter_ProgressesAndReopensInBrowser()
    {
        // arrange
        if (System.Environment.GetEnvironmentVariable("STARLIGHTS_RUN_BROWSER_CONTRACTS") != "1")
        {
            Assert.Inconclusive("Opt in with existing browser tooling.");
        }
        var core = System.Environment.GetEnvironmentVariable("STARLIGHTS_PLAYWRIGHT_CORE")
            ?? throw new InvalidOperationException("Set STARLIGHTS_PLAYWRIGHT_CORE.");
        var chromium = System.Environment.GetEnvironmentVariable("STARLIGHTS_CHROMIUM")
            ?? throw new InvalidOperationException("Set STARLIGHTS_CHROMIUM.");
        var timings = new ConcurrentQueue<string>();
        var traces = new ConcurrentDictionary<ActivitySpanId, ConcurrentQueue<(string Name, double Ms)>>();
        using var listener = new ActivityListener
        {
            ShouldListenTo = source => source.Name == CharactersInstrumentation.ActivitySourceName,
            Sample = (ref ActivityCreationOptions<ActivityContext> _) => ActivitySamplingResult.AllData,
            SampleUsingParentId = (ref ActivityCreationOptions<string> _) => ActivitySamplingResult.AllData,
            ActivityStarted = activity =>
            {
                if (activity.OperationName == "Character.CapabilityEdit")
                {
                    traces.TryAdd(activity.SpanId, new());
                }
            },
            ActivityStopped = activity =>
            {
                if (activity.OperationName == "Character.CapabilityEdit")
                {
                    if (traces.TryRemove(activity.SpanId, out var completed)
                        && Equals(activity.GetTagItem("character.edit.kind"), "AuthoredWeaponRequest"))
                    {
                        var groups = completed.GroupBy(span => span.Name)
                            .Select(group => $"{group.Key}: {group.Count()} calls, {group.Sum(item => item.Ms):F0} ms summed")
                            .Order(StringComparer.Ordinal);
                        timings.Enqueue($"Weapon capability edit {activity.Duration.TotalMilliseconds:F0} ms; {string.Join("; ", groups)}");
                    }
                    return;
                }
                for (var parent = activity.Parent; parent is not null; parent = parent.Parent)
                {
                    if (parent.OperationName == "Character.CapabilityEdit"
                        && traces.TryGetValue(parent.SpanId, out var spans))
                    {
                        spans.Enqueue((activity.OperationName, activity.Duration.TotalMilliseconds));
                        break;
                    }
                }
            }
        };
        if (System.Environment.GetEnvironmentVariable("STARLIGHTS_TEST_WEAPON_TIMING") == "1")
        {
            ActivitySource.AddActivityListener(listener);
        }
        var host = Host;
        var username = "authored-fighter-" + Guid.NewGuid().ToString("N");
        var password = Convert.ToHexString(RandomNumberGenerator.GetBytes(24)) + "-aA1!";
        var otherUsername = "authored-other-" + Guid.NewGuid().ToString("N");
        var otherPassword = Convert.ToHexString(RandomNumberGenerator.GetBytes(24)) + "-aA1!";
        using (var scope = host.Services.CreateScope())
        {
            await scope.ServiceProvider.GetRequiredService<IAccountAdministration>()
                .CreateAsync(username, password, TestContext.CancellationToken);
            await scope.ServiceProvider.GetRequiredService<IAccountAdministration>()
                .CreateAsync(otherUsername, otherPassword, TestContext.CancellationToken);
        }
        var root = new DirectoryInfo(AppContext.BaseDirectory);
        while (root is not null && !File.Exists(Path.Combine(root.FullName, "Starlights.slnx")))
        {
            root = root.Parent;
        }
        // act
        using (var client = host.CreateBrowserClient())
        using (var document = JsonDocument.Parse(await client.GetStringAsync(
            "/openapi/v1.json", TestContext.CancellationToken)))
        {
            var paths = document.RootElement.GetProperty("paths");
            var schemas = document.RootElement.GetProperty("components").GetProperty("schemas");
            schemas.TryGetProperty("AuthoredPreviewLifecycleRequest", out var lifecycleRequest).Should().BeTrue();
            schemas.TryGetProperty("FighterPreviewLifecycleRequest", out _).Should().BeFalse();
            lifecycleRequest.GetProperty("properties").EnumerateObject().Select(property => property.Name)
                .Should().Equal("expectedRevision", "expectedContent");
            lifecycleRequest.GetProperty("required").EnumerateArray().Select(property => property.GetString())
                .Should().BeEquivalentTo("expectedRevision", "expectedContent");
            var revisionSchema = lifecycleRequest.GetProperty("properties").GetProperty("expectedRevision");
            if (revisionSchema.TryGetProperty("$ref", out var revisionReference))
            {
                var revisionComponent = revisionReference.GetString()!.Split('/').Last();
                schemas.TryGetProperty(revisionComponent, out revisionSchema).Should().BeTrue();
            }
            var revisionType = revisionSchema.GetProperty("type");
            if (revisionType.ValueKind == JsonValueKind.Array)
            {
                var types = revisionType.EnumerateArray().Select(type => type.GetString()).ToArray();
                types.Should().Contain("integer").And.NotContain("string");
            }
            else
            {
                revisionType.GetString().Should().Be("integer");
            }
            revisionSchema.GetProperty("format").GetString().Should().Be("int64");
            var expectedContent = lifecycleRequest.GetProperty("properties").GetProperty("expectedContent");
            expectedContent.GetProperty("properties").EnumerateObject().Select(property => property.Name)
                .Should().BeEquivalentTo("packId", "packVersion", "characterElementId");
            var contentBindingReference = expectedContent.GetProperty("allOf").EnumerateArray()
                .Single().GetProperty("$ref").GetString();
            contentBindingReference.Should().Be("#/components/schemas/CharacterContentBinding");
            foreach (var lifecyclePath in new[] { "confirm", "cancel" })
            {
                var lifecycleReference = paths.GetProperty(
                        $"/api/characters/{{characterId}}/authored-advancement/operations/{{operationId}}/{lifecyclePath}")
                    .GetProperty("post").GetProperty("requestBody").GetProperty("content")
                    .GetProperty("application/json").GetProperty("schema").GetProperty("$ref").GetString();
                lifecycleReference.Should().Be("#/components/schemas/AuthoredPreviewLifecycleRequest");
            }
            paths.TryGetProperty("/api/characters/{characterId}/advancement/build", out _).Should().BeFalse();
            paths.TryGetProperty("/api/characters/{characterId}/advancement/wield", out _).Should().BeFalse();
            paths.TryGetProperty("/api/characters/{characterId}/build", out _).Should().BeTrue();
            var authoredOperations = paths.EnumerateObject()
                .Where(path => path.Name.StartsWith("/api/characters/{characterId}/authored-advancement", StringComparison.Ordinal))
                .SelectMany(path => path.Value.EnumerateObject())
                .Select(operation => operation.Value.GetProperty("operationId").GetString()).ToArray();
            authoredOperations.Should().HaveCount(8).And.OnlyHaveUniqueItems();
            var options = paths.GetProperty("/api/characters/{characterId}/authored-advancement/options")
                .GetProperty("get").GetProperty("parameters");
            var query = options.EnumerateArray()
                .Where(parameter => parameter.GetProperty("in").GetString() == "query").ToArray();
            query.Should().HaveCount(3).And.OnlyContain(parameter => parameter.GetProperty("required").GetBoolean());
            var target = query.Single(parameter => parameter.GetProperty("name").GetString() == "targetLevel")
                .GetProperty("schema");
            target.GetProperty("minimum").GetInt32().Should().Be(1);
            target.GetProperty("maximum").GetInt32().Should().Be(20);
            paths.TryGetProperty("/api/characters/{characterId}/numeric-feat-decisions", out _).Should().BeTrue();
        }
        if (System.Environment.GetEnvironmentVariable("STARLIGHTS_GENERATE_API") == "1")
        {
            var generator = System.Environment.GetEnvironmentVariable("STARLIGHTS_OPENAPI_TYPESCRIPT")
                ?? throw new InvalidOperationException("Set STARLIGHTS_OPENAPI_TYPESCRIPT.");
            await OwnedNodeProcess.RunAsync(Path.Combine(root!.FullName, "src", "frontend", "packages", "api-client"),
                ["scripts/generate.mjs", new Uri(host.BrowserEnvironment!.BaseAddress, "/openapi/v1.json").AbsoluteUri],
                new Dictionary<string, string> { ["STARLIGHTS_OPENAPI_TYPESCRIPT"] = generator },
                TestContext.CancellationToken, TimeSpan.FromMinutes(2));
        }
        var output = await OwnedNodeProcess.RunAsync(Path.Combine(root!.FullName, "src", "frontend"),
            ["apps/builder-app/authored-fighter-browser-journey.mjs"],
            new Dictionary<string, string>
            {
                ["STARLIGHTS_SCHEMA_TEST_URL"] = host.BrowserEnvironment!.BaseAddress.AbsoluteUri,
                ["STARLIGHTS_SCHEMA_TEST_USERNAME"] = username,
                ["STARLIGHTS_SCHEMA_TEST_PASSWORD"] = password,
                ["STARLIGHTS_OTHER_USERNAME"] = otherUsername,
                ["STARLIGHTS_OTHER_PASSWORD"] = otherPassword,
                ["STARLIGHTS_PLAYWRIGHT_CORE"] = core,
                ["STARLIGHTS_CHROMIUM"] = chromium
            }, TestContext.CancellationToken, TimeSpan.FromMinutes(25));

        // assert
        TestContext.WriteLine(output);
        foreach (var timing in timings)
        {
            TestContext.WriteLine(timing);
        }
        output.Should().Contain("Authored Fighter browser journey passed");
    }
}
