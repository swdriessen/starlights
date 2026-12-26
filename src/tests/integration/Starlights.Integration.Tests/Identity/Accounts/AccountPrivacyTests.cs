using System.Net;
using AwesomeAssertions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Starlights.Modules.Identity.Data;

namespace Starlights.Integration.Identity.Accounts;

[TestClass]
public sealed class AccountPrivacyTests : AccountTestBase
{
    private readonly RecordingLoggerProvider _logs = new();

    [TestMethod]
    public async Task DatabaseErrorQuotingAnAddress_IsLoggedWithoutTheAddress()
    {
        // arrange
        await RestartWith(services => services.AddSingleton<ILoggerProvider>(_logs));
        await RejectNewAccountsLikeSqlServer();
        using var browser = Host.CreateBrowserClient();

        // act
        var registration = await Accounts.Register(browser, "player", Email, Password);

        // assert
        registration.Status.Should().Be(HttpStatusCode.InternalServerError);
        _logs.Entries.Should().Contain(entry => entry.Contains("DbUpdateException"));
        _logs.Entries.Should().NotContain(entry => entry.Contains(Email, StringComparison.OrdinalIgnoreCase));
    }

    /// <summary>
    /// SQL Server quotes the conflicting value in unique index errors; SQLite does not, so a trigger reproduces it.
    /// </summary>
    private async Task RejectNewAccountsLikeSqlServer()
    {
        using var scope = Host.Services.CreateScope();
        await scope.ServiceProvider.GetRequiredService<IdentityContext>().Database.ExecuteSqlRawAsync(
            """
            CREATE TRIGGER RejectAccounts BEFORE INSERT ON AspNetUsers
            BEGIN SELECT RAISE(ABORT, 'The duplicate key value is (PLAYER@EXAMPLE.TEST).'); END;
            """,
            TestContext.CancellationToken);
    }
}
