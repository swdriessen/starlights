using System.Security.Cryptography;
using AwesomeAssertions;
using Starlights.Integration.Harness.Tests.Browser;

namespace Starlights.Integration.Harness.Tests;

[TestClass]
public sealed class OwnedNodeProcessTests
{
    public TestContext TestContext { get; set; } = null!;

    [TestMethod]
    [TestCategory("BrowserContracts")]
    public async Task NonzeroExitAndTimeout_PropagateWithRedactedDiagnostics()
    {
        // arrange
        if (Environment.GetEnvironmentVariable("STARLIGHTS_RUN_BROWSER_CONTRACTS") != "1")
        {
            Assert.Inconclusive("Node process probes run with opted-in browser contracts.");
        }

        var password = Convert.ToHexString(RandomNumberGenerator.GetBytes(24));
        var environment = new Dictionary<string, string> { ["STARLIGHTS_SCHEMA_TEST_PASSWORD"] = password };

        // act
        var nonzero = await Assert.ThrowsExactlyAsync<InvalidOperationException>(() => OwnedNodeProcess.RunAsync(
            AppContext.BaseDirectory, ["--eval", "console.error(process.env.STARLIGHTS_SCHEMA_TEST_PASSWORD); process.exit(7)"],
            environment, TestContext.CancellationToken, TimeSpan.FromSeconds(10)));
        var timeout = await Assert.ThrowsExactlyAsync<TimeoutException>(() => OwnedNodeProcess.RunAsync(
            AppContext.BaseDirectory, ["--eval", "console.log(process.env.STARLIGHTS_SCHEMA_TEST_PASSWORD); setInterval(() => {}, 1000)"],
            environment, TestContext.CancellationToken, TimeSpan.FromSeconds(1)));
        using var cancellation = CancellationTokenSource.CreateLinkedTokenSource(TestContext.CancellationToken);
        cancellation.CancelAfter(TimeSpan.FromSeconds(1));
        var cancelled = await Assert.ThrowsExactlyAsync<OperationCanceledException>(() => OwnedNodeProcess.RunAsync(
            AppContext.BaseDirectory, ["--eval", "console.log(process.env.STARLIGHTS_SCHEMA_TEST_PASSWORD); setInterval(() => {}, 1000)"],
            environment, cancellation.Token, TimeSpan.FromSeconds(10)));

        // assert
        nonzero.Message.Should().Contain("code 7").And.Contain("[redacted]").And.NotContain(password);
        timeout.Message.Should().Contain("deadline").And.Contain("[redacted]").And.NotContain(password);
        cancelled.Message.Should().Contain("cancelled").And.Contain("[redacted]").And.NotContain(password);
    }
}
