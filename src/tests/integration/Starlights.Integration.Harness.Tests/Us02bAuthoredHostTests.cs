using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using System.Data.Common;
using AwesomeAssertions;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Logging.Abstractions;
using Starlights.Integration.Extensions;
using Starlights.Modules.Characters.Building;
using Starlights.Modules.Characters.Data;
using Starlights.Modules.Characters.Data.EntityFramework;
using Starlights.Modules.Characters.Data.EntityFramework.Building;
using Starlights.Modules.Characters.Domain.Building;
using Starlights.Modules.Characters.Domain.Characters;
using Starlights.Platform.Hosting;
using Starlights.Modules.Characters.Endpoints.Building;
using Starlights.Modules.Identity.Accounts;
using Starlights.Modules.Identity.Features.Antiforgery;
using Starlights.RuleSets.DND5E5.Building;

namespace Starlights.Integration.Harness.Tests;

[TestClass]
public sealed class Us02bAuthoredHostTests
{
    public TestContext TestContext { get; set; } = null!;

    [TestMethod]
    public async Task AuroraFixedPhysicalAndReservedRoll_PreserveExactExampleAcrossReopen()
    {
        await using var environment = new IntegrationTestEnvironment();
        var roller = new CountingRoller();
        var builder = new IntegrationHostBuilder().WithDriverAssemblies(typeof(Us02bAuthoredHostTests).Assembly)
            .WithTestContext(TestContext).WithTestEnvironment(environment).WithAuthoredProgressionTestPack()
            .ConfigureServices(services =>
            {
                services.RemoveAll<IHitPointDieRoller>();
                services.AddSingleton<IHitPointDieRoller>(roller);
            });
        await builder.WithIsolatedApplicationStorageAsync(environment.DataDirectory, TestContext.CancellationToken);
        await using var host = builder.Build();
        using var client = host.CreateClient();
        using var created = await client.PostAsJsonAsync("/api/characters", new
        {
            name = "Aurora example", rulesetId = "DND5E5", packId = AuthoredTestPackExtensions.Content.PackId,
            packVersion = AuthoredTestPackExtensions.Content.PackVersion,
            characterElementId = AuthoredTestPackExtensions.Content.CharacterElementId
        }, TestContext.CancellationToken);
        created.StatusCode.Should().Be(HttpStatusCode.Created);
        using var creationJson = JsonDocument.Parse(await created.Content.ReadAsStringAsync(TestContext.CancellationToken));
        var id = creationJson.RootElement.GetProperty("id").GetGuid();
        var root = $"/api/characters/{id}";
        var route = $"{root}/authored-advancement";
        async Task Post(string suffix, object body)
        {
            using var response = await client.PostAsJsonAsync($"{root}/{suffix}", body, TestContext.CancellationToken);
            response.StatusCode.Should().Be(HttpStatusCode.OK, await response.Content.ReadAsStringAsync(TestContext.CancellationToken));
        }
        async Task<JsonDocument> Read()
        {
            using var response = await client.GetAsync($"{route}/build", TestContext.CancellationToken);
            response.StatusCode.Should().Be(HttpStatusCode.OK);
            return JsonDocument.Parse(await response.Content.ReadAsStringAsync(TestContext.CancellationToken));
        }
        await Post("ability-generation", new
        {
            expectedRevision = 0, operationId = Guid.NewGuid(), method = "physical-dice", confirmReplacement = true
        });
        await Post("ability-scores", new
        {
            expectedRevision = 1, operationId = Guid.NewGuid(), inputs = new { constitution = 14, intelligence = 8 }
        });
        await Post("choices", new
        {
            expectedRevision = 2, operationId = Guid.NewGuid(), selectionId = "test:character:authored/class",
            answers = new[] { "test:class:aurora" }
        });
        Guid entry;
        using (var starting = await Read())
        {
            starting.RootElement.GetProperty("hitPoints").GetInt32().Should().Be(12);
            entry = starting.RootElement.GetProperty("entries")[0].GetProperty("entryId").GetGuid();
        }
        await Post("authored-advancement/gains", new
        {
            operationId = Guid.NewGuid(), expectedRevision = 3, expectedContent = AuthoredTestPackExtensions.Content,
            entryId = entry, targetLevel = 3, newGains = new[]
            {
                new { attainedLevel = 2, method = "fixed", rawInput = 6 },
                new { attainedLevel = 3, method = "physical-roll", rawInput = 4 }
            }
        });
        var operation = Guid.NewGuid();
        var intent = new
        {
            operationId = operation, expectedRevision = 4, expectedContent = AuthoredTestPackExtensions.Content,
            entryId = entry, targetLevel = 4,
            newGains = new[] { new { attainedLevel = 4, method = "application-roll", rawInput = (int?)null } }
        };
        await Post("authored-advancement/gains/preview", intent);
        await Post("authored-advancement/gains/preview", intent);
        roller.Calls.Should().Be(1);
        await Post($"authored-advancement/operations/{operation}/confirm",
            new { expectedRevision = 4, expectedContent = AuthoredTestPackExtensions.Content });
        string retained;
        using (var levelFour = await Read())
        {
            levelFour.RootElement.GetProperty("hitPoints").GetInt32().Should().Be(35);
            retained = levelFour.RootElement.GetProperty("gains").GetRawText();
        }
        await Post("authored-advancement/gains", new
        {
            operationId = Guid.NewGuid(), expectedRevision = 5, expectedContent = AuthoredTestPackExtensions.Content,
            entryId = entry, targetLevel = 2, newGains = Array.Empty<object>()
        });
        using (var lowered = await Read())
        {
            lowered.RootElement.GetProperty("hitPoints").GetInt32().Should().Be(20);
            lowered.RootElement.GetProperty("gains").GetRawText().Should().Be(retained);
        }
        await Post("authored-advancement/gains", new
        {
            operationId = Guid.NewGuid(), expectedRevision = 6, expectedContent = AuthoredTestPackExtensions.Content,
            entryId = entry, targetLevel = 4, newGains = Array.Empty<object>()
        });
        using (var restored = await Read())
        {
            restored.RootElement.GetProperty("hitPoints").GetInt32().Should().Be(35);
            restored.RootElement.GetProperty("gains").GetRawText().Should().Be(retained);
        }
        var owner = host.Services.GetRequiredService<ICurrentUser>().UserId!.Value;
        CharacterAcceptedOperationReceipt sourceReceipt;
        await using (var scope = host.Services.CreateAsyncScope())
        {
            sourceReceipt = (await scope.ServiceProvider.GetRequiredService<ICharacterEditStore>()
                .FindOperationAsync(id, owner, operation, TestContext.CancellationToken))
                .Should().BeOfType<CharacterAcceptedOperationReceipt>().Subject;
        }
        var originalPayload = sourceReceipt.CapabilityPayload;
        var originalFingerprint = sourceReceipt.Fingerprint;
        var originalDigest = sourceReceipt.CapabilityPayloadDigest;
        var correctedGainId = JsonDocument.Parse(retained).RootElement.EnumerateArray()
            .Single(gain => gain.GetProperty("attainedLevel").GetInt32() == 3)
            .GetProperty("gainId").GetGuid();
        await using (var scope = host.Services.CreateAsyncScope())
        {
            var store = scope.ServiceProvider.GetRequiredService<ICharacterEditStore>();
            var state = (await store.ReadAsync(id, owner, TestContext.CancellationToken))!;
            var composition = (CharacterComposition)state.Character.Build!.Composition;
            composition.Facts!.AuthoredAdvancement!.Version.Should().Be(1,
                "ordinary level edits preserve valid v1 facts until the correction transaction upgrades them");
        }
        var strictIntent = JsonSerializer.Serialize(new
        {
            operationId = Guid.NewGuid(), expectedRevision = 7,
            expectedContent = AuthoredTestPackExtensions.Content, gainId = correctedGainId,
            method = "physical-roll", rawInput = (int?)8
        }, new JsonSerializerOptions(JsonSerializerDefaults.Web));
        async Task RejectStrict(string body)
        {
            using var invalid = await client.PostAsync($"{route}/gains/corrections",
                new StringContent(body, System.Text.Encoding.UTF8, "application/json"), TestContext.CancellationToken);
            invalid.StatusCode.Should().Be(HttpStatusCode.BadRequest);
            using var unchanged = await Read();
            unchanged.RootElement.GetProperty("revision").GetInt64().Should().Be(7);
            unchanged.RootElement.GetProperty("hitPoints").GetInt32().Should().Be(35);
            unchanged.RootElement.GetProperty("gains").GetRawText().Should().Be(retained);
        }
        await RejectStrict(strictIntent[..^1] + ",\"unexpected\":true}");
        await RejectStrict("{\"operationId\":\"" + Guid.NewGuid() + "\"," + strictIntent[1..]);
        using (var unknownGain = await client.PostAsJsonAsync($"{route}/gains/corrections", new
        {
            operationId = Guid.NewGuid(), expectedRevision = 7, expectedContent = AuthoredTestPackExtensions.Content,
            gainId = Guid.NewGuid(), method = "physical-roll", rawInput = (int?)8
        }, TestContext.CancellationToken))
        {
            unknownGain.StatusCode.Should().Be(HttpStatusCode.Conflict);
        }
        using (var unchanged = await Read())
        {
            unchanged.RootElement.GetProperty("revision").GetInt64().Should().Be(7);
            unchanged.RootElement.GetProperty("hitPoints").GetInt32().Should().Be(35);
            unchanged.RootElement.GetProperty("gains").GetRawText().Should().Be(retained);
        }
        var correction = Guid.NewGuid();
        using (var response = await client.PostAsJsonAsync($"{route}/gains/corrections", new
        {
            operationId = correction, expectedRevision = 7, expectedContent = AuthoredTestPackExtensions.Content,
            gainId = correctedGainId,
            method = "physical-roll", rawInput = (int?)8
        }, TestContext.CancellationToken))
        {
            response.StatusCode.Should().Be(HttpStatusCode.OK,
                await response.Content.ReadAsStringAsync(TestContext.CancellationToken));
            using var corrected = JsonDocument.Parse(await response.Content.ReadAsStringAsync(TestContext.CancellationToken));
            corrected.RootElement.GetProperty("lifecycle").GetString().Should().Be("accepted");
            corrected.RootElement.GetProperty("acceptedRevision").GetInt64().Should().Be(8);
            corrected.RootElement.GetProperty("build").GetProperty("hitPoints").GetInt32().Should().Be(39);
        }
        using (var reopened = await Read())
        {
            var value = reopened.RootElement;
            value.GetProperty("revision").GetInt64().Should().Be(8);
            value.GetProperty("content").GetProperty("packId").GetString().Should().Be(
                AuthoredTestPackExtensions.Content.PackId);
            value.GetProperty("hitPoints").GetInt32().Should().Be(39);
            value.GetProperty("entries")[0].GetProperty("entryId").GetGuid().Should().Be(entry);
            value.GetProperty("gains").EnumerateArray()
                .Select(gain => gain.GetProperty("gainId").GetGuid()).Should().Equal(
                    JsonDocument.Parse(retained).RootElement.EnumerateArray()
                        .Select(gain => gain.GetProperty("gainId").GetGuid()));
            var correctedGain = value.GetProperty("gains").EnumerateArray()
                .Single(gain => gain.GetProperty("attainedLevel").GetInt32() == 3);
            correctedGain.GetProperty("kind").GetString().Should().Be("physical-roll");
            correctedGain.GetProperty("rawInput").GetInt32().Should().Be(8);
            correctedGain.GetProperty("acceptedBase").GetInt32().Should().Be(10);
            correctedGain.GetProperty("modifierAtGain").GetInt32().Should().Be(2);
            correctedGain.GetProperty("lastCorrectionOperationId").GetGuid().Should().Be(correction);
            value.GetProperty("entries")[0].GetProperty("sourcePreviewOperationIds")
                .EnumerateArray().Select(item => item.GetGuid()).Should().ContainSingle().Which.Should().Be(operation);
            value.GetProperty("gains").EnumerateArray()
                .Where(gain => gain.GetProperty("attainedLevel").GetInt32() != 3)
                .Select(gain => gain.GetRawText()).Should().Equal(
                    JsonDocument.Parse(retained).RootElement.EnumerateArray()
                        .Where(gain => gain.GetProperty("attainedLevel").GetInt32() != 3)
                        .Select(gain => gain.GetRawText()));
        }
        await using (var scope = host.Services.CreateAsyncScope())
        {
            var receipt = (await scope.ServiceProvider.GetRequiredService<ICharacterEditStore>()
                .FindOperationAsync(id, owner, operation, TestContext.CancellationToken))
                .Should().BeOfType<CharacterAcceptedOperationReceipt>().Subject;
            receipt.CapabilityPayload.Should().Be(originalPayload);
            receipt.Fingerprint.Should().Be(originalFingerprint);
            receipt.CapabilityPayloadDigest.Should().Be(originalDigest);
            var context = scope.ServiceProvider.GetRequiredService<CharactersContext>();
            var connection = context.Database.GetDbConnection();
            await context.Database.OpenConnectionAsync(TestContext.CancellationToken);
            await using var command = connection.CreateCommand();
            command.CommandText = "SELECT lifecycle_state, retained_as_evidence FROM character_edit_operations WHERE operation_id = @operationId";
            var parameter = command.CreateParameter();
            parameter.ParameterName = "@operationId";
            parameter.Value = operation;
            command.Parameters.Add(parameter);
            await using var reader = await command.ExecuteReaderAsync(TestContext.CancellationToken);
            (await reader.ReadAsync(TestContext.CancellationToken)).Should().BeTrue();
            reader.GetString(0).Should().Be(CharacterEditOperationLifecycle.Accepted);
            reader.GetInt64(1).Should().Be(1);
        }
        await Post("ability-scores", new
        {
            expectedRevision = 8, operationId = Guid.NewGuid(), inputs = new { constitution = 16, intelligence = 8 }
        });
        using var changed = await Read();
        changed.RootElement.GetProperty("revision").GetInt64().Should().Be(9);
        changed.RootElement.GetProperty("hitPoints").GetInt32().Should().Be(43);
        var historical = changed.RootElement.GetProperty("gains").EnumerateArray()
            .Single(gain => gain.GetProperty("attainedLevel").GetInt32() == 3);
        historical.GetProperty("modifierAtGain").GetInt32().Should().Be(2);
        historical.GetProperty("acceptedBase").GetInt32().Should().Be(10);
        roller.Calls.Should().Be(1);

        var fixedCorrection = Guid.NewGuid();
        using (var fixedResult = await client.PostAsJsonAsync($"{route}/gains/corrections", new
        {
            operationId = fixedCorrection, expectedRevision = 9, expectedContent = AuthoredTestPackExtensions.Content,
            gainId = correctedGainId, method = "fixed", rawInput = (int?)6
        }, TestContext.CancellationToken))
        {
            fixedResult.StatusCode.Should().Be(HttpStatusCode.OK,
                await fixedResult.Content.ReadAsStringAsync(TestContext.CancellationToken));
            using var fixedJson = JsonDocument.Parse(await fixedResult.Content.ReadAsStringAsync(TestContext.CancellationToken));
            fixedJson.RootElement.GetProperty("acceptedRevision").GetInt64().Should().Be(10);
            fixedJson.RootElement.GetProperty("build").GetProperty("hitPoints").GetInt32().Should().Be(41);
        }
        var generatedCorrection = Guid.NewGuid();
        var generatedRequest = new
        {
            operationId = generatedCorrection, expectedRevision = 10,
            expectedContent = AuthoredTestPackExtensions.Content, gainId = correctedGainId,
            method = "application-roll", rawInput = (int?)null
        };
        async Task<JsonDocument> PreviewCorrection()
        {
            using var response = await client.PostAsJsonAsync($"{route}/gains/corrections/preview",
                generatedRequest, TestContext.CancellationToken);
            response.StatusCode.Should().Be(HttpStatusCode.OK,
                await response.Content.ReadAsStringAsync(TestContext.CancellationToken));
            return JsonDocument.Parse(await response.Content.ReadAsStringAsync(TestContext.CancellationToken));
        }
        using (var preview = await PreviewCorrection())
        {
            preview.RootElement.GetProperty("lifecycle").GetString().Should().Be("preview-ready");
            preview.RootElement.GetProperty("previewGains").EnumerateArray().Single()
                .GetProperty("rawInput").GetInt32().Should().Be(7);
        }
        using (var replay = await PreviewCorrection())
        {
            replay.RootElement.GetProperty("lifecycle").GetString().Should().Be("preview-ready");
            replay.RootElement.GetProperty("previewGains").EnumerateArray().Single()
                .GetProperty("rawInput").GetInt32().Should().Be(7);
        }
        roller.Calls.Should().Be(2, "same-key preview retries cannot draw again");
        using (var confirmed = await client.PostAsJsonAsync($"{route}/operations/{generatedCorrection}/confirm",
            new { expectedRevision = 10, expectedContent = AuthoredTestPackExtensions.Content },
            TestContext.CancellationToken))
        {
            confirmed.StatusCode.Should().Be(HttpStatusCode.OK,
                await confirmed.Content.ReadAsStringAsync(TestContext.CancellationToken));
            using var confirmedJson = JsonDocument.Parse(await confirmed.Content.ReadAsStringAsync(TestContext.CancellationToken));
            confirmedJson.RootElement.GetProperty("acceptedRevision").GetInt64().Should().Be(11);
            confirmedJson.RootElement.GetProperty("build").GetProperty("hitPoints").GetInt32().Should().Be(42);
        }
        using (var saved = await Read())
        {
            var gain = saved.RootElement.GetProperty("gains").EnumerateArray()
                .Single(item => item.GetProperty("gainId").GetGuid() == correctedGainId);
            gain.GetProperty("kind").GetString().Should().Be("application-roll");
            gain.GetProperty("rawInput").GetInt32().Should().Be(7);
            gain.GetProperty("acceptedBase").GetInt32().Should().Be(9);
            gain.GetProperty("modifierAtGain").GetInt32().Should().Be(2);
            gain.GetProperty("rollOperationId").GetGuid().Should().Be(generatedCorrection);
            gain.GetProperty("lastCorrectionOperationId").GetGuid().Should().Be(generatedCorrection);
            saved.RootElement.GetProperty("hitPoints").GetInt32().Should().Be(42);
        }

        var cancelledCorrection = Guid.NewGuid();
        using (var prepared = await client.PostAsJsonAsync($"{route}/gains/corrections/preview", new
        {
            operationId = cancelledCorrection, expectedRevision = 11,
            expectedContent = AuthoredTestPackExtensions.Content, gainId = correctedGainId,
            method = "application-roll", rawInput = (int?)null
        }, TestContext.CancellationToken))
        {
            prepared.StatusCode.Should().Be(HttpStatusCode.OK);
        }
        roller.Calls.Should().Be(3);
        using (var cancelled = await client.PostAsJsonAsync($"{route}/operations/{cancelledCorrection}/cancel",
            new { expectedRevision = 11, expectedContent = AuthoredTestPackExtensions.Content },
            TestContext.CancellationToken))
        {
            cancelled.StatusCode.Should().Be(HttpStatusCode.OK);
            using var cancelledJson = JsonDocument.Parse(await cancelled.Content.ReadAsStringAsync(TestContext.CancellationToken));
            cancelledJson.RootElement.GetProperty("lifecycle").GetString().Should().Be("preview-cancelled");
        }
        using (var afterCancel = await Read())
        {
            afterCancel.RootElement.GetProperty("revision").GetInt64().Should().Be(11);
            afterCancel.RootElement.GetProperty("hitPoints").GetInt32().Should().Be(42);
            afterCancel.RootElement.GetProperty("gains").EnumerateArray()
                .Single(item => item.GetProperty("gainId").GetGuid() == correctedGainId)
                .GetProperty("lastCorrectionOperationId").GetGuid().Should().Be(generatedCorrection);
        }
        roller.Calls.Should().Be(3, "cancelling a generated correction preserves facts and does not reroll");
        await using (var scope = host.Services.CreateAsyncScope())
        {
            var sourceAfterRepeatedCorrections = (await scope.ServiceProvider.GetRequiredService<ICharacterEditStore>()
                .FindOperationAsync(id, owner, operation, TestContext.CancellationToken))
                .Should().BeOfType<CharacterAcceptedOperationReceipt>().Subject;
            sourceAfterRepeatedCorrections.CapabilityPayload.Should().Be(originalPayload);
            sourceAfterRepeatedCorrections.Fingerprint.Should().Be(originalFingerprint);
            sourceAfterRepeatedCorrections.CapabilityPayloadDigest.Should().Be(originalDigest);

            var correctionReceipt = (await scope.ServiceProvider.GetRequiredService<ICharacterEditStore>()
                .FindOperationAsync(id, owner, generatedCorrection, TestContext.CancellationToken))
                .Should().BeOfType<CharacterAcceptedOperationReceipt>().Subject;
            var originalCorrectionPayload = correctionReceipt.CapabilityPayload!;
            var correctionPayload = AuthoredGainCorrectionPayload.Deserialize(originalCorrectionPayload);
            var alteredCorrectionPayload = (correctionPayload with
            {
                ResolvedAcceptedBase = correctionPayload.ResolvedAcceptedBase + 1
            }).Serialize();
            var context = scope.ServiceProvider.GetRequiredService<CharactersContext>();
            await context.Database.ExecuteSqlAsync(
                $"UPDATE character_edit_operations SET capability_payload = {alteredCorrectionPayload}, capability_payload_digest = {CharacterOperationPayload.Digest(alteredCorrectionPayload)} WHERE operation_id = {generatedCorrection}",
                TestContext.CancellationToken);
            Func<Task> corruptCorrectionRead = async () =>
                await scope.ServiceProvider.GetRequiredService<ICharacterEditStore>()
                    .ReadAsync(id, owner, TestContext.CancellationToken);
            await corruptCorrectionRead.Should().ThrowAsync<InvalidCharacterStateException>(
                "recomputing a strict payload digest must not let a false corrected result become evidence");
            await context.Database.ExecuteSqlAsync(
                $"UPDATE character_edit_operations SET capability_payload = {originalCorrectionPayload}, capability_payload_digest = {correctionReceipt.CapabilityPayloadDigest} WHERE operation_id = {generatedCorrection}",
                TestContext.CancellationToken);
            (await scope.ServiceProvider.GetRequiredService<ICharacterEditStore>()
                .ReadAsync(id, owner, TestContext.CancellationToken))!.Revision.Should().Be(11);
        }
    }

