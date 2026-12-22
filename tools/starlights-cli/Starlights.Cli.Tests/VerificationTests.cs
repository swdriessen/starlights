using System.Text.Json;

namespace Starlights.Cli.Tests;

[TestClass]
public sealed class VerificationTests
{
    [TestMethod]
    public void HumanMode_IsVisibleAndSlowedWithIndependentDelay()
    {
        // act / assert
        Assert.AreEqual(new SmokeOptions(false, 0), ParseSmoke(["verify", "smoke"]));
        Assert.AreEqual(new SmokeOptions(true, 500), ParseSmoke(["verify", "smoke", "--human"]));
        Assert.AreEqual(new SmokeOptions(true, 0), ParseSmoke(["verify", "smoke", "--slow-mo", "0", "--human"]));
        Assert.AreEqual(new SmokeOptions(true, 1000), ParseSmoke(["verify", "smoke", "--headed", "--slow-mo", "1000"]));
        Assert.AreEqual(new SmokeOptions(true, 1000), ParseSmoke(["verify", "smoke", "--headed", "--slow-mo=1000"]));
        Assert.AreEqual(new SmokeOptions(false, 0, Video: true), ParseSmoke(["verify", "smoke", "--video"]));
    }

    [TestMethod]
    public void Smoke2_UsesTheSameBrowserOptions()
    {
        // act / assert
        Assert.AreEqual(new SmokeOptions(false, 0), ParseSmoke2(["verify", "smoke2"]));
        Assert.AreEqual(new SmokeOptions(true, 500), ParseSmoke2(["verify", "smoke2", "--human"]));
        Assert.AreEqual(new SmokeOptions(true, 0), ParseSmoke2(["verify", "smoke2", "--slow-mo", "0", "--human"]));
        Assert.AreEqual(new SmokeOptions(true, 1000), ParseSmoke2(["verify", "smoke2", "--headed", "--slow-mo=1000"]));
        Assert.AreEqual(new SmokeOptions(false, 0, Video: true), ParseSmoke2(["verify", "smoke2", "--video"]));
    }

    [TestMethod]
    [DataRow("--slow-mo")]
    [DataRow("--slow-mo", "-1")]
    [DataRow("--slow-mo", "5001")]
    [DataRow("--slow-mo", "1.5")]
    [DataRow("--slow-mo", "--human")]
    [DataRow("--source", "other")]
    public void InvalidOptions_FailBeforeStartingResources(params string[] args)
    {
        // act / assert
        Assert.ThrowsExactly<ArgumentException>(() => ParseSmoke(["verify", "smoke", .. args]));
    }

    private static SmokeOptions ParseSmoke(string[] args)
    {
        return ParseSmokeOptions(args);
    }

    private static SmokeOptions ParseSmoke2(string[] args)
    {
        return ParseSmokeOptions(args);
    }

    private static SmokeOptions ParseSmokeOptions(string[] args)
    {
        var parser = new CliParser();
        var result = parser.Root.Parse(args);
        if (result.Errors.Count > 0)
        {
            throw new ArgumentException(result.Errors[0].Message);
        }
        return parser.GetSmokeOptions(result);
    }

    [TestMethod]
    public void Discovery_AcceptsAspireBannerAndRejectsMissingOrMalformedJson()
    {
        // act / assert
        Assert.AreEqual(42, AspireCli.ParseJson("Starting Aspire...\r\n{\"appHostPid\":42}").GetProperty("appHostPid").GetInt32());
        Assert.AreEqual(JsonValueKind.Array, AspireCli.ParseJson("[]\n").ValueKind);
        Assert.ThrowsExactly<InvalidOperationException>(() => AspireCli.ParseJson("Startup failed."));
        Assert.Throws<JsonException>(() => AspireCli.ParseJson("{ broken }"));
    }

    [TestMethod]
    [DataRow("http://localhost:54321", "Running", true)]
    [DataRow("https://example.com", "Running", false)]
    [DataRow("http://user:secret@localhost", "Running", false)]
    [DataRow("http://localhost:54321", "Waiting", false)]
    public void Discovery_RequiresRunningBuilderAndSafeEndpoint(string url, string state, bool valid)
    {
        // arrange
        var description = JsonSerializer.SerializeToElement(new
        {
            resources = new[] { new { displayName = "app-character-builder", state, urls = new[] { new { name = "http", url } } } }
        });

        // act / assert
        if (valid)
        {
            Assert.AreEqual("http://localhost:54321/", AspireCli.BuilderUrl(description));
        }
        else
        {
            Assert.ThrowsExactly<InvalidOperationException>(() => AspireCli.BuilderUrl(description));
        }
    }

    [TestMethod]
    public void Cleanup_RefusesDifferentOrAmbiguousOwners()
    {
        // arrange
        var session = AspireCli.ParseJson("{\"appHostPid\":42}");

        // act / assert
        AspireCli.RequireOwnership([session], 42);
        Assert.ThrowsExactly<InvalidOperationException>(() => AspireCli.RequireOwnership([session], 43));
        Assert.ThrowsExactly<InvalidOperationException>(() => AspireCli.RequireOwnership([session, session], 42));
    }

    [TestMethod]
    public void Result_RedactsCredentialsAndSerializesErrors()
    {
        // arrange
        const string password = "test-password";
        var result = new SmokeResult { SourcePath = "checkout", Headed = false, SlowMo = 0 };

        // act
        result.AddError(new InvalidOperationException(
            $"Failed filling {password} at https://localhost:12345/login?t=dashboard-token"), password);
        var json = JsonSerializer.SerializeToElement(result, SmokeResult.JsonOptions);
        var error = json.GetProperty("errors")[0].GetString();

        // assert
        Assert.AreEqual("failed", json.GetProperty("status").GetString());
        Assert.AreEqual("Failed filling [REDACTED] at [REDACTED DASHBOARD LOGIN]", error);
    }
}
