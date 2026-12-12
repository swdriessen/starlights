using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using AwesomeAssertions;
using Starlights.Integration.Extensions;

namespace Starlights.Integration.Harness.Tests;

[TestClass]
public sealed class AuthoredFighterJourneyTests
{
    public TestContext TestContext { get; set; } = null!;

    [TestMethod]
    public async Task BundledFighter_OffersChampionAtLevelThreeAndRetainsItAcrossReopen()
    {
        // arrange
        await using var environment = new IntegrationTestEnvironment();
        var builder = new IntegrationHostBuilder().WithDriverAssemblies(typeof(AuthoredFighterJourneyTests).Assembly)
            .WithTestContext(TestContext).WithTestEnvironment(environment);
        await builder.WithIsolatedApplicationStorageAsync(environment.DataDirectory, TestContext.CancellationToken);
        await using var host = builder.Build();
        using var client = host.CreateClient();
        var content = new { packId = "srd-5.2.1-fighter-authored", packVersion = "1.9.0", characterElementId = "srd521:character:authored-fighter" };
        using var created = await client.PostAsJsonAsync("/api/characters", new
        {
            name = "Authored Fighter", rulesetId = "DND5E5", content.packId, content.packVersion, content.characterElementId
        }, TestContext.CancellationToken);
        created.StatusCode.Should().Be(HttpStatusCode.Created, await created.Content.ReadAsStringAsync(TestContext.CancellationToken));
        using var createdJson = JsonDocument.Parse(await created.Content.ReadAsStringAsync(TestContext.CancellationToken));
        var root = $"/api/characters/{createdJson.RootElement.GetProperty("id").GetGuid()}";
        async Task Post(string path, object payload)
        {
            using var response = await client.PostAsJsonAsync($"{root}/{path}", payload, TestContext.CancellationToken);
            response.StatusCode.Should().Be(HttpStatusCode.OK, await response.Content.ReadAsStringAsync(TestContext.CancellationToken));
        }
        async Task<JsonDocument> Read(string path)
        {
            using var response = await client.GetAsync($"{root}/{path}", TestContext.CancellationToken);
            response.StatusCode.Should().Be(HttpStatusCode.OK, await response.Content.ReadAsStringAsync(TestContext.CancellationToken));
            return JsonDocument.Parse(await response.Content.ReadAsStringAsync(TestContext.CancellationToken));
        }
        async Task Choose(string suffix, params string[] answers)
        {
            using var build = await Read("build");
            var selection = build.RootElement.GetProperty("selections").EnumerateArray()
                .Single(item => item.GetProperty("id").GetString()!.EndsWith(suffix, StringComparison.Ordinal));
            await Post("choices", new
            {
                expectedRevision = build.RootElement.GetProperty("revision").GetInt64(),
                operationId = Guid.NewGuid(),
                selectionId = selection.GetProperty("id").GetString(),
                answers
            });
        }
        const string classSelection = "srd521:character:authored-fighter/class";
        const string skillSelection = classSelection + "/srd521:class:fighter/skills";
        const string subclassSelection = classSelection + "/srd521:class:fighter/subclass";

        // act - choose Fighter and establish its ability input
        await Post("ability-generation", new { expectedRevision = 0, operationId = Guid.NewGuid(), method = "physical-dice", confirmReplacement = true });
        await Post("ability-scores", new { expectedRevision = 1, operationId = Guid.NewGuid(), inputs = new { strength = 13, dexterity = 13, constitution = 14, intelligence = 12, wisdom = 10, charisma = 8 } });
        await Post("choices", new { expectedRevision = 2, operationId = Guid.NewGuid(), selectionId = classSelection, answers = new[] { "srd521:class:fighter" } });
        Guid entry;
        using (var advancement = await Read("authored-advancement/build"))
        {
            advancement.RootElement.GetProperty("hitPoints").GetInt32().Should().Be(12);
            entry = advancement.RootElement.GetProperty("entries")[0].GetProperty("entryId").GetGuid();
        }
        using (var before = await Read("build"))
        {
            before.RootElement.GetProperty("selections").EnumerateArray().Any(item => item.GetProperty("id").GetString() == subclassSelection).Should().BeFalse();
            var skills = before.RootElement.GetProperty("selections").EnumerateArray().Single(item => item.GetProperty("id").GetString() == skillSelection);
            skills.GetProperty("answers").GetArrayLength().Should().Be(0);
            skills.GetProperty("count").GetInt32().Should().Be(2);
            skills.GetProperty("options").GetArrayLength().Should().Be(9);
            before.RootElement.GetProperty("sheet").GetProperty("statistics").EnumerateArray()
                .Single(item => item.GetProperty("id").GetString() == "athletics-proficiency-contribution")
                .GetProperty("value").GetInt32().Should().Be(0);
            var sheet = before.RootElement.GetProperty("sheet").GetProperty("entries").EnumerateArray().Select(item => item.GetProperty("name").GetString()).ToArray();
            sheet.Should().Contain("Second Wind").And.NotContain("Action Surge");
        }
        using (var invalid = await client.PostAsJsonAsync($"{root}/choices", new
        {
            expectedRevision = 3, operationId = Guid.NewGuid(), selectionId = skillSelection,
            answers = new[] { "srd521:skill:athletics", "srd521:skill:perception", "srd521:skill:history" }
        }, TestContext.CancellationToken))
        {
            ((int)invalid.StatusCode).Should().BeInRange(400, 499);
        }
        using (var invalid = await client.PostAsJsonAsync($"{root}/choices", new
        {
            expectedRevision = 3, operationId = Guid.NewGuid(), selectionId = skillSelection,
            answers = new[] { "srd521:subclass:champion" }
        }, TestContext.CancellationToken))
        {
            ((int)invalid.StatusCode).Should().BeInRange(400, 499);
        }
        await Post("choices", new { expectedRevision = 3, operationId = Guid.NewGuid(), selectionId = skillSelection, answers = new[] { "srd521:skill:insight", "srd521:skill:survival" } });
        await Choose("/background", "srd521:background:soldier");
        await Choose("/size", "srd521:size:medium");
        await Choose("/ability-increases", "srd521:soldier-increases:str-con");
        await Choose("/skillful", "srd521:skill:perception");
        await Choose("/gaming-set", "srd521:gaming-set:dice");
        await Choose("/versatile", "srd521:origin-feat:alert");
        await Choose("/languages", "srd521:language:dwarvish", "srd521:language:elvish");

        // act - attain level three and choose Champion
        using var currentBuild = await Read("build");
        await Post("authored-advancement/gains", new
        {
            operationId = Guid.NewGuid(), expectedRevision = currentBuild.RootElement.GetProperty("revision").GetInt64(), expectedContent = content, entryId = entry, targetLevel = 3,
            newGains = new[] { new { attainedLevel = 2, method = "fixed", rawInput = 6 }, new { attainedLevel = 3, method = "fixed", rawInput = 6 } }
        });
        using (var atThree = await Read("build"))
        {
            atThree.RootElement.GetProperty("selections").EnumerateArray().Any(item => item.GetProperty("id").GetString() == subclassSelection).Should().BeTrue();
        }
        await Choose(subclassSelection, "srd521:subclass:champion");

        // assert - fresh reads use the exact saved binding and applied features
        using (var reopened = await Read("build"))
        {
            reopened.RootElement.GetProperty("content").GetProperty("packId").GetString().Should().Be(content.packId);
            reopened.RootElement.GetProperty("content").GetProperty("packVersion").GetString().Should().Be(content.packVersion);
            reopened.RootElement.GetProperty("sheetReady").GetBoolean().Should().BeTrue();
            var savedSkills = reopened.RootElement.GetProperty("selections").EnumerateArray().Single(item => item.GetProperty("id").GetString() == skillSelection);
            savedSkills.GetProperty("answers").EnumerateArray().Select(item => item.GetString()).Should().Equal("srd521:skill:insight", "srd521:skill:survival");
            var statistics = reopened.RootElement.GetProperty("sheet").GetProperty("statistics").EnumerateArray().ToArray();
            foreach (var id in new[] { "insight-proficiency-contribution", "survival-proficiency-contribution", "second-wind-maximum-uses" })
            {
                statistics.Single(item => item.GetProperty("id").GetString() == id).GetProperty("value").GetInt32().Should().Be(2);
            }
            reopened.RootElement.GetProperty("selections").EnumerateArray().Single(item => item.GetProperty("id").GetString() == subclassSelection)
                .GetProperty("answers")[0].GetString().Should().Be("srd521:subclass:champion");
            var sheet = reopened.RootElement.GetProperty("sheet").GetProperty("entries").EnumerateArray().Select(item => item.GetProperty("name").GetString()).ToArray();
            sheet.Should().Contain("Improved Critical").And.Contain("Remarkable Athlete").And.Contain("Action Surge");
        }
        using (var reopenedAdvancement = await Read("authored-advancement/build"))
        {
            reopenedAdvancement.RootElement.GetProperty("hitPoints").GetInt32().Should().Be(28);
            reopenedAdvancement.RootElement.GetProperty("entries")[0].GetProperty("entryId").GetGuid().Should().Be(entry);
        }

        // act - lower the level without replacing saved choices or gains
        using (var current = await Read("build"))
        {
            await Post("authored-advancement/gains", new { operationId = Guid.NewGuid(), expectedRevision = current.RootElement.GetProperty("revision").GetInt64(), expectedContent = content, entryId = entry, targetLevel = 2, newGains = Array.Empty<object>() });
        }
        using (var lower = await Read("build"))
        {
            lower.RootElement.GetProperty("selections").EnumerateArray().Any(item => item.GetProperty("id").GetString() == subclassSelection).Should().BeFalse();
            lower.RootElement.GetProperty("retainedAnswers").EnumerateArray().Any(item => item.GetProperty("answerId").GetString() == "srd521:subclass:champion").Should().BeTrue();
            lower.RootElement.GetProperty("selections").EnumerateArray().Single(item => item.GetProperty("id").GetString() == skillSelection)
                .GetProperty("answers").EnumerateArray().Select(item => item.GetString()).Should().Equal("srd521:skill:insight", "srd521:skill:survival");
        }
        using (var current = await Read("build"))
        {
            await Post("authored-advancement/gains", new { operationId = Guid.NewGuid(), expectedRevision = current.RootElement.GetProperty("revision").GetInt64(), expectedContent = content, entryId = entry, targetLevel = 3, newGains = Array.Empty<object>() });
        }
        using var restored = await Read("build");
        restored.RootElement.GetProperty("selections").EnumerateArray().Single(item => item.GetProperty("id").GetString() == subclassSelection)
            .GetProperty("answers")[0].GetString().Should().Be("srd521:subclass:champion");
        restored.RootElement.GetProperty("selections").EnumerateArray().Single(item => item.GetProperty("id").GetString() == skillSelection)
            .GetProperty("answers").EnumerateArray().Select(item => item.GetString()).Should().Equal("srd521:skill:insight", "srd521:skill:survival");
    }