    [TestMethod]
    public async Task UmbraPendingAndFixedPhysicalGains_RetainIdentityAcrossActualEditsAndReopen()
    {
        await using var environment = new IntegrationTestEnvironment();
        var builder = new IntegrationHostBuilder().WithDriverAssemblies(typeof(Us02bAuthoredHostTests).Assembly)
            .WithTestContext(TestContext).WithTestEnvironment(environment).WithAuthoredProgressionTestPack();
        await builder.WithIsolatedApplicationStorageAsync(environment.DataDirectory, TestContext.CancellationToken);
        await using var host = builder.Build();
        using var client = host.CreateClient();
        using var created = await client.PostAsJsonAsync("/api/characters", new
        {
            name = "Pending Umbra", rulesetId = "DND5E5", packId = AuthoredTestPackExtensions.Content.PackId,
            packVersion = AuthoredTestPackExtensions.Content.PackVersion,
            characterElementId = AuthoredTestPackExtensions.Content.CharacterElementId
        }, TestContext.CancellationToken);
        created.StatusCode.Should().Be(HttpStatusCode.Created);
        using var creationJson = JsonDocument.Parse(await created.Content.ReadAsStringAsync(TestContext.CancellationToken));
        var id = creationJson.RootElement.GetProperty("id").GetGuid();
        var root = $"/api/characters/{id}";
        var route = $"{root}/authored-advancement";
        async Task Post(string suffix, object body)
        {
            using var response = await client.PostAsJsonAsync($"{root}/{suffix}", body, TestContext.CancellationToken);
            response.StatusCode.Should().Be(HttpStatusCode.OK, await response.Content.ReadAsStringAsync(TestContext.CancellationToken));
        }

        async Task MixedLevelPreview_RemainsVerifiableAfterEveryGainIsCorrected()
        {
            await using var environment = new IntegrationTestEnvironment();
            var roller = new CountingRoller();
            var builder = new IntegrationHostBuilder().WithDriverAssemblies(typeof(Us02bAuthoredHostTests).Assembly)
                .WithTestContext(TestContext).WithTestEnvironment(environment).WithAuthoredProgressionTestPack()
                .ConfigureServices(services =>
                {
                    services.RemoveAll<IHitPointDieRoller>();
                    services.AddSingleton<IHitPointDieRoller>(roller);
                });
            await builder.WithIsolatedApplicationStorageAsync(environment.DataDirectory, TestContext.CancellationToken);
            await using var host = builder.Build();
            using var client = host.CreateClient();
            using var created = await client.PostAsJsonAsync("/api/characters", new
            {
                name = "Mixed preview correction", rulesetId = "DND5E5",
                packId = AuthoredTestPackExtensions.Content.PackId,
                packVersion = AuthoredTestPackExtensions.Content.PackVersion,
                characterElementId = AuthoredTestPackExtensions.Content.CharacterElementId
            }, TestContext.CancellationToken);
            created.StatusCode.Should().Be(HttpStatusCode.Created);
            using var createdJson = JsonDocument.Parse(await created.Content.ReadAsStringAsync(TestContext.CancellationToken));
            var id = createdJson.RootElement.GetProperty("id").GetGuid();
            var root = $"/api/characters/{id}";
            var route = $"{root}/authored-advancement";
            async Task Post(string suffix, object body)
            {
                using var response = await client.PostAsJsonAsync($"{root}/{suffix}", body, TestContext.CancellationToken);
                response.StatusCode.Should().Be(HttpStatusCode.OK,
                    await response.Content.ReadAsStringAsync(TestContext.CancellationToken));
            }
            async Task<JsonDocument> Read()
            {
                using var response = await client.GetAsync($"{route}/build", TestContext.CancellationToken);
                response.StatusCode.Should().Be(HttpStatusCode.OK,
                    await response.Content.ReadAsStringAsync(TestContext.CancellationToken));
                return JsonDocument.Parse(await response.Content.ReadAsStringAsync(TestContext.CancellationToken));
            }
            await Post("ability-generation", new
            {
                expectedRevision = 0, operationId = Guid.NewGuid(), method = "physical-dice", confirmReplacement = true
            });
            await Post("ability-scores", new
            {
                expectedRevision = 1, operationId = Guid.NewGuid(), inputs = new { constitution = 14, intelligence = 8 }
            });
            await Post("choices", new
            {
                expectedRevision = 2, operationId = Guid.NewGuid(), selectionId = "test:character:authored/class",
                answers = new[] { "test:class:aurora" }
            });
            Guid entry;
            using (var initial = await Read())
            {
                entry = initial.RootElement.GetProperty("entries").EnumerateArray().Single().GetProperty("entryId").GetGuid();
                initial.RootElement.GetProperty("hitPoints").GetInt32().Should().Be(12);
            }
            var sourceOperation = Guid.NewGuid();
            var previewIntent = new
            {
                operationId = sourceOperation, expectedRevision = 3, expectedContent = AuthoredTestPackExtensions.Content,
                entryId = entry, targetLevel = 4, newGains = new object[]
                {
                    new { attainedLevel = 2, method = "fixed", rawInput = (int?)6 },
                    new { attainedLevel = 3, method = "physical-roll", rawInput = (int?)4 },
                    new { attainedLevel = 4, method = "application-roll", rawInput = (int?)null }
                }
            };
            await Post("authored-advancement/gains/preview", previewIntent);
            roller.Calls.Should().Be(1);
            await Post($"authored-advancement/operations/{sourceOperation}/confirm",
                new { expectedRevision = 3, expectedContent = AuthoredTestPackExtensions.Content });
            var owner = host.Services.GetRequiredService<ICurrentUser>().UserId!.Value;
            string originalPayload;
            string originalFingerprint;
            string originalDigest;
            Guid[] gainIds;
            Dictionary<int, Guid> gainsByLevel;
            using (var before = await Read())
            {
                before.RootElement.GetProperty("revision").GetInt64().Should().Be(4);
                before.RootElement.GetProperty("hitPoints").GetInt32().Should().Be(35);
                var gains = before.RootElement.GetProperty("gains").EnumerateArray().ToArray();
                gainsByLevel = gains.Where(gain => gain.GetProperty("attainedLevel").GetInt32() > 1)
                    .ToDictionary(gain => gain.GetProperty("attainedLevel").GetInt32(),
                        gain => gain.GetProperty("gainId").GetGuid());
                gainIds = gains.Select(gain => gain.GetProperty("gainId").GetGuid()).ToArray();
                gainsByLevel.Keys.Order().Should().Equal(2, 3, 4);
            }
            await using (var scope = host.Services.CreateAsyncScope())
            {
                var receipt = (await scope.ServiceProvider.GetRequiredService<ICharacterEditStore>()
                    .FindOperationAsync(id, owner, sourceOperation, TestContext.CancellationToken))
                    .Should().BeOfType<CharacterAcceptedOperationReceipt>().Subject;
                originalPayload = receipt.CapabilityPayload!;
                originalFingerprint = receipt.Fingerprint;
                originalDigest = receipt.CapabilityPayloadDigest!;
                var source = AuthoredHitPointPreviewPayload.Deserialize(originalPayload);
                source.Gains.Select(item => (item.AttainedLevel, item.Method, item.RawInput))
                    .Should().Equal((2, "fixed", 6), (3, "physical-roll", 4),
                        (4, "application-roll", 7));
                source.Gains.Select(item => item.GainId).Should().Equal(
                    gainsByLevel.OrderBy(pair => pair.Key).Select(pair => pair.Value));
            }

            var replacements = new[]
            {
                (Level: 2, Method: "physical-roll", Raw: 7),
                (Level: 3, Method: "physical-roll", Raw: 8),
                (Level: 4, Method: "fixed", Raw: 6)
            };
            var correctionIds = new Dictionary<int, Guid>();
            var revision = 4L;
            foreach (var replacement in replacements)
            {
                var operation = Guid.NewGuid();
                correctionIds.Add(replacement.Level, operation);
                using var response = await client.PostAsJsonAsync($"{route}/gains/corrections", new
                {
                    operationId = operation, expectedRevision = revision,
                    expectedContent = AuthoredTestPackExtensions.Content,
                    gainId = gainsByLevel[replacement.Level], method = replacement.Method,
                    rawInput = (int?)replacement.Raw
                }, TestContext.CancellationToken);
                response.StatusCode.Should().Be(HttpStatusCode.OK,
                    await response.Content.ReadAsStringAsync(TestContext.CancellationToken));
                using var corrected = JsonDocument.Parse(await response.Content.ReadAsStringAsync(TestContext.CancellationToken));
                revision++;
                corrected.RootElement.GetProperty("acceptedRevision").GetInt64().Should().Be(revision);
            }
            using (var reopened = await Read())
            {
                var value = reopened.RootElement;
                value.GetProperty("revision").GetInt64().Should().Be(7);
                value.GetProperty("hitPoints").GetInt32().Should().Be(39);
                value.GetProperty("content").GetProperty("packId").GetString()
                    .Should().Be(AuthoredTestPackExtensions.Content.PackId);
                value.GetProperty("entries").EnumerateArray().Single().GetProperty("entryId").GetGuid().Should().Be(entry);
                value.GetProperty("entries")[0].GetProperty("sourcePreviewOperationIds")
                    .EnumerateArray().Select(item => item.GetGuid()).Should().ContainSingle().Which.Should().Be(sourceOperation);
                var gains = value.GetProperty("gains").EnumerateArray().ToArray();
                gains.Select(gain => gain.GetProperty("gainId").GetGuid()).Should().Equal(gainIds);
                foreach (var replacement in replacements)
                {
                    var gain = gains.Single(item => item.GetProperty("attainedLevel").GetInt32() == replacement.Level);
                    gain.GetProperty("kind").GetString().Should().Be(replacement.Method);
                    gain.GetProperty("rawInput").GetInt32().Should().Be(replacement.Raw);
                    gain.GetProperty("modifierAtGain").GetInt32().Should().Be(2);
                    gain.GetProperty("lastCorrectionOperationId").GetGuid().Should().Be(correctionIds[replacement.Level]);
                }
                gains.Single(gain => gain.GetProperty("attainedLevel").GetInt32() == 2)
                    .GetProperty("acceptedBase").GetInt32().Should().Be(9);
                gains.Single(gain => gain.GetProperty("attainedLevel").GetInt32() == 3)
                    .GetProperty("acceptedBase").GetInt32().Should().Be(10);
                gains.Single(gain => gain.GetProperty("attainedLevel").GetInt32() == 4)
                    .GetProperty("acceptedBase").GetInt32().Should().Be(8);
            }
            await using (var scope = host.Services.CreateAsyncScope())
            {
                var store = scope.ServiceProvider.GetRequiredService<ICharacterEditStore>();
                var sourceReceipt = (await store.FindOperationAsync(id, owner, sourceOperation, TestContext.CancellationToken))
                    .Should().BeOfType<CharacterAcceptedOperationReceipt>().Subject;
                sourceReceipt.CapabilityPayload.Should().Be(originalPayload);
                sourceReceipt.Fingerprint.Should().Be(originalFingerprint);
                sourceReceipt.CapabilityPayloadDigest.Should().Be(originalDigest);
                var context = scope.ServiceProvider.GetRequiredService<CharactersContext>();
                var connection = context.Database.GetDbConnection();
                await context.Database.OpenConnectionAsync(TestContext.CancellationToken);
                await using var marker = connection.CreateCommand();
                marker.CommandText = "SELECT retained_as_evidence FROM character_edit_operations WHERE operation_id = @sourceId";
                var parameter = marker.CreateParameter();
                parameter.ParameterName = "@sourceId";
                parameter.Value = sourceOperation;
                marker.Parameters.Add(parameter);
                Convert.ToInt64(await marker.ExecuteScalarAsync(TestContext.CancellationToken)).Should().Be(1);
            }
            roller.Calls.Should().Be(1, "correcting the original generated gain must never draw");
        }
        async Task<JsonDocument> Read()
        {
            using var response = await client.GetAsync($"{route}/build", TestContext.CancellationToken);
            response.StatusCode.Should().Be(HttpStatusCode.OK, await response.Content.ReadAsStringAsync(TestContext.CancellationToken));
            return JsonDocument.Parse(await response.Content.ReadAsStringAsync(TestContext.CancellationToken));
        }
        await Post("ability-generation", new
        {
            expectedRevision = 0, operationId = Guid.NewGuid(), method = "physical-dice", confirmReplacement = true
        });
        await Post("ability-scores", new { expectedRevision = 1, operationId = Guid.NewGuid(), inputs = new { constitution = 8 } });
        await Post("choices", new
        {
            expectedRevision = 2, operationId = Guid.NewGuid(), selectionId = "test:character:authored/class",
            answers = new[] { "test:class:umbra" }
        });
        Guid entry;
        Guid pendingGain;
        using (var pending = await Read())
        {
            var value = pending.RootElement;
            value.GetProperty("hitPoints").ValueKind.Should().Be(JsonValueKind.Null);
            entry = value.GetProperty("entries")[0].GetProperty("entryId").GetGuid();
            value.GetProperty("gains")[0].GetProperty("state").GetString().Should().Be("pending");
            pendingGain = value.GetProperty("gains")[0].GetProperty("gainId").GetGuid();
            value.GetProperty("issues").GetRawText().Should().Contain("intelligence");
        }
        using (var pendingCorrection = await client.PostAsJsonAsync($"{route}/gains/corrections", new
        {
            operationId = Guid.NewGuid(), expectedRevision = 3, expectedContent = AuthoredTestPackExtensions.Content,
            gainId = pendingGain, method = "physical-roll", rawInput = (int?)1
        }, TestContext.CancellationToken))
        {
            pendingCorrection.StatusCode.Should().Be(HttpStatusCode.Conflict);
        }
        await Post("authored-advancement/gains", new
        {
            operationId = Guid.NewGuid(), expectedRevision = 3, expectedContent = AuthoredTestPackExtensions.Content,
            entryId = entry, targetLevel = 3, newGains = new[]
            {
                new { attainedLevel = 2, method = "fixed", rawInput = 5 },
                new { attainedLevel = 3, method = "physical-roll", rawInput = 1 }
            }
        });
        using (var pending = await Read())
        {
            pending.RootElement.GetProperty("gains").EnumerateArray()
                .Should().OnlyContain(gain => gain.GetProperty("state").GetString() == "pending");
            pending.RootElement.GetProperty("hitPoints").ValueKind.Should().Be(JsonValueKind.Null);
        }
        await Post("ability-scores", new
        {
            expectedRevision = 4, operationId = Guid.NewGuid(), inputs = new { constitution = 8, intelligence = 16 }
        });
        string retained;
        using (var resolved = await Read())
        {
            resolved.RootElement.GetProperty("hitPoints").GetInt32().Should().Be(23);
            var gains = resolved.RootElement.GetProperty("gains");
            gains.EnumerateArray().Select(gain => gain.GetProperty("acceptedBase").GetInt32()).Should().Equal(11, 8, 4);
            retained = gains.GetRawText();
        }
        await Post("ability-scores", new
        {
            expectedRevision = 5, operationId = Guid.NewGuid(), inputs = new { constitution = 16, intelligence = 16 }
        });
        using (var differentConstitution = await Read())
        {
            differentConstitution.RootElement.GetProperty("hitPoints").GetInt32().Should().Be(23);
            differentConstitution.RootElement.GetProperty("gains").GetRawText().Should().Be(retained);
        }
        await Post("ability-scores", new
        {
            expectedRevision = 6, operationId = Guid.NewGuid(), inputs = new { constitution = 16, intelligence = 18 }
        });
        using (var changedIntelligence = await Read())
        {
            changedIntelligence.RootElement.GetProperty("hitPoints").GetInt32().Should().Be(26);
            changedIntelligence.RootElement.GetProperty("gains").GetRawText().Should().Be(retained);
        }
        await Post("ability-scores", new { expectedRevision = 7, operationId = Guid.NewGuid(), inputs = new { constitution = 16 } });
        using (var unresolved = await Read())
        {
            unresolved.RootElement.GetProperty("hitPoints").ValueKind.Should().Be(JsonValueKind.Null);
            unresolved.RootElement.GetProperty("issues").GetRawText().Should().Contain("intelligence");
            unresolved.RootElement.GetProperty("gains").GetRawText().Should().Be(retained);
        }
        await Post("ability-scores", new
        {
            expectedRevision = 8, operationId = Guid.NewGuid(), inputs = new { constitution = 16, intelligence = 18 }
        });
        await Post("authored-advancement/gains", new
        {
            operationId = Guid.NewGuid(), expectedRevision = 9, expectedContent = AuthoredTestPackExtensions.Content,
            entryId = entry, targetLevel = 1, newGains = Array.Empty<object>()
        });
        var dormantGain = JsonDocument.Parse(retained).RootElement.EnumerateArray()
            .Single(gain => gain.GetProperty("attainedLevel").GetInt32() == 2).GetProperty("gainId").GetGuid();
        using (var dormantCorrection = await client.PostAsJsonAsync($"{route}/gains/corrections", new
        {
            operationId = Guid.NewGuid(), expectedRevision = 10, expectedContent = AuthoredTestPackExtensions.Content,
            gainId = dormantGain, method = "physical-roll", rawInput = (int?)3
        }, TestContext.CancellationToken))
        {
            dormantCorrection.StatusCode.Should().Be(HttpStatusCode.Conflict);
        }
        using (var stillDormant = await Read())
        {
            stillDormant.RootElement.GetProperty("revision").GetInt64().Should().Be(10);
            stillDormant.RootElement.GetProperty("entries")[0].GetProperty("level").GetInt32().Should().Be(1);
        }
        await Post("authored-advancement/gains", new
        {
            operationId = Guid.NewGuid(), expectedRevision = 10, expectedContent = AuthoredTestPackExtensions.Content,
            entryId = entry, targetLevel = 3, newGains = Array.Empty<object>()
        });
        using (var restored = await Read())
        {
            restored.RootElement.GetProperty("revision").GetInt64().Should().Be(11);
            restored.RootElement.GetProperty("hitPoints").GetInt32().Should().Be(26);
            restored.RootElement.GetProperty("gains").GetRawText().Should().Be(retained);
        }
        using (var correction = await client.PostAsJsonAsync($"{route}/gains", new
        {
            operationId = Guid.NewGuid(), expectedRevision = 11, expectedContent = AuthoredTestPackExtensions.Content,
            entryId = entry, targetLevel = 3, newGains = new[] { new { attainedLevel = 2, method = "physical-roll", rawInput = 3 } }
        }, TestContext.CancellationToken))
        {
            correction.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        }
        using var final = await Read();
        final.RootElement.GetProperty("revision").GetInt64().Should().Be(11);
        final.RootElement.GetProperty("gains").GetRawText().Should().Be(retained);

        using var other = await client.PostAsJsonAsync("/api/characters", new
        {
            name = "Pending Aurora", rulesetId = "DND5E5", packId = AuthoredTestPackExtensions.Content.PackId,
            packVersion = AuthoredTestPackExtensions.Content.PackVersion,
            characterElementId = AuthoredTestPackExtensions.Content.CharacterElementId
        }, TestContext.CancellationToken);
        other.StatusCode.Should().Be(HttpStatusCode.Created);
        using var otherJson = JsonDocument.Parse(await other.Content.ReadAsStringAsync(TestContext.CancellationToken));
        var otherId = otherJson.RootElement.GetProperty("id").GetGuid();
        async Task OtherEdit(string suffix, object body)
        {
            using var response = await client.PostAsJsonAsync($"/api/characters/{otherId}/{suffix}",
                body, TestContext.CancellationToken);
            response.StatusCode.Should().Be(HttpStatusCode.OK, await response.Content.ReadAsStringAsync(TestContext.CancellationToken));
        }
        await OtherEdit("ability-generation", new
        {
            expectedRevision = 0, operationId = Guid.NewGuid(), method = "physical-dice", confirmReplacement = true
        });
        await OtherEdit("ability-scores", new
        {
            expectedRevision = 1, operationId = Guid.NewGuid(), inputs = new { intelligence = 16 }
        });
        await OtherEdit("choices", new
        {
            expectedRevision = 2, operationId = Guid.NewGuid(), selectionId = "test:character:authored/class",
            answers = new[] { "test:class:aurora" }
        });
        using var pendingOther = await client.GetAsync(
            $"/api/characters/{otherId}/authored-advancement/build", TestContext.CancellationToken);
        pendingOther.StatusCode.Should().Be(HttpStatusCode.OK);
        using var pendingOtherJson = JsonDocument.Parse(await pendingOther.Content.ReadAsStringAsync(TestContext.CancellationToken));
        pendingOtherJson.RootElement.GetProperty("hitPoints").ValueKind.Should().Be(JsonValueKind.Null);
        pendingOtherJson.RootElement.GetProperty("issues").GetRawText().Should().Contain("constitution");
        pendingOtherJson.RootElement.GetProperty("gains")[0].GetProperty("state").GetString().Should().Be("pending");
        await MixedLevelPreview_RemainsVerifiableAfterEveryGainIsCorrected();
    }

