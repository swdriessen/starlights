using System.Net;
using System.Net.Http.Json;
using Starlights.Integration.Drivers.Characters;
using Starlights.Integration.Extensions;
using Starlights.Modules.Characters.Endpoints.Building;

namespace Starlights.Integration.Harness.Tests;

[TestClass]
public sealed class CharacterBuildDriverTests(TestContext testContext)
{
    private IntegrationHost _host = null!;
    private CharacterBuildDriver _driver = null!;

    [TestInitialize]
    public void Initialize()
    {
        _host = new IntegrationHostBuilder().WithStarlightsApplication()
            .WithDriver<CharacterCreationDriver>()
            .WithDriver<CharacterBuildDriver>()
            .WithTestContext(testContext)
            .Build();
        _driver = _host.GetDriver<CharacterBuildDriver>();
    }

    [TestCleanup]
    public async Task Cleanup()
    {
        if (_host is not null)
        {
            await _host.DisposeAsync();
        }
    }

    [TestMethod]
    public async Task GetBuild_NoCurrentCharacter_FailsBeforeSendingARequest()
    {
        // arrange
        using var browser = new HttpClient(new UnexpectedRequestHandler()) { BaseAddress = new Uri("https://localhost") };

        // act
        var exception = await Assert.ThrowsExactlyAsync<InvalidOperationException>(() => _driver.GetBuild(browser));

        // assert
        Assert.Contains("No Character has been created", exception.Message);
    }

    [TestMethod]
    public async Task GetBuild_CurrentCharacter_UsesSharedCreationContext()
    {
        // arrange
        var characterId = Guid.NewGuid();
        var content = new TrackingContent(BuildResponse(characterId));
        using var browser = CreateGetBrowser(HttpStatusCode.OK, content);
        _host.GetDriver<CharactersDriverContext>().LastCreatedCharacterId = characterId;

        // act
        var build = await _driver.GetBuild(browser);

        // assert
        Assert.AreEqual(characterId, build.CharacterId);
        Assert.IsTrue(content.IsDisposed);
    }

    [TestMethod]
    public async Task RecordChoice_ValidResponse_ReturnsBuildAndDisposesResponse()
    {
        // arrange
        var characterId = Guid.NewGuid();
        var content = new TrackingContent(BuildResponse(characterId));
        using var browser = CreatePostBrowser(HttpStatusCode.OK, content);
        var request = new RecordCharacterChoiceRequest(0, Guid.NewGuid(), "character/class", ["fighter"]);

        // act
        var build = await _driver.RecordChoice(browser, characterId, request);

        // assert
        Assert.AreEqual(characterId, build.CharacterId);
        Assert.IsTrue(content.IsDisposed);
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public async Task BuildOperations_UnexpectedStatus_ReportsStatusAndBodyAndDisposesResponse(bool recordChoice)
    {
        // arrange
        var content = new TrackingContent("build problem");
        using var browser = recordChoice
            ? CreatePostBrowser(HttpStatusCode.Conflict, content)
            : CreateGetBrowser(HttpStatusCode.Conflict, content);
        var characterId = Guid.NewGuid();

        // act
        var exception = await Assert.ThrowsExactlyAsync<HttpRequestException>(
            () => InvokeBuildOperation(browser, characterId, recordChoice));

        // assert
        Assert.AreEqual(HttpStatusCode.Conflict, exception.StatusCode);
        Assert.Contains("409", exception.Message);
        Assert.Contains("build problem", exception.Message);
        Assert.IsTrue(content.IsDisposed);
    }

    [TestMethod]
    [DataRow(false, "null")]
    [DataRow(true, "null")]
    [DataRow(false, "{")]
    [DataRow(true, "{")]
    [DataRow(false, "other-character")]
    [DataRow(true, "other-character")]
    public async Task BuildOperations_InvalidResponse_FailInsteadOfReturningBuild(bool recordChoice, string body)
    {
        // arrange
        var content = new TrackingContent(body == "other-character" ? BuildResponse(Guid.NewGuid()) : body);
        using var browser = recordChoice
            ? CreatePostBrowser(HttpStatusCode.OK, content)
            : CreateGetBrowser(HttpStatusCode.OK, content);
        var characterId = Guid.NewGuid();

        // act
        var exception = await Assert.ThrowsExactlyAsync<InvalidOperationException>(
            () => InvokeBuildOperation(browser, characterId, recordChoice));

        // assert
        Assert.Contains("Character", exception.Message);
        if (body == "other-character")
        {
            Assert.Contains($"for requested Character '{characterId}'", exception.Message);
        }
        Assert.IsTrue(content.IsDisposed);
    }

    private Task<CharacterBuildResponse> InvokeBuildOperation(HttpClient browser, Guid characterId, bool recordChoice)
    {
        return recordChoice
            ? _driver.RecordChoice(browser, characterId, new RecordCharacterChoiceRequest(
                0, Guid.NewGuid(), "character/class", ["fighter"]))
            : _driver.GetBuild(browser, characterId);
    }

    private static HttpClient CreateGetBrowser(HttpStatusCode status, TrackingContent content)
    {
        return new HttpClient(new GetHandler(new HttpResponseMessage(status) { Content = content }))
        {
            BaseAddress = new Uri("https://localhost")
        };
    }

    private static HttpClient CreatePostBrowser(HttpStatusCode status, TrackingContent content)
    {
        return new HttpClient(new PostHandler(new HttpResponseMessage(status) { Content = content }))
        {
            BaseAddress = new Uri("https://localhost")
        };
    }

    private static string BuildResponse(Guid characterId)
    {
        return $$"""
            {
                "characterId": "{{characterId}}",
                "content": {
                    "packId": "srd-5.2.1",
                    "packVersion": "0.2.0",
                    "characterElementId": "srd521:character:default"
                },
                "navigation": {
                    "lastStageId": "class",
                    "lastStageStatus": "available",
                    "details": { "concept": null, "appearance": null, "personality": null, "backstory": null }
                },
                "stages": [],
                "sources": [],
                "characterOptionGroups": [],
                "retainedAnswers": [],
                "completionIssues": [],
                "readinessIssues": []
            }
            """;
    }

    private sealed class UnexpectedRequestHandler : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            throw new AssertFailedException("No HTTP request should be sent without a current Character.");
        }
    }

    private sealed class GetHandler(HttpResponseMessage response) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Assert.AreEqual(HttpMethod.Get, request.Method);
            Assert.EndsWith("/build", request.RequestUri?.AbsolutePath);
            return Task.FromResult(response);
        }
    }

    private sealed class PostHandler(HttpResponseMessage response) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            if (request.Method == HttpMethod.Get)
            {
                Assert.AreEqual("/api/identity/antiforgery", request.RequestUri?.AbsolutePath);
                return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
                {
                    Content = JsonContent.Create(new { requestToken = "token", headerName = "X-Test-Antiforgery" })
                });
            }

            Assert.AreEqual(HttpMethod.Post, request.Method);
            Assert.EndsWith("/choices", request.RequestUri?.AbsolutePath);
            return Task.FromResult(response);
        }
    }

    private sealed class TrackingContent(string body) : StringContent(body)
    {
        public bool IsDisposed { get; private set; }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                IsDisposed = true;
            }

            base.Dispose(disposing);
        }
    }
}
