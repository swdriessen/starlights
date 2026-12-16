using System.Net;
using System.Net.Http.Json;
using Starlights.Integration.Authentication;
using Starlights.Integration.Drivers.Characters.Manage;
using Starlights.Integration.Extensions;
using Starlights.Modules.Characters.Endpoints.Building;
using Starlights.Modules.Characters.Endpoints.Characters.CreateCharacter;

namespace Starlights.Integration.Harness.Tests;

[TestClass]
public sealed class CharacterCreationDriverTests(TestContext testContext)
{
    private IntegrationHost _host = null!;
    private CharacterCreationDriver _driver = null!;

    [TestInitialize]
    public void Initialize()
    {
        _host = new IntegrationHostBuilder()
            .WithDriver<CharacterCreationDriver>()
            .WithTestContext(testContext)
            .Build();
        _driver = _host.GetDriver<CharacterCreationDriver>();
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
    [DataRow(false)]
    [DataRow(true)]
    public async Task Create_ValidResponse_RemembersIdAndDisposesResponse(bool useName)
    {
        // arrange
        var id = Guid.NewGuid();
        var content = new TrackingContent($"{{\"id\":\"{id}\"}}");
        using var browser = CreateBrowser(HttpStatusCode.Created, content);
        var context = _host.GetDriver<CharacterCreationDriverContext>();
        context.LastCreatedCharacterId = Guid.NewGuid();

        // act
        var result = useName
            ? await _driver.Create(browser, "Created Character")
            : await _driver.Create(browser, new CreateCharacterRequest());

        // assert
        Assert.AreEqual(id, result);
        Assert.AreEqual(id, context.LastCreatedCharacterId);
        Assert.IsTrue(content.IsDisposed);
    }

    [TestMethod]
    [DataRow(HttpStatusCode.BadRequest)]
    [DataRow(HttpStatusCode.OK)]
    public async Task Create_UnexpectedStatus_ReportsStatusAndBody(HttpStatusCode status)
    {
        // arrange
        var content = new TrackingContent("creation problem");
        using var browser = CreateBrowser(status, content);
        var context = _host.GetDriver<CharacterCreationDriverContext>();
        var previousId = Guid.NewGuid();
        context.LastCreatedCharacterId = previousId;

        // act
        var exception = await Assert.ThrowsExactlyAsync<HttpRequestException>(
            () => _driver.Create(browser, new CreateCharacterRequest()));

        // assert
        Assert.AreEqual(status, exception.StatusCode);
        Assert.Contains(((int)status).ToString(), exception.Message);
        Assert.Contains("creation problem", exception.Message);
        Assert.IsTrue(content.IsDisposed);
        Assert.AreEqual(previousId, context.LastCreatedCharacterId);
    }

    [TestMethod]
    [DataRow("null")]
    [DataRow("{}")]
    [DataRow("{\"id\":\"00000000-0000-0000-0000-000000000000\"}")]
    [DataRow("{\"id\":\"not-a-guid\"}")]
    [DataRow("{")]
    public async Task Create_InvalidResponse_FailsInsteadOfReturningAnId(string body)
    {
        // arrange
        var content = new TrackingContent(body);
        using var browser = CreateBrowser(HttpStatusCode.Created, content);
        var context = _host.GetDriver<CharacterCreationDriverContext>();
        var previousId = Guid.NewGuid();
        context.LastCreatedCharacterId = previousId;

        // act
        var exception = await Assert.ThrowsExactlyAsync<InvalidOperationException>(
            () => _driver.Create(browser, new CreateCharacterRequest()));

        // assert
        Assert.Contains("Character creation", exception.Message);
        Assert.IsTrue(content.IsDisposed);
        Assert.AreEqual(previousId, context.LastCreatedCharacterId);
    }

    [TestMethod]
    [DataRow(HttpStatusCode.BadRequest)]
    [DataRow(HttpStatusCode.Created)]
    public async Task CreateRaw_Response_RemainsUnvalidatedAndCallerOwned(HttpStatusCode status)
    {
        // arrange
        var content = new TrackingContent("invalid request");
        using var browser = CreateBrowser(status, content);
        var context = _host.GetDriver<CharacterCreationDriverContext>();
        var previousId = Guid.NewGuid();
        context.LastCreatedCharacterId = previousId;

        // act
        var response = await _driver.CreateRaw(browser, new CreateCharacterRequest());

        // assert
        using (response)
        {
            Assert.AreEqual(status, response.StatusCode);
            Assert.AreEqual("invalid request", await response.Content.ReadAsStringAsync(testContext.CancellationToken));
            Assert.IsFalse(content.IsDisposed);
        }
        Assert.IsTrue(content.IsDisposed);
        Assert.AreEqual(previousId, context.LastCreatedCharacterId);
    }

    [TestMethod]
    public async Task GetCharacter_ValidResponse_ReturnsCharacterAndDisposesResponse()
    {
        // arrange
        var id = Guid.NewGuid();
        var content = new TrackingContent(
            "{\"character\":{\"characterId\":\"" + id + "\",\"name\":\"Default Character\"}}");
        using var browser = CreateGetBrowser(HttpStatusCode.OK, content);

        // act
        var result = await _driver.GetCharacter(browser, id);

        // assert
        Assert.AreEqual(id, result.CharacterId);
        Assert.AreEqual("Default Character", result.Name);
        Assert.IsTrue(content.IsDisposed);
    }

    [TestMethod]
    [DataRow(HttpStatusCode.NotFound)]
    [DataRow(HttpStatusCode.Unauthorized)]
    public async Task GetCharacter_UnexpectedStatus_ReportsStatusAndBody(HttpStatusCode status)
    {
        // arrange
        var content = new TrackingContent("retrieval problem");
        using var browser = CreateGetBrowser(status, content);

        // act
        var exception = await Assert.ThrowsExactlyAsync<HttpRequestException>(
            () => _driver.GetCharacter(browser, Guid.NewGuid()));

        // assert
        Assert.AreEqual(status, exception.StatusCode);
        Assert.Contains(((int)status).ToString(), exception.Message);
        Assert.Contains("retrieval problem", exception.Message);
        Assert.IsTrue(content.IsDisposed);
    }

    [TestMethod]
    [DataRow("null")]
    [DataRow("{}")]
    [DataRow("{\"character\":null}")]
    [DataRow("{")]
    public async Task GetCharacter_InvalidResponse_FailsInsteadOfReturningDetails(string body)
    {
        // arrange
        var content = new TrackingContent(body);
        using var browser = CreateGetBrowser(HttpStatusCode.OK, content);

        // act
        var exception = await Assert.ThrowsExactlyAsync<InvalidOperationException>(
            () => _driver.GetCharacter(browser, Guid.NewGuid()));

        // assert
        Assert.Contains("Character retrieval", exception.Message);
        Assert.IsTrue(content.IsDisposed);
    }

    [TestMethod]
    public async Task GetCharacter_DifferentCharacterId_Fails()
    {
        // arrange
        var requestedId = Guid.NewGuid();
        var returnedId = Guid.NewGuid();
        var content = new TrackingContent(
            "{\"character\":{\"characterId\":\"" + returnedId + "\",\"name\":\"Different Character\"}}");
        using var browser = CreateGetBrowser(HttpStatusCode.OK, content);

        // act
        var exception = await Assert.ThrowsExactlyAsync<InvalidOperationException>(
            () => _driver.GetCharacter(browser, requestedId));

        // assert
        Assert.Contains(requestedId.ToString(), exception.Message);
        Assert.Contains(returnedId.ToString(), exception.Message);
        Assert.IsTrue(content.IsDisposed);
    }

    [TestMethod]
    public async Task GetCharacterRaw_FailureResponse_RemainsAvailableUntilCallerDisposesIt()
    {
        // arrange
        var content = new TrackingContent("not found");
        using var browser = CreateGetBrowser(HttpStatusCode.NotFound, content);

        // act
        var response = await _driver.GetCharacterRaw(browser, Guid.NewGuid());

        // assert
        using (response)
        {
            Assert.AreEqual(HttpStatusCode.NotFound, response.StatusCode);
            Assert.AreEqual("not found", await response.Content.ReadAsStringAsync(testContext.CancellationToken));
            Assert.IsFalse(content.IsDisposed);
        }
        Assert.IsTrue(content.IsDisposed);
    }

    [TestMethod]
    public async Task GetCharacters_MultiplePages_ReturnsAllSummariesAndDisposesResponses()
    {
        // arrange
        var firstId = Guid.NewGuid();
        var secondId = Guid.NewGuid();
        var first = new TrackingContent($"{{\"characters\":[{{\"characterId\":\"{firstId}\",\"name\":\"First\"}}],\"nextOffset\":50}}");
        var second = new TrackingContent($"{{\"characters\":[{{\"characterId\":\"{secondId}\",\"name\":\"Second\"}}],\"nextOffset\":null}}");
        var handler = new CharacterCollectionHandler((HttpStatusCode.OK, first), (HttpStatusCode.OK, second));
        using var browser = new HttpClient(handler) { BaseAddress = new Uri("https://localhost") };

        // act
        var characters = await _driver.GetCharacters(browser);

        // assert
        Assert.AreSequenceEqual(new[] { firstId, secondId }, characters.Select(character => character.CharacterId));
        Assert.AreSequenceEqual(new[] { "?offset=0", "?offset=50" }, handler.Queries);
        Assert.IsTrue(first.IsDisposed);
        Assert.IsTrue(second.IsDisposed);
    }

    [TestMethod]
    public async Task GetCharacters_EmptyCollection_ReturnsEmpty()
    {
        // arrange
        var content = new TrackingContent("{\"characters\":[],\"nextOffset\":null}");
        using var browser = new HttpClient(new CharacterCollectionHandler((HttpStatusCode.OK, content)))
        {
            BaseAddress = new Uri("https://localhost")
        };

        // act
        var characters = await _driver.GetCharacters(browser);

        // assert
        Assert.IsEmpty(characters);
        Assert.IsTrue(content.IsDisposed);
    }

    [TestMethod]
    [DataRow("null")]
    [DataRow("{}")]
    [DataRow("{\"characters\":[]}")]
    [DataRow("{\"characters\":null,\"nextOffset\":null}")]
    [DataRow("{\"characters\":[],\"nextOffset\":0}")]
    [DataRow("{\"characters\":[null],\"nextOffset\":null}")]
    [DataRow("{\"characters\":[{\"characterId\":\"00000000-0000-0000-0000-000000000000\",\"name\":\"Invalid\"}],\"nextOffset\":null}")]
    [DataRow("{\"characters\":[{\"characterId\":\"00000000-0000-0000-0000-000000000001\",\"name\":\" \"}],\"nextOffset\":null}")]
    [DataRow("{")]
    public async Task GetCharacters_InvalidResponse_FailsAndDisposesResponse(string body)
    {
        // arrange
        var content = new TrackingContent(body);
        using var browser = new HttpClient(new CharacterCollectionHandler((HttpStatusCode.OK, content)))
        {
            BaseAddress = new Uri("https://localhost")
        };

        // act
        var exception = await Assert.ThrowsExactlyAsync<InvalidOperationException>(() => _driver.GetCharacters(browser));

        // assert
        Assert.Contains("Character collection", exception.Message);
        Assert.IsTrue(content.IsDisposed);
    }

    [TestMethod]
    public async Task GetCharacters_UnexpectedStatus_ReportsStatusAndBody()
    {
        // arrange
        var content = new TrackingContent("collection problem");
        using var browser = new HttpClient(new CharacterCollectionHandler((HttpStatusCode.Unauthorized, content)))
        {
            BaseAddress = new Uri("https://localhost")
        };

        // act
        var exception = await Assert.ThrowsExactlyAsync<HttpRequestException>(() => _driver.GetCharacters(browser));

        // assert
        Assert.AreEqual(HttpStatusCode.Unauthorized, exception.StatusCode);
        Assert.Contains("401", exception.Message);
        Assert.Contains("collection problem", exception.Message);
        Assert.IsTrue(content.IsDisposed);
    }

    [TestMethod]
    [DataRow(HttpStatusCode.Created)]
    [DataRow(HttpStatusCode.BadRequest)]
    public async Task Create_IntegrationTimeoutDuringResponseValidation_Cancels(HttpStatusCode status)
    {
        // arrange
        using var context = new IntegrationTestContext(testContext, TimeSpan.FromMilliseconds(100));
        var previousId = Guid.NewGuid();
        var creationContext = new CharacterCreationDriverContext { LastCreatedCharacterId = previousId };
        var driver = new CharacterCreationDriver(new BrowserRequestHandler(context), context, creationContext);
        using var response = new HttpResponseMessage(status)
        {
            Content = new DelayedBufferContent()
        };
        using var browser = new HttpClient(new CreationHandler(response)) { BaseAddress = new Uri("https://localhost") };

        // act
        var create = driver.Create(browser, new CreateCharacterRequest());

        // assert
        await Assert.ThrowsAsync<OperationCanceledException>(() => create);
        Assert.AreEqual(previousId, creationContext.LastCreatedCharacterId);
    }

    [TestMethod]
    public async Task Create_StandaloneConstructor_RemainsUsable()
    {
        // arrange
        var context = _host.GetDriver<IntegrationTestContext>();
        var driver = new CharacterCreationDriver(new BrowserRequestHandler(context), context);
        var id = Guid.NewGuid();
        using var browser = CreateBrowser(HttpStatusCode.Created, new TrackingContent($"{{\"id\":\"{id}\"}}"));

        // act
        var result = await driver.Create(browser, "Standalone Character");

        // assert
        Assert.AreEqual(id, result);
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public async Task BuildOperations_UnexpectedStatus_ReportStatusAndBodyAndDisposeResponse(bool recordChoice)
    {
        // arrange
        var content = new TrackingContent("build problem");
        using var browser = recordChoice
            ? CreateBrowser(HttpStatusCode.Conflict, content)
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
        var content = new TrackingContent(body == "other-character" ? OtherCharacterBuild() : body);
        using var browser = recordChoice
            ? CreateBrowser(HttpStatusCode.OK, content)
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

    private static string OtherCharacterBuild()
    {
        return $$"""
            {
                "characterId": "{{Guid.NewGuid()}}",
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

    private static HttpClient CreateBrowser(HttpStatusCode status, TrackingContent content)
    {
        return new HttpClient(new CreationHandler(new HttpResponseMessage(status) { Content = content }))
        {
            BaseAddress = new Uri("https://localhost")
        };
    }

    private static HttpClient CreateGetBrowser(HttpStatusCode status, TrackingContent content)
    {
        return new HttpClient(new GetHandler(new HttpResponseMessage(status) { Content = content }))
        {
            BaseAddress = new Uri("https://localhost")
        };
    }

    private sealed class CreationHandler(HttpResponseMessage response) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            if (request.Method == HttpMethod.Get)
            {
                return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
                {
                    Content = JsonContent.Create(new { requestToken = "token", headerName = "X-Test-Antiforgery" })
                });
            }

            return Task.FromResult(response);
        }
    }

    private sealed class GetHandler(HttpResponseMessage response) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Assert.AreEqual(HttpMethod.Get, request.Method);
            Assert.StartsWith("/api/characters/", request.RequestUri?.AbsolutePath);
            return Task.FromResult(response);
        }
    }

    private sealed class CharacterCollectionHandler(params (HttpStatusCode Status, TrackingContent Content)[] responses) : HttpMessageHandler
    {
        private readonly Queue<(HttpStatusCode Status, TrackingContent Content)> _responses = new(responses);

        public List<string> Queries { get; } = [];

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Assert.AreEqual(HttpMethod.Get, request.Method);
            Assert.AreEqual("/api/characters", request.RequestUri?.AbsolutePath);
            Queries.Add(request.RequestUri!.Query);
            var (status, content) = _responses.Dequeue();
            return Task.FromResult(new HttpResponseMessage(status) { Content = content });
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

    private sealed class DelayedBufferContent : HttpContent
    {
        public DelayedBufferContent()
        {
            Headers.ContentType = new System.Net.Http.Headers.MediaTypeHeaderValue("application/json");
        }

        protected override async Task SerializeToStreamAsync(Stream stream, TransportContext? context)
        {
            await stream.WriteAsync(System.Text.Encoding.UTF8.GetBytes($"{{\"id\":\"{Guid.NewGuid()}\"}}"));
            await Task.Delay(300);
        }

        protected override bool TryComputeLength(out long length)
        {
            length = 0;
            return false;
        }
    }
}