    [TestMethod]
    public async Task HumanFighterSoldierReference_BuildsAndPersistsTheLevelOneSheet()
    {
        // arrange
        await using var environment = new IntegrationTestEnvironment();
        var builder = new IntegrationHostBuilder().WithDriverAssemblies(typeof(AuthoredFighterJourneyTests).Assembly)
            .WithTestContext(TestContext).WithTestEnvironment(environment);
        await builder.WithIsolatedApplicationStorageAsync(environment.DataDirectory, TestContext.CancellationToken);
        await using var host = builder.Build();
        using var client = host.CreateClient();
        var content = new
        {
            packId = "srd-5.2.1-fighter-authored",
            packVersion = "1.9.0",
            characterElementId = "srd521:character:authored-fighter"
        };
        using var created = await client.PostAsJsonAsync("/api/characters", new
        {
            name = "Mira", rulesetId = "DND5E5", content.packId, content.packVersion, content.characterElementId
        }, TestContext.CancellationToken);
        created.StatusCode.Should().Be(HttpStatusCode.Created,
            await created.Content.ReadAsStringAsync(TestContext.CancellationToken));
        using var createdJson = JsonDocument.Parse(await created.Content.ReadAsStringAsync(TestContext.CancellationToken));
        var root = $"/api/characters/{createdJson.RootElement.GetProperty("id").GetGuid()}";
        async Task Post(string path, object payload)
        {
            using var response = await client.PostAsJsonAsync($"{root}/{path}", payload, TestContext.CancellationToken);
            response.StatusCode.Should().Be(HttpStatusCode.OK, await response.Content.ReadAsStringAsync(TestContext.CancellationToken));
        }
        async Task<JsonDocument> Read(string path)
        {
            using var response = await client.GetAsync($"{root}/{path}", TestContext.CancellationToken);
            response.StatusCode.Should().Be(HttpStatusCode.OK, await response.Content.ReadAsStringAsync(TestContext.CancellationToken));
            return JsonDocument.Parse(await response.Content.ReadAsStringAsync(TestContext.CancellationToken));
        }
        async Task Choose(string selectionSuffix, params string[] answers)
        {
            using var build = await Read("build");
            var selection = build.RootElement.GetProperty("selections").EnumerateArray()
                .Single(item => item.GetProperty("id").GetString()!.EndsWith(selectionSuffix, StringComparison.Ordinal));
            await Post("choices", new
            {
                expectedRevision = build.RootElement.GetProperty("revision").GetInt64(),
                operationId = Guid.NewGuid(),
                selectionId = selection.GetProperty("id").GetString(),
                answers
            });
        }

        // act - choose the reference build and its level-one options
        await Choose("/class", "srd521:class:fighter");
        await Choose("/background", "srd521:background:soldier");
        using (var build = await Read("build"))
        {
            await Post("ability-scores", new
            {
                expectedRevision = build.RootElement.GetProperty("revision").GetInt64(),
                operationId = Guid.NewGuid(),
                inputs = new { strength = 15, dexterity = 14, constitution = 13, intelligence = 8, wisdom = 10, charisma = 12 }
            });
        }
        await Choose("/size", "srd521:size:medium");
        await Choose("/ability-increases", "srd521:soldier-increases:str-con");
        await Choose("/skills", "srd521:skill:insight", "srd521:skill:survival");
        await Choose("/skillful", "srd521:skill:perception");
        await Choose("/gaming-set", "srd521:gaming-set:dice");
        await Choose("/versatile", "srd521:origin-feat:alert");
        await Choose("/fighting-style", "srd521:fighting-style:defense");
        await Choose("/weapon-masteries", "srd521:mastery:greatsword", "srd521:mastery:flail", "srd521:mastery:javelin");
        await Choose("/languages", "srd521:language:dwarvish", "srd521:language:elvish");
        await Choose("/background/srd521:background:soldier/equipment", "srd521:soldier-package:a");
        await Choose("/class/srd521:class:fighter/equipment", "srd521:fighter-package:a");

        using (var unclaimed = await Read("build"))
        {
            unclaimed.RootElement.GetProperty("buildComplete").GetBoolean().Should().BeTrue();
            unclaimed.RootElement.GetProperty("ownedItems").GetArrayLength().Should().Be(0);
            unclaimed.RootElement.GetProperty("sheet").GetProperty("gold").GetInt32().Should().Be(0);
            var packageSelections = unclaimed.RootElement.GetProperty("selections").EnumerateArray()
                .Where(item => item.GetProperty("id").GetString()!.EndsWith("/equipment", StringComparison.Ordinal))
                .Select(item => item.GetProperty("id").GetString()!).ToArray();
            packageSelections.Should().HaveCount(2);
            foreach (var selectionId in packageSelections)
            {
                using var current = await Read("build");
                await Post("equipment-claims", new
                {
                    expectedRevision = current.RootElement.GetProperty("revision").GetInt64(),
                    operationId = Guid.NewGuid(),
                    selectionId
                });
            }
        }

        string armorId;
        string greatswordId;
        using (var claimed = await Read("build"))
        {
            armorId = claimed.RootElement.GetProperty("ownedItems").EnumerateArray()
                .Single(item => item.GetProperty("name").GetString() == "Chain Mail").GetProperty("id").GetString()!;
            greatswordId = claimed.RootElement.GetProperty("ownedItems").EnumerateArray()
                .Single(item => item.GetProperty("name").GetString() == "Greatsword").GetProperty("id").GetString()!;
        }
        using (var claimed = await Read("build"))
        {
            await Post("equipment", new
            {
                expectedRevision = claimed.RootElement.GetProperty("revision").GetInt64(),
                operationId = Guid.NewGuid(),
                armorId,
                weaponId = (string?)null
            });
        }
        using (var equipped = await Read("build"))
        {
            await Post("authored-wield", new
            {
                expectedRevision = equipped.RootElement.GetProperty("revision").GetInt64(),
                operationId = Guid.NewGuid(),
                expectedContent = content,
                allocations = new[]
                {
                    new { ownedItemId = greatswordId, useId = "melee", handIds = new[] { "left-hand", "right-hand" } }
                }
            });
        }

        // assert - verify reopened build data and independently specified sheet values
        using var reopened = await Read("build");
        reopened.RootElement.GetProperty("content").GetProperty("packVersion").GetString().Should().Be(content.packVersion);
        reopened.RootElement.GetProperty("buildComplete").GetBoolean().Should().BeTrue();
        reopened.RootElement.GetProperty("sheetReady").GetBoolean().Should().BeTrue();
        reopened.RootElement.GetProperty("abilities").EnumerateArray().Select(item => item.GetProperty("score").GetInt32())
            .Should().Equal(17, 14, 14, 8, 10, 12);
        var statistics = reopened.RootElement.GetProperty("sheet").GetProperty("statistics").EnumerateArray()
            .ToDictionary(item => item.GetProperty("id").GetString()!, item => item.GetProperty("value").GetInt32());
        foreach (var expected in new Dictionary<string, int>
        {
            ["proficiency-bonus"] = 2,
            ["hit-points"] = 12,
            ["speed"] = 30,
            ["armor-class"] = 17,
            ["initiative"] = 4,
            ["strength.save"] = 5,
            ["constitution.save"] = 4,
            ["athletics"] = 5,
            ["intimidation"] = 3,
            ["insight"] = 2,
            ["survival"] = 2,
            ["perception"] = 2,
            ["passive-perception"] = 12
        })
        {
            statistics[expected.Key].Should().Be(expected.Value, expected.Key);
        }
        reopened.RootElement.GetProperty("sheet").GetProperty("gold").GetInt32().Should().Be(18);
        using var weapons = await Read("authored-wield");
        weapons.RootElement.GetProperty("allocations").EnumerateArray().Should().ContainSingle()
            .Which.GetProperty("valid").GetBoolean().Should().BeTrue();
        var attack = weapons.RootElement.GetProperty("attacks").EnumerateArray().Should().ContainSingle().Which;
        attack.GetProperty("state").GetString().Should().Be("resolved");
        attack.GetProperty("toHit").GetInt32().Should().Be(5);
        attack.GetProperty("damage").GetString().Should().Be("2d6+3 slashing");
        reopened.RootElement.GetProperty("ownedItems").EnumerateArray().Count(item =>
            item.GetProperty("name").GetString() == "Chain Mail").Should().Be(1);
        using var persisted = await Read("build");
        persisted.RootElement.GetProperty("revision").GetInt64().Should()
            .Be(reopened.RootElement.GetProperty("revision").GetInt64());
        persisted.RootElement.GetProperty("sheet").GetProperty("gold").GetInt32().Should().Be(18);
    }
}
