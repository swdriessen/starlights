using System.Net;
using AwesomeAssertions;
using Starlights.Integration.Drivers.Identity;
using Starlights.Integration.Drivers.Rulesets;
using Starlights.Integration.Extensions;

namespace Starlights.Integration.Tests.Rulesets;

[TestClass]
public sealed class RulesetDriverTests : NewIntegrationTestBase
{
    protected override void ConfigureIntegrationHost(IntegrationHostBuilder builder)
    {
        builder.WithRealAuthentication()
            .WithDriver<IdentityDriver>()
            .WithDriver<RulesetDriver>();
    }

    [TestMethod]
    [Timeout(TestConstants.Timeout, CooperativeCancellation = true)]
    public async Task GetRulesets_RealHost_ReturnsAvailableCreationOptions()
    {
        // arrange
        var identity = Host.GetDriver<IdentityDriver>();
        var rulesets = Host.GetDriver<RulesetDriver>();
        await using var session = await identity.OpenSessionAsync();

        // act
        var options = await rulesets.GetRulesets(session.Client);

        // assert
        options.Should().Contain(option =>
            option.RulesetId == "DND5E5" && option.Content.PackId == "srd-5.2.1");
        options.Should().NotContain(option => option.RulesetId == "nonexistent-ruleset");
    }

    [TestMethod]
    public async Task GetRulesetByPackName_MatchingPack_ReturnsCreationOption()
    {
        // arrange
        var content = new TrackingContent("""
            [
              {"rulesetId":"OTHER","name":"Wanted Pack","packName":"Other Pack","content":{"packId":"other","packVersion":"1.0.0","characterElementId":"other:character"}},
              {"rulesetId":"TEST","name":"Character","packName":"Wanted Pack","content":{"packId":"test","packVersion":"1.0.0","characterElementId":"test:character"}}
            ]
            """);
        using var browser = CreateBrowser(HttpStatusCode.OK, content);
        var rulesets = Host.GetDriver<RulesetDriver>();

        // act
        var option = await rulesets.GetRulesetByPackName(browser, "Wanted Pack");

        // assert
        Assert.IsNotNull(option);
        Assert.AreEqual("TEST", option.RulesetId);
        Assert.AreEqual("test", option.Content.PackId);
    }

    [TestMethod]
    [DataRow("Missing Pack")]
    [DataRow("wanted pack")]
    public async Task GetRulesetByPackName_NoExactMatch_ReturnsNull(string packName)
    {
        // arrange
        var content = new TrackingContent("""
            [{"rulesetId":"TEST","name":"Character","packName":"Wanted Pack","content":{"packId":"test","packVersion":"1.0.0","characterElementId":"test:character"}}]
            """);
        using var browser = CreateBrowser(HttpStatusCode.OK, content);
        var rulesets = Host.GetDriver<RulesetDriver>();

        // act
        var option = await rulesets.GetRulesetByPackName(browser, packName);

        // assert
        Assert.IsNull(option);
    }

    [TestMethod]
    public async Task GetRulesetByPackName_MultipleMatches_FailsInsteadOfChoosingOne()
    {
        // arrange
        var content = new TrackingContent("""
            [
              {"rulesetId":"TEST","name":"First","packName":"Wanted Pack","content":{"packId":"test","packVersion":"1.0.0","characterElementId":"test:first"}},
              {"rulesetId":"TEST","name":"Second","packName":"Wanted Pack","content":{"packId":"test","packVersion":"1.0.0","characterElementId":"test:second"}}
            ]
            """);
        using var browser = CreateBrowser(HttpStatusCode.OK, content);
        var rulesets = Host.GetDriver<RulesetDriver>();

        // act and assert
        await Assert.ThrowsExactlyAsync<InvalidOperationException>(
            () => rulesets.GetRulesetByPackName(browser, "Wanted Pack"));
    }

    [TestMethod]
    [DataRow("")]
    [DataRow(" ")]
    public async Task GetRulesetByPackName_InvalidPackName_FailsBeforeRequest(string packName)
    {
        // arrange
        var content = new TrackingContent("[]");
        using var browser = CreateBrowser(HttpStatusCode.OK, content);
        var rulesets = Host.GetDriver<RulesetDriver>();

        // act
        var exception = await Assert.ThrowsExactlyAsync<ArgumentException>(
            () => rulesets.GetRulesetByPackName(browser, packName));

        // assert
        Assert.AreEqual("packName", exception.ParamName);
        Assert.IsFalse(content.IsDisposed);
    }

    [TestMethod]
    public async Task GetRulesetByPackName_RequestFails_PropagatesHttpError()
    {
        // arrange
        var content = new TrackingContent("sign-in required");
        using var browser = CreateBrowser(HttpStatusCode.Unauthorized, content);
        var rulesets = Host.GetDriver<RulesetDriver>();

        // act
        var exception = await Assert.ThrowsExactlyAsync<HttpRequestException>(
            () => rulesets.GetRulesetByPackName(browser, "Wanted Pack"));

        // assert
        Assert.AreEqual(HttpStatusCode.Unauthorized, exception.StatusCode);
        Assert.Contains("sign-in required", exception.Message);
        Assert.IsTrue(content.IsDisposed);
    }

