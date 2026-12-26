using System.Net;
using System.Text.Json;
using AwesomeAssertions;
using Starlights.Integration.Extensions;

namespace Starlights.Integration.Harness.Tests;

[TestClass]
public sealed class DndPlatformOpenApiTests : NewIntegrationTestBase
{
    protected override void ConfigureIntegrationHost(IntegrationHostBuilder builder)
    {
        builder.WithDriverAssemblies(typeof(DndPlatformOpenApiTests).Assembly);
    }

    [TestMethod]
    public async Task LegacyAbilityScoreRoutes_AreAbsentWhileBuildEditRemains()
    {
        // arrange
        using var client = Host.CreateClient();

        // act
        using var response = await client.GetAsync("/openapi/v1.json", TestContext.CancellationToken);

        // assert
        response.StatusCode.Should().Be(HttpStatusCode.OK);
        using var document = JsonDocument.Parse(await response.Content.ReadAsStringAsync(TestContext.CancellationToken));
        var paths = document.RootElement.GetProperty("paths");
        var abilityScores = paths.GetProperty("/api/characters/{characterId}/ability-scores");
        abilityScores.TryGetProperty("get", out _).Should().BeFalse();
        abilityScores.TryGetProperty("post", out _).Should().BeTrue();
        paths.TryGetProperty("/api/characters/{characterId}/ability-scores/{abilityScoreId}/base", out _)
            .Should().BeFalse();
        paths.TryGetProperty("/api/characters/{characterId}/ability-scores/{abilityScoreId}/additional", out _)
            .Should().BeFalse();
    }

    [TestMethod]
    public async Task SelectedComponent_ExposesDndRoutesAndPreservesOpenApiContracts()
    {
        // arrange
        using var client = Host.CreateClient();

        // act
        using var response = await client.GetAsync("/openapi/v1.json", TestContext.CancellationToken);

        // assert
        response.StatusCode.Should().Be(HttpStatusCode.OK);
        using var document = JsonDocument.Parse(await response.Content.ReadAsStringAsync(TestContext.CancellationToken));
        var paths = document.RootElement.GetProperty("paths");
        var operations = paths.EnumerateObject()
            .Where(path => path.Name.StartsWith("/api/characters/{characterId}/authored-advancement",
                StringComparison.Ordinal))
            .SelectMany(path => path.Value.EnumerateObject())
            .Select(operation => operation.Value.GetProperty("operationId").GetString()).ToArray();
        operations.Should().HaveCount(8).And.OnlyHaveUniqueItems();
        paths.GetProperty("/api/characters/{characterId}/numeric-feat-decisions")
            .EnumerateObject().Select(operation => operation.Name).Should().BeEquivalentTo("get", "post");
        paths.GetProperty("/api/characters/{characterId}/authored-wield")
            .EnumerateObject().Select(operation => operation.Name).Should().BeEquivalentTo("get", "post");
        paths.TryGetProperty("/api/characters/{characterId}/build", out _).Should().BeTrue();

        var query = paths.GetProperty("/api/characters/{characterId}/authored-advancement/options")
            .GetProperty("get").GetProperty("parameters").EnumerateArray()
            .Where(parameter => parameter.GetProperty("in").GetString() == "query").ToArray();
        query.Should().HaveCount(3).And.OnlyContain(parameter => parameter.GetProperty("required").GetBoolean());
        var target = query.Single(parameter => parameter.GetProperty("name").GetString() == "targetLevel")
            .GetProperty("schema");
        target.GetProperty("type").GetString().Should().Be("integer");
        target.GetProperty("minimum").GetInt32().Should().Be(1);
        target.GetProperty("maximum").GetInt32().Should().Be(20);

        var schemas = document.RootElement.GetProperty("components").GetProperty("schemas");
        var lifecycle = schemas.GetProperty("AuthoredPreviewLifecycleRequest");
        lifecycle.GetProperty("additionalProperties").GetBoolean().Should().BeFalse();
        var content = lifecycle.GetProperty("properties").GetProperty("expectedContent");
        content.GetProperty("additionalProperties").GetBoolean().Should().BeFalse();
        content.GetProperty("allOf")[0].GetProperty("$ref").GetString()
            .Should().Be("#/components/schemas/CharacterContentBinding");
        content.GetProperty("required").EnumerateArray().Select(value => value.GetString())
            .Should().BeEquivalentTo("packId", "packVersion", "characterElementId");
        schemas.GetProperty("CharacterContentBinding").GetProperty("properties").EnumerateObject()
            .Select(property => property.Name).Should().BeEquivalentTo("packId", "packVersion", "characterElementId");
    }
}