    [TestMethod]
    public async Task DiscoveryAndAuthoredRoutes_HideForeignCharactersAndRequireAuthentication()
    {
        await using var host = await new IntegrationHostBuilder()
            .WithDriverAssemblies(typeof(Us02bAuthoredHostTests).Assembly)
            .WithTestContext(TestContext).WithBrowserEnvironment().WithAuthoredProgressionTestPack()
            .BuildAsync(TestContext.CancellationToken);
        const string password = "Test-fixture-password-42!";
        using (var scope = host.Services.CreateScope())
        {
            var accounts = scope.ServiceProvider.GetRequiredService<IAccountAdministration>();
            await accounts.CreateAsync("us02b-owner", password, TestContext.CancellationToken);
            await accounts.CreateAsync("us02b-foreign", password, TestContext.CancellationToken);
        }
        using var owner = host.CreateBrowserClient();
        using var foreign = host.CreateBrowserClient();
        using var anonymous = host.CreateBrowserClient();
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

    [TestMethod]
    public async Task AuthoredHttp_AdvertisedBothClassesPreservesPreviewAndReopens()
    {
        await using var environment = new IntegrationTestEnvironment();
        var builder = new IntegrationHostBuilder()
            .WithDriverAssemblies(typeof(Us02bAuthoredHostTests).Assembly)
            .WithTestContext(TestContext).WithTestEnvironment(environment).WithAuthoredProgressionTestPack();
        await builder.WithIsolatedApplicationStorageAsync(environment.DataDirectory, TestContext.CancellationToken);
        await using var host = builder.Build();
        using var client = host.CreateClient();
        using (var schema = await client.GetAsync("/openapi/v1.json", TestContext.CancellationToken))
        {
            schema.StatusCode.Should().Be(HttpStatusCode.OK, await schema.Content.ReadAsStringAsync(TestContext.CancellationToken));
            using var document = JsonDocument.Parse(await schema.Content.ReadAsStringAsync(TestContext.CancellationToken));
            document.RootElement.GetProperty("paths").TryGetProperty(
                "/api/characters/{characterId}/build/capabilities", out _).Should().BeTrue();
            document.RootElement.GetProperty("paths").TryGetProperty(
                "/api/characters/{characterId}/authored-advancement/gains/preview", out _).Should().BeTrue();
        }
        foreach (var classId in new[] { "test:class:aurora", "test:class:umbra" })
        {
            using var create = await client.PostAsJsonAsync("/api/characters", new
            {
                name = classId, rulesetId = "DND5E5", packId = AuthoredTestPackExtensions.Content.PackId,
                packVersion = AuthoredTestPackExtensions.Content.PackVersion,
                characterElementId = AuthoredTestPackExtensions.Content.CharacterElementId
            }, TestContext.CancellationToken);
            create.StatusCode.Should().Be(HttpStatusCode.Created);
            using var created = JsonDocument.Parse(await create.Content.ReadAsStringAsync(TestContext.CancellationToken));
            var id = created.RootElement.GetProperty("id").GetGuid();
            using var generation = await client.PostAsJsonAsync($"/api/characters/{id}/ability-generation",
                new { expectedRevision = 0, operationId = Guid.NewGuid(), method = "physical-dice", confirmReplacement = true },
                TestContext.CancellationToken);
            generation.StatusCode.Should().Be(HttpStatusCode.OK);
            using var scores = await client.PostAsJsonAsync($"/api/characters/{id}/ability-scores",
                new { expectedRevision = 1, operationId = Guid.NewGuid(), inputs = new { constitution = 8, intelligence = 16 } },
                TestContext.CancellationToken);
            scores.StatusCode.Should().Be(HttpStatusCode.OK);
            using var choice = await client.PostAsJsonAsync($"/api/characters/{id}/choices",
                new { expectedRevision = 2, operationId = Guid.NewGuid(), selectionId = "test:character:authored/class", answers = new[] { classId } },
                TestContext.CancellationToken);
            choice.StatusCode.Should().Be(HttpStatusCode.OK);
            var route = $"/api/characters/{id}/authored-advancement";
            using (var delete = await client.DeleteAsync($"/api/characters/{id}", TestContext.CancellationToken))
            {
                delete.StatusCode.Should().Be(HttpStatusCode.Conflict);
            }
            using var build = await client.GetAsync($"{route}/build", TestContext.CancellationToken);
            build.StatusCode.Should().Be(HttpStatusCode.OK, await build.Content.ReadAsStringAsync(TestContext.CancellationToken));
            using var buildJson = JsonDocument.Parse(await build.Content.ReadAsStringAsync(TestContext.CancellationToken));
            var entryId = buildJson.RootElement.GetProperty("entries").EnumerateArray().Single().GetProperty("entryId").GetGuid();
            using var options = await client.GetAsync($"{route}/options?entryId={entryId}&targetLevel=2&expectedRevision=3",
                TestContext.CancellationToken);
            options.StatusCode.Should().Be(HttpStatusCode.OK);
            using var optionsJson = JsonDocument.Parse(await options.Content.ReadAsStringAsync(TestContext.CancellationToken));
            optionsJson.RootElement.GetProperty("options").GetProperty("requiredNewLevels").EnumerateArray()
                .Select(level => level.GetInt32()).Should().Equal(2);
            using (var invalid = await client.GetAsync($"{route}/options?entryId={entryId}&targetLevel=bad&expectedRevision=3",
                TestContext.CancellationToken))
            {
                invalid.StatusCode.Should().Be(HttpStatusCode.BadRequest);
            }
            using (var stale = await client.GetAsync($"{route}/options?entryId={entryId}&targetLevel=2&expectedRevision=2",
                TestContext.CancellationToken))
            {
                stale.StatusCode.Should().Be(HttpStatusCode.Conflict);
            }
            using (var staleDirect = await client.PostAsJsonAsync($"{route}/gains", new
            {
                operationId = Guid.NewGuid(), expectedRevision = 2,
                expectedContent = AuthoredTestPackExtensions.Content, entryId, targetLevel = 2,
                newGains = new[] { new { attainedLevel = 2, method = "fixed",
                    rawInput = classId.EndsWith("aurora", StringComparison.Ordinal) ? 6 : 5 } }
            }, TestContext.CancellationToken))
            {
                staleDirect.StatusCode.Should().Be(HttpStatusCode.Conflict);
                using var problem = JsonDocument.Parse(await staleDirect.Content.ReadAsStringAsync(TestContext.CancellationToken));
                problem.RootElement.GetProperty("code").GetString().Should().Be("character.stale-revision");
                problem.RootElement.GetProperty("type").GetString().Should().Be("urn:starlights:character:stale-revision");
            }
            using (var unavailable = await client.GetAsync($"{route}/options?entryId={Guid.NewGuid()}&targetLevel=2&expectedRevision=3",
                TestContext.CancellationToken))
            {
                unavailable.StatusCode.Should().Be(HttpStatusCode.Conflict);
            }
            using (var malformed = await client.PostAsync($"{route}/gains/preview",
                new StringContent("{\"operationId\":\"bad\",\"unexpected\":true}", System.Text.Encoding.UTF8, "application/json"),
                TestContext.CancellationToken))
            {
                malformed.StatusCode.Should().Be(HttpStatusCode.BadRequest);
            }
            var operationId = Guid.NewGuid();
            var intent = new
            {
                operationId, expectedRevision = 3, expectedContent = AuthoredTestPackExtensions.Content,
                entryId, targetLevel = 2, newGains = new[] { new { attainedLevel = 2, method = "application-roll", rawInput = (int?)null } }
            };
            using var preview = await client.PostAsJsonAsync($"{route}/gains/preview", intent, TestContext.CancellationToken);
            preview.StatusCode.Should().Be(HttpStatusCode.OK, await preview.Content.ReadAsStringAsync(TestContext.CancellationToken));
            using var previewJson = JsonDocument.Parse(await preview.Content.ReadAsStringAsync(TestContext.CancellationToken));
            var raw = previewJson.RootElement.GetProperty("previewGains")[0].GetProperty("rawInput").GetInt32();
            using var retry = await client.PostAsJsonAsync($"{route}/gains/preview", intent, TestContext.CancellationToken);
            retry.StatusCode.Should().Be(HttpStatusCode.OK, await retry.Content.ReadAsStringAsync(TestContext.CancellationToken));
            using var retryJson = JsonDocument.Parse(await retry.Content.ReadAsStringAsync(TestContext.CancellationToken));
            retryJson.RootElement.GetProperty("previewGains")[0].GetProperty("rawInput").GetInt32().Should().Be(raw);
            using (var conflict = await client.PostAsJsonAsync($"{route}/gains/preview", new
            {
                operationId, expectedRevision = 3, expectedContent = AuthoredTestPackExtensions.Content,
                entryId, targetLevel = 3, newGains = new[]
                {
                    new { attainedLevel = 2, method = "application-roll", rawInput = (int?)null },
                    new { attainedLevel = 3, method = "application-roll", rawInput = (int?)null }
                }
            }, TestContext.CancellationToken))
            {
                conflict.StatusCode.Should().Be(HttpStatusCode.Conflict);
            }
            var lifecycle = new { expectedRevision = 3, expectedContent = AuthoredTestPackExtensions.Content };
            using var confirm = await client.PostAsJsonAsync($"{route}/operations/{operationId}/confirm", lifecycle,
                TestContext.CancellationToken);
            confirm.StatusCode.Should().Be(HttpStatusCode.OK, await confirm.Content.ReadAsStringAsync(TestContext.CancellationToken));
            using var reopened = await client.GetAsync($"{route}/build", TestContext.CancellationToken);
            reopened.StatusCode.Should().Be(HttpStatusCode.OK);
            using var reopenedJson = JsonDocument.Parse(await reopened.Content.ReadAsStringAsync(TestContext.CancellationToken));
            reopenedJson.RootElement.GetProperty("revision").GetInt64().Should().Be(4);
            var startingHitPoints = classId == "test:class:aurora" ? 9 : 11;
            var laterGain = classId == "test:class:aurora" ? Math.Max(1, raw - 1) : raw + 3;
            reopenedJson.RootElement.GetProperty("hitPoints").GetInt32().Should().Be(startingHitPoints + laterGain);
            reopenedJson.RootElement.GetProperty("issues").EnumerateArray()
                .Should().NotContain(issue => issue.GetProperty("code").GetString() == "mechanic.unsupported");
            reopenedJson.RootElement.GetProperty("gains").EnumerateArray()
                .Single(gain => gain.GetProperty("attainedLevel").GetInt32() == 2)
                .GetProperty("rawInput").GetInt32().Should().Be(raw);
            var down = new { operationId = Guid.NewGuid(), expectedRevision = 4,
                expectedContent = AuthoredTestPackExtensions.Content, entryId, targetLevel = 1,
                newGains = Array.Empty<object>() };
            using var downResult = await client.PostAsJsonAsync($"{route}/gains", down, TestContext.CancellationToken);
            downResult.StatusCode.Should().Be(HttpStatusCode.OK, await downResult.Content.ReadAsStringAsync(TestContext.CancellationToken));
            using var downReplay = await client.PostAsJsonAsync($"{route}/gains", down, TestContext.CancellationToken);
            downReplay.StatusCode.Should().Be(HttpStatusCode.OK);
            var up = new { operationId = Guid.NewGuid(), expectedRevision = 5,
                expectedContent = AuthoredTestPackExtensions.Content, entryId, targetLevel = 2,
                newGains = Array.Empty<object>() };
            using var upResult = await client.PostAsJsonAsync($"{route}/gains", up, TestContext.CancellationToken);
            upResult.StatusCode.Should().Be(HttpStatusCode.OK, await upResult.Content.ReadAsStringAsync(TestContext.CancellationToken));
            using var restored = await client.GetAsync($"{route}/build", TestContext.CancellationToken);
            using var restoredJson = JsonDocument.Parse(await restored.Content.ReadAsStringAsync(TestContext.CancellationToken));
            restoredJson.RootElement.GetProperty("revision").GetInt64().Should().Be(6);
            restoredJson.RootElement.GetProperty("hitPoints").GetInt32().Should().Be(startingHitPoints + laterGain);
            restoredJson.RootElement.GetProperty("gains").EnumerateArray()
                .Single(gain => gain.GetProperty("attainedLevel").GetInt32() == 2)
                .GetProperty("rawInput").GetInt32().Should().Be(raw);
            var cancelOperation = Guid.NewGuid();
            var cancelIntent = new { operationId = cancelOperation, expectedRevision = 6,
                expectedContent = AuthoredTestPackExtensions.Content, entryId, targetLevel = 3,
                newGains = new[] { new { attainedLevel = 3, method = "application-roll", rawInput = (int?)null } } };
            using var cancelPreview = await client.PostAsJsonAsync($"{route}/gains/preview", cancelIntent, TestContext.CancellationToken);
            cancelPreview.StatusCode.Should().Be(HttpStatusCode.OK, await cancelPreview.Content.ReadAsStringAsync(TestContext.CancellationToken));
            using var cancelled = await client.PostAsJsonAsync($"{route}/operations/{cancelOperation}/cancel",
                new { expectedRevision = 6, expectedContent = AuthoredTestPackExtensions.Content }, TestContext.CancellationToken);
            cancelled.StatusCode.Should().Be(HttpStatusCode.OK, await cancelled.Content.ReadAsStringAsync(TestContext.CancellationToken));
            using var afterCancel = await client.GetAsync($"{route}/build", TestContext.CancellationToken);
            using var afterCancelJson = JsonDocument.Parse(await afterCancel.Content.ReadAsStringAsync(TestContext.CancellationToken));
            afterCancelJson.RootElement.GetProperty("revision").GetInt64().Should().Be(6);
        }
    }

    [TestMethod]
    public async Task SharedHost_ValidatesNonemptyManifestAndReopensBothSelectedClasses()
    {
        await using var environment = new IntegrationTestEnvironment();
        var directory = environment.DataDirectory;
        var builder = new IntegrationHostBuilder()
            .WithDriverAssemblies(typeof(Us02bAuthoredHostTests).Assembly)
            .WithTestContext(TestContext)
            .WithTestEnvironment(environment)
            .WithAuthoredProgressionTestPack();
        await builder.WithIsolatedApplicationStorageAsync(directory, TestContext.CancellationToken);
        await using var host = builder.Build();
        var ruleset = host.Services.GetRequiredService<CharacterRulesets>().GetRequired("DND5E5");
        var policy = (IRequiredCompositionContentValidation)ruleset;
        var key = policy.RequiredValidatorFor(AuthoredTestPackExtensions.Content);
        key.Should().NotBeNull();
        key!.ContractVersion.Should().Be(2);
        ((IRequiredContextualCompositionContentValidation)ruleset)
            .RequiredContextualValidatorFor(key.Content).Should().Be(key);
        var evidencePolicy = (IRequiredOperationEvidenceValidation)ruleset;
        evidencePolicy.RequiredOperationEvidenceValidatorFor(key.Content).Should().Be(key);
        evidencePolicy.RequiredOperationEvidenceValidatorFor(
            new("srd-5.2.1-f05", "1.3.0", "srd521:character:default")).Should().BeNull();
        var catalog = host.Services.GetRequiredService<CharacterContentCatalog>();
        catalog.GetContentPackDocument(key.Content).RawPackSha256.Should().Be(AuthoredTestPackExtensions.ExpectedSha256);
        var validator = host.Services.GetRequiredService<IPersistedCompositionContentValidatorResolver>()
            .ResolveRequired(key, typeof(CharacterComposition));
        validator.Should().BeOfType<AuthoredAdvancementCapabilityProvider>();
        validator.Should().BeAssignableTo<IOperationEvidenceCompositionValidator>();
        validator.ValidatedRawPackSha256.Should().Be(AuthoredTestPackExtensions.ExpectedSha256);

        using var client = host.CreateClient();
        var owner = host.Services.GetRequiredService<ICurrentUser>().UserId!.Value;
        using (var missing = await client.GetAsync($"/api/characters/{Guid.NewGuid()}/build/capabilities",
            TestContext.CancellationToken))
        {
            missing.StatusCode.Should().Be(HttpStatusCode.NotFound);
            missing.Headers.CacheControl!.NoStore.Should().BeTrue();
        }
        using (var retiredCreate = await client.PostAsJsonAsync("/api/characters", new
        {
            name = "F05", rulesetId = "DND5E5", packId = "srd-5.2.1-f05",
            packVersion = "1.3.0", characterElementId = "srd521:character:default"
        }, TestContext.CancellationToken))
        {
            retiredCreate.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        }
        foreach (var (classId, expected) in new[]
        {
            ("test:class:aurora", 9), ("test:class:umbra", 11)
        })
        {
            using var create = await client.PostAsJsonAsync("/api/characters", new
            {
                name = "Synthetic " + classId, rulesetId = "DND5E5",
                packId = key.PackId, packVersion = key.PackVersion, characterElementId = key.CharacterElementId
            }, TestContext.CancellationToken);
            create.StatusCode.Should().Be(HttpStatusCode.Created, await create.Content.ReadAsStringAsync(TestContext.CancellationToken));
            using var created = JsonDocument.Parse(await create.Content.ReadAsStringAsync(TestContext.CancellationToken));
            var id = created.RootElement.GetProperty("id").GetGuid();
            using (var discovery = await client.GetAsync($"/api/characters/{id}/build/capabilities",
                TestContext.CancellationToken))
            {
                discovery.StatusCode.Should().Be(HttpStatusCode.OK);
                discovery.Headers.CacheControl!.NoStore.Should().BeTrue();
                using var json = JsonDocument.Parse(await discovery.Content.ReadAsStringAsync(TestContext.CancellationToken));
                json.RootElement.GetProperty("revision").GetInt64().Should().Be(0);
                json.RootElement.GetProperty("content").GetProperty("packId").GetString().Should().Be(key.PackId);
                var capability = json.RootElement.GetProperty("capabilities").EnumerateArray().Single();
                capability.GetProperty("id").GetString().Should().Be("dnd5e5.authored-advancement");
                capability.GetProperty("version").GetInt32().Should().Be(1);
            }
            using var generation = await client.PostAsJsonAsync($"/api/characters/{id}/ability-generation",
                new { expectedRevision = 0, operationId = Guid.NewGuid(), method = "physical-dice", confirmReplacement = true },
                TestContext.CancellationToken);
            generation.StatusCode.Should().Be(HttpStatusCode.OK, await generation.Content.ReadAsStringAsync(TestContext.CancellationToken));
            using var scores = await client.PostAsJsonAsync($"/api/characters/{id}/ability-scores",
                new { expectedRevision = 1, operationId = Guid.NewGuid(), inputs = new { constitution = 8, intelligence = 16 } },
                TestContext.CancellationToken);
            scores.StatusCode.Should().Be(HttpStatusCode.OK, await scores.Content.ReadAsStringAsync(TestContext.CancellationToken));
            using var choice = await client.PostAsJsonAsync($"/api/characters/{id}/choices",
                new { expectedRevision = 2, operationId = Guid.NewGuid(), selectionId = "test:character:authored/class", answers = new[] { classId } },
                TestContext.CancellationToken);
            choice.StatusCode.Should().Be(HttpStatusCode.OK, await choice.Content.ReadAsStringAsync(TestContext.CancellationToken));

            using var scope = host.Services.CreateScope();
            var reopened = await scope.ServiceProvider.GetRequiredService<ICharacterBuildStore>()
                .GetAsync(id, owner, TestContext.CancellationToken);
            reopened.Should().NotBeNull();
            (await scope.ServiceProvider.GetRequiredService<ICharacterBuildStore>()
                .GetAsync(id, Guid.NewGuid(), TestContext.CancellationToken)).Should().BeNull();
            var facts = ((CharacterComposition)reopened!.Build!.Composition).Facts!.AuthoredAdvancement!;
            facts.Entries.Should().ContainSingle(entry => entry.Active && entry.ClassElementId == classId);
            facts.Gains.Should().ContainSingle(gain => gain.Kind == "automatic-starting"
                && gain.RawInput == null && gain.AcceptedBase == expected);
            validator.ValidatePersistedComposition(reopened.Build.Composition);
            var provider = (AuthoredAdvancementCapabilityProvider)validator;
            var entry = facts.Entries.Single();
            var fixedValue = classId == "test:class:aurora" ? 6 : 5;
            var command = new AuthoredLevelCommand(entry.EntryId, 3,
                [new(2, "fixed", fixedValue), new(3, "physical-roll", 1)]);
            var candidate = provider.Apply(reopened.Build.Composition, command);
            var context = new CompositionEditContext(CompositionEditKind.CapabilityEdit, null,
                EditAcceptanceCandidate.Create(Guid.NewGuid(), 3));
            var leveled = provider.Reconcile(reopened.Build.Composition, candidate, context);
            var levelFacts = ((CharacterComposition)leveled).Facts!.AuthoredAdvancement!;
            levelFacts.Gains.Should().HaveCount(3);
            levelFacts.Gains.Should().OnlyContain(gain => gain.State == "accepted");
            var lowered = provider.Reconcile(leveled,
                provider.Apply(leveled, new AuthoredLevelCommand(entry.EntryId, 1, [])), context);
            var restored = provider.Reconcile(lowered,
                provider.Apply(lowered, new AuthoredLevelCommand(entry.EntryId, 3, [])), context);
            ((CharacterComposition)restored).Facts!.AuthoredAdvancement!.Gains.Should().Equal(levelFacts.Gains);
            provider.Invoking(value => value.Apply(leveled, new AuthoredLevelCommand(entry.EntryId, 4, [])))
                .Should().Throw<ArgumentException>();
            var forgedFacts = ((CharacterComposition)leveled).Facts!;
            var forgedGains = levelFacts.Gains.Select(gain => gain.AttainedLevel == 2
                ? gain with { RawInput = 1 } : gain).ToArray();
            var forged = new CharacterComposition(((CharacterComposition)leveled).Build,
                forgedFacts with { AuthoredAdvancement = new(1, levelFacts.Entries, forgedGains) });
            provider.Invoking(value => value.ValidatePersistedComposition(forged))
                .Should().Throw<InvalidSavedBuildCompositionException>();
            provider.Invoking(value => value.Reconcile(leveled, forged, context))
                .Should().Throw<InvalidOperationException>();
            var edits = scope.ServiceProvider.GetRequiredService<ICharacterCapabilityEditCoordinator>();
            var roller = new CountingRoller();
            var fabricatedIntent = new AuthoredHitPointPreviewPayload.RequestIntent(Guid.NewGuid(), 3, key.Content,
                entry.EntryId, 2, [new(2, "application-roll", null)]);
            var fabricationContext = CharacterCompositionValidationContext.Persisted(id, owner, "DND5E5",
                key.Content, 3, AuthoredTestPackExtensions.ExpectedSha256);
            var fabricated = provider.PrepareLevelPreview(reopened.Build.Composition, fabricationContext,
                fabricatedIntent, new CountingRoller());
            var directRequest = new TestCapabilityRequest(fabricatedIntent.OperationId, 3, key.Content);
            Func<Task> directInjection = async () => await edits.EditLogicalOperationAsync(
                id, directRequest, "dnd-authored-advancement-level-edit:v1", fabricatedIntent,
                fabricated, TestContext.CancellationToken);
            await directInjection.Should().ThrowAsync<InvalidCharacterStateException>();
            (await scope.ServiceProvider.GetRequiredService<ICharacterEditStore>()
                .ReadAsync(id, owner, TestContext.CancellationToken))!.Revision.Should().Be(3);

            var uncertainIntent = new AuthoredHitPointPreviewPayload.RequestIntent(Guid.NewGuid(), 3, key.Content,
                entry.EntryId, 2, [new(2, "application-roll", null)]);
            var uncertainOperation = new CharacterEditOperationRequest(uncertainIntent.OperationId,
                "dnd-authored-advancement-level-edit:v1", key.Content, 3,
                CharacterOperationFingerprint.Create(id, "dnd-authored-advancement-level-edit:v1",
                    key.Content, 3, uncertainIntent));
            var uncertainRoller = new CountingRoller();
            Task<string> GenerateUncertain(CancellationToken _)
            {
                return Task.FromResult(provider.PrepareLevelPreview(reopened.Build.Composition, fabricationContext,
                    uncertainIntent, uncertainRoller).Serialize());
            }
            var dbOptions = new DbContextOptionsBuilder<CharactersContext>()
                .UseSqlite($"Data Source={Path.Combine(directory, "characters.db")};Pooling=False").Options;
            var failingStore = new CharacterEditStore(new AmbiguousAuthoredFactory(dbOptions),
                scope.ServiceProvider.GetRequiredService<CharacterRulesets>(),
                scope.ServiceProvider.GetRequiredService<IPersistedCompositionContentValidatorResolver>(),
                NullLogger<CharacterEditStore>.Instance);
            Func<Task> uncertain = async () => await failingStore.PreparePreviewAsync(id, owner, uncertainOperation,
                GenerateUncertain, TestContext.CancellationToken);
            var unknown = (await uncertain.Should().ThrowAsync<CharacterOperationOutcomeUnknownException>()).Which;
            var causes = unknown.InnerException.Should().BeOfType<AggregateException>().Which.InnerExceptions;
            causes.Should().ContainSingle(cause => cause.Message == "authored commit acknowledgement lost");
            causes.Should().ContainSingle(cause => cause.Message == "authored receipt lookup unavailable");
            uncertainRoller.Calls.Should().Be(1);
            var recovered = await scope.ServiceProvider.GetRequiredService<ICharacterEditStore>()
                .PreparePreviewAsync(id, owner, uncertainOperation, GenerateUncertain, TestContext.CancellationToken);
            recovered.Should().BeOfType<CharacterPreviewOperation>().Which.LifecycleState
                .Should().Be(CharacterEditOperationLifecycle.PreviewReady);
            uncertainRoller.Calls.Should().Be(1);

            var intent = new AuthoredHitPointPreviewPayload.RequestIntent(Guid.NewGuid(), 3, key.Content,
                entry.EntryId, 2, [new(2, "application-roll", null)]);
            var operation = new CharacterEditOperationRequest(intent.OperationId,
                "dnd-authored-advancement-level-edit:v1", key.Content, 3,
                CharacterOperationFingerprint.Create(id, "dnd-authored-advancement-level-edit:v1",
                    key.Content, 3, intent));
            Task<string> Generate(CharacterEditState state, CancellationToken _)
            {
                var validation = CharacterCompositionValidationContext.Persisted(id, owner, "DND5E5",
                    key.Content, state.Revision, AuthoredTestPackExtensions.ExpectedSha256);
                return Task.FromResult(provider.PrepareLevelPreview(state.Character.Build!.Composition,
                    validation, intent, roller).Serialize());
            }
            var prepared = await edits.PreparePreviewAsync(id, operation, Generate, TestContext.CancellationToken);
            prepared.Should().NotBeNull();
            var saved = prepared!.Operation.Should().BeOfType<CharacterPreviewOperation>().Which;
            var replay = await edits.PreparePreviewAsync(id, operation, Generate, TestContext.CancellationToken);
            replay!.Operation.Should().BeOfType<CharacterPreviewOperation>()
                .Which.CapabilityPayload.Should().Be(saved.CapabilityPayload);
            roller.Calls.Should().Be(1);
            var rules = scope.ServiceProvider.GetRequiredService<ICharacterBuildPolicyResolver>()
                .ValidatePinnedState("DND5E5", key.Content, reopened.Build.Composition);
            var rollbackStore = new CharacterEditStore(new ConfirmationFailureFactory(dbOptions),
                scope.ServiceProvider.GetRequiredService<CharacterRulesets>(),
                scope.ServiceProvider.GetRequiredService<IPersistedCompositionContentValidatorResolver>(),
                NullLogger<CharacterEditStore>.Instance);
            Func<Task> interruptedConfirmation = async () => await rollbackStore.ConfirmPreviewAsync(
                reopened, owner, operation, (character, raw, acceptance, _) =>
                {
                    character.EnsureNavigation("concept", acceptance);
                    character.ApplyCompositionEdit(rules, provider, AuthoredHitPointPreviewPayload.Deserialize(raw),
                        acceptance, provider);
                    return Task.FromResult(character);
                }, TestContext.CancellationToken);
            await interruptedConfirmation.Should().ThrowAsync<IOException>()
                .WithMessage("authored receipt acceptance failed");
            var afterRollback = await scope.ServiceProvider.GetRequiredService<ICharacterEditStore>()
                .ReadAsync(id, owner, TestContext.CancellationToken);
            afterRollback!.Revision.Should().Be(3);
            ((CharacterComposition)afterRollback.Character.Build!.Composition).Facts!.AuthoredAdvancement!.Gains
                .Should().ContainSingle();
            (await scope.ServiceProvider.GetRequiredService<ICharacterEditStore>()
                .FindOperationAsync(id, owner, intent.OperationId, TestContext.CancellationToken))!
                .Should().BeOfType<CharacterPreviewOperation>().Which.LifecycleState
                .Should().Be(CharacterEditOperationLifecycle.PreviewReady);
            var applied = 0;
            Task<CharacterCapabilityOperationResult?> Confirm()
            {
                return edits.ConfirmPreviewAsync(id, operation,
                (character, raw, acceptance, _) =>
                {
                    applied++;
                    character.EnsureNavigation("concept", acceptance);
                    character.ApplyCompositionEdit(rules, provider, AuthoredHitPointPreviewPayload.Deserialize(raw),
                        acceptance, provider);
                    return Task.FromResult(character);
                }, TestContext.CancellationToken);
            }
            var confirmed = await Confirm();
            confirmed!.Operation.Should().BeOfType<CharacterAcceptedOperationReceipt>()
                .Which.AcceptedRevision.Should().Be(4);
            (await Confirm())!.Operation.Should().BeOfType<CharacterAcceptedOperationReceipt>();
            applied.Should().Be(1);
            roller.Calls.Should().Be(1);
            var afterConfirmed = await scope.ServiceProvider.GetRequiredService<ICharacterEditStore>()
                .ReadAsync(id, owner, TestContext.CancellationToken);
            afterConfirmed!.Revision.Should().Be(4);
            var gain = ((CharacterComposition)afterConfirmed.Character.Build!.Composition)
                .Facts!.AuthoredAdvancement!.Gains.Single(value => value.AttainedLevel == 2);
            gain.GainId.Should().Be(AuthoredHitPointPreviewPayload.Deserialize(saved.CapabilityPayload).Gains.Single().GainId);
            gain.RawInput.Should().Be(7);
            gain.RollOperationId.Should().Be(intent.OperationId);
            var downRequest = new TestCapabilityRequest(Guid.NewGuid(), 4, key.Content);
            (await edits.EditLogicalOperationAsync(id, downRequest, "dnd-authored-advancement-level-edit:v1",
                new { entry.EntryId, targetLevel = 1 }, new AuthoredLevelCommand(entry.EntryId, 1, []),
                TestContext.CancellationToken))!.State.Revision.Should().Be(5);
            var upRequest = new TestCapabilityRequest(Guid.NewGuid(), 5, key.Content);
            (await edits.EditLogicalOperationAsync(id, upRequest, "dnd-authored-advancement-level-edit:v1",
                new { entry.EntryId, targetLevel = 2 }, new AuthoredLevelCommand(entry.EntryId, 2, []),
                TestContext.CancellationToken))!.State.Revision.Should().Be(6);
            var restoredGain = ((CharacterComposition)(await scope.ServiceProvider.GetRequiredService<ICharacterEditStore>()
                .ReadAsync(id, owner, TestContext.CancellationToken))!.Character.Build!.Composition)
                .Facts!.AuthoredAdvancement!.Gains.Single(value => value.AttainedLevel == 2);
            restoredGain.Should().Be(gain);
            roller.Calls.Should().Be(1);
            await using var persistence = await scope.ServiceProvider
                .GetRequiredService<IDbContextFactory<CharactersContext>>()
                .CreateDbContextAsync(TestContext.CancellationToken);
            var marker = await persistence.Database.SqlQuery<long>(
                $"SELECT retained_as_evidence AS Value FROM character_edit_operations WHERE operation_id = {intent.OperationId}")
                .SingleAsync(TestContext.CancellationToken);
            marker.Should().Be(1);
            // Corrupt only the isolated test database.
            Func<Task> corruptReopen = async () => await scope.ServiceProvider.GetRequiredService<ICharacterEditStore>()
                .ReadAsync(id, owner, TestContext.CancellationToken);
            var characterId = new CharacterId(id);
            var originalComposition = await persistence.Set<CharacterBuildRecord>().AsNoTracking()
                .Where(record => record.CharacterId == characterId)
                .Select(record => record.Composition).SingleAsync(TestContext.CancellationToken);
            var persistedComposition = (CharacterComposition)(await scope.ServiceProvider.GetRequiredService<ICharacterEditStore>()
                .ReadAsync(id, owner, TestContext.CancellationToken))!.Character.Build!.Composition;
            var persistedFacts = persistedComposition.Facts!;
            var persistedAdvancement = persistedFacts.AuthoredAdvancement!;
            var alteredGain = restoredGain with
            {
                RawInput = 6,
                AcceptedBase = classId == "test:class:aurora" ? 5 : 9
            };
            var alteredComposition = new CharacterComposition(persistedComposition.Build, persistedFacts with
            {
                AuthoredAdvancement = new(1, persistedAdvancement.Entries,
                    persistedAdvancement.Gains.Select(item => item.GainId == alteredGain.GainId ? alteredGain : item).ToArray())
            });
            var alteredJson = JsonSerializer.Serialize(alteredComposition);
            await persistence.Database.ExecuteSqlAsync(
                $"UPDATE character_build SET composition = {alteredJson} WHERE character_id = {id}",
                TestContext.CancellationToken);
            await corruptReopen.Should().ThrowAsync<InvalidCharacterStateException>();
            using (var rejectedProjection = await client.GetAsync($"/api/characters/{id}/build", TestContext.CancellationToken))
            {
                rejectedProjection.StatusCode.Should().NotBe(HttpStatusCode.OK);
            }
            await persistence.Database.ExecuteSqlAsync(
                $"UPDATE character_build SET composition = {originalComposition} WHERE character_id = {id}",
                TestContext.CancellationToken);
            (await scope.ServiceProvider.GetRequiredService<ICharacterEditStore>()
                .ReadAsync(id, owner, TestContext.CancellationToken))!.Revision.Should().Be(6);
            await persistence.Database.ExecuteSqlAsync(
                $"UPDATE character_edit_operations SET retained_as_evidence = 0 WHERE operation_id = {intent.OperationId}",
                TestContext.CancellationToken);
            await corruptReopen.Should().ThrowAsync<InvalidCharacterStateException>();
            await persistence.Database.ExecuteSqlAsync(
                $"UPDATE character_edit_operations SET retained_as_evidence = 1, fingerprint = {new string('A', 64)} WHERE operation_id = {intent.OperationId}",
                TestContext.CancellationToken);
            await corruptReopen.Should().ThrowAsync<InvalidCharacterStateException>();
            await persistence.Database.ExecuteSqlAsync(
                $"UPDATE character_edit_operations SET fingerprint = {operation.Fingerprint} WHERE operation_id = {intent.OperationId}",
                TestContext.CancellationToken);
            // A recomputed digest must not make a different raw result
            // consistent with the retained gain.
            var originalPayload = AuthoredHitPointPreviewPayload.Deserialize(saved.CapabilityPayload);
            var changedPayload = (originalPayload with
            {
                Gains = [originalPayload.Gains.Single() with { RawInput = 6 }]
            }).Serialize();
            await persistence.Database.ExecuteSqlAsync(
                $"UPDATE character_edit_operations SET capability_payload = {changedPayload}, capability_payload_digest = {CharacterOperationPayload.Digest(changedPayload)} WHERE operation_id = {intent.OperationId}",
                TestContext.CancellationToken);
            await corruptReopen.Should().ThrowAsync<InvalidCharacterStateException>();
            await persistence.Database.ExecuteSqlAsync(
                $"UPDATE character_edit_operations SET capability_payload = {saved.CapabilityPayload + " "} WHERE operation_id = {intent.OperationId}",
                TestContext.CancellationToken);
            await corruptReopen.Should().ThrowAsync<InvalidCharacterStateException>();
        }
        await host.DisposeAsync();
        await environment.DisposeAsync();
        Directory.Exists(directory).Should().BeFalse();
    }

    private sealed class CountingRoller : IHitPointDieRoller
    {
        public int Calls { get; private set; }

        public int Roll(int dieSize)
        {
            Calls++;
            return Math.Min(7, dieSize);
        }
    }

    private sealed class AmbiguousAuthoredFactory(DbContextOptions<CharactersContext> options)
        : IDbContextFactory<CharactersContext>
    {
        private int _created;

        public CharactersContext CreateDbContext()
        {
            var count = Interlocked.Increment(ref _created);
            var builder = new DbContextOptionsBuilder<CharactersContext>(options);
            if (count == 2) { builder.AddInterceptors(new LostAuthoredCommit()); }
            if (count == 3) { builder.AddInterceptors(new FailedAuthoredLookup()); }
            return new CharactersContext(builder.Options);
        }
    }

    private sealed class LostAuthoredCommit : DbTransactionInterceptor
    {
        public override Task TransactionCommittedAsync(DbTransaction transaction, TransactionEndEventData eventData,
            CancellationToken cancellationToken = default)
        {
            throw new IOException("authored commit acknowledgement lost");
        }
    }

    private sealed class FailedAuthoredLookup : DbCommandInterceptor
    {
        public override ValueTask<InterceptionResult<DbDataReader>> ReaderExecutingAsync(
            DbCommand command, CommandEventData eventData, InterceptionResult<DbDataReader> result,
            CancellationToken cancellationToken = default)
        {
            throw new IOException("authored receipt lookup unavailable");
        }
    }

    private sealed class ConfirmationFailureFactory(DbContextOptions<CharactersContext> options)
        : IDbContextFactory<CharactersContext>
    {
        public CharactersContext CreateDbContext()
        {
            var builder = new DbContextOptionsBuilder<CharactersContext>(options);
            builder.AddInterceptors(new FailedReceiptAcceptance());
            return new CharactersContext(builder.Options);
        }
    }

    private sealed class FailedReceiptAcceptance : DbCommandInterceptor
    {
        public override ValueTask<InterceptionResult<int>> NonQueryExecutingAsync(
            DbCommand command, CommandEventData eventData, InterceptionResult<int> result,
            CancellationToken cancellationToken = default)
        {
            if (command.CommandText.Contains("UPDATE", StringComparison.OrdinalIgnoreCase)
                && command.CommandText.Contains("character_edit_operations", StringComparison.OrdinalIgnoreCase))
            {
                throw new IOException("authored receipt acceptance failed");
            }
            return ValueTask.FromResult(result);
        }
    }

    private sealed record TestCapabilityRequest(Guid OperationId, long ExpectedRevision,
        CharacterContentBinding ExpectedContent) : ICharacterCapabilityEditRequest;
}