    [TestMethod]
    public async Task GetRulesets_ValidResponse_ReturnsOptionsAndDisposesResponse()
    {
        // arrange
        var content = new TrackingContent("[{\"rulesetId\":\"TEST\",\"name\":\"Character\",\"packName\":\"Test Pack\",\"content\":{\"packId\":\"test\",\"packVersion\":\"1.0.0\",\"characterElementId\":\"test:character\"}}]");
        using var browser = CreateBrowser(HttpStatusCode.OK, content);
        var rulesets = Host.GetDriver<RulesetDriver>();

        // act
        var options = await rulesets.GetRulesets(browser);

        // assert
        var option = Assert.ContainsSingle(options);
        Assert.AreEqual("TEST", option.RulesetId);
        Assert.AreEqual("Character", option.Name);
        Assert.AreEqual("Test Pack", option.PackName);
        Assert.AreEqual("test", option.Content.PackId);
        Assert.AreEqual("1.0.0", option.Content.PackVersion);
        Assert.AreEqual("test:character", option.Content.CharacterElementId);
        Assert.IsTrue(content.IsDisposed);
    }

    [TestMethod]
    public async Task GetRulesets_EmptyResponse_ReturnsEmptyAndDisposesResponse()
    {
        // arrange
        var content = new TrackingContent("[]");
        using var browser = CreateBrowser(HttpStatusCode.OK, content);
        var rulesets = Host.GetDriver<RulesetDriver>();

        // act
        var options = await rulesets.GetRulesets(browser);

        // assert
        Assert.IsEmpty(options);
        Assert.IsTrue(content.IsDisposed);
    }

    [TestMethod]
    [DataRow("null")]
    [DataRow("{}")]
    [DataRow("[null]")]
    [DataRow("[{\"rulesetId\":\"TEST\"}]")]
    [DataRow("[{\"rulesetId\":\"TEST\",\"name\":\"Character\",\"packName\":\"Test Pack\",\"content\":{}}]")]
    [DataRow("{")]
    public async Task GetRulesets_InvalidResponse_FailsAndDisposesResponse(string body)
    {
        // arrange
        var content = new TrackingContent(body);
        using var browser = CreateBrowser(HttpStatusCode.OK, content);
        var rulesets = Host.GetDriver<RulesetDriver>();

        // act
        var exception = await Assert.ThrowsExactlyAsync<InvalidOperationException>(() => rulesets.GetRulesets(browser));

        // assert
        Assert.Contains("Ruleset options", exception.Message);
        Assert.IsTrue(content.IsDisposed);
    }

    [TestMethod]
    public async Task GetRulesets_UnexpectedStatus_ReportsStatusAndBody()
    {
        // arrange
        var content = new TrackingContent("sign-in required");
        using var browser = CreateBrowser(HttpStatusCode.Unauthorized, content);
        var rulesets = Host.GetDriver<RulesetDriver>();

        // act
        var exception = await Assert.ThrowsExactlyAsync<HttpRequestException>(() => rulesets.GetRulesets(browser));

        // assert
        Assert.AreEqual(HttpStatusCode.Unauthorized, exception.StatusCode);
        Assert.Contains("401", exception.Message);
        Assert.Contains("sign-in required", exception.Message);
        Assert.IsTrue(content.IsDisposed);
    }

    [TestMethod]
    public async Task GetRulesets_TestCancellation_CancelsRequest()
    {
        // arrange
        using var context = new IntegrationTestContext(TestContext, TimeSpan.FromSeconds(30));
        var handler = new BlockingHandler();
        using var browser = new HttpClient(handler) { BaseAddress = new Uri("https://localhost") };
        var rulesets = new RulesetDriver(context);

        // act
        var request = rulesets.GetRulesets(browser);
        await handler.Started.Task.WaitAsync(TestContext.CancellationToken);
        context.Cancel();

        // assert
        await Assert.ThrowsAsync<OperationCanceledException>(() => request);
    }

    private static HttpClient CreateBrowser(HttpStatusCode status, TrackingContent content)
    {
        return new HttpClient(new RulesetHandler(new HttpResponseMessage(status) { Content = content }))
        {
            BaseAddress = new Uri("https://localhost")
        };
    }

    private sealed class RulesetHandler(HttpResponseMessage response) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Assert.AreEqual(HttpMethod.Get, request.Method);
            Assert.AreEqual("/api/characters/rulesets", request.RequestUri?.AbsolutePath);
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

    private sealed class BlockingHandler : HttpMessageHandler
    {
        public TaskCompletionSource Started { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Started.SetResult();
            await Task.Delay(System.Threading.Timeout.InfiniteTimeSpan, cancellationToken);
            throw new InvalidOperationException("The request should have been canceled.");
        }
    }
}
