using System.Net;
using System.Net.Http.Json;
using AwesomeAssertions;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;
using Starlights.Integration.Drivers.Identity;
using Starlights.Modules.Identity.Accounts;
using Starlights.Modules.Identity.Email;

namespace Starlights.Integration.Identity.Accounts;

[TestClass]
public sealed class AccountProtectionTests : AccountTestBase
{
    [TestMethod]
    public void AnonymousApiAccess_IsLimitedToTheseEndpoints()
    {
        // act
        var anonymous = Host.Services.GetRequiredService<EndpointDataSource>().Endpoints.OfType<RouteEndpoint>()
            .Where(endpoint => endpoint.Metadata.GetMetadata<IAllowAnonymous>() is not null)
            .Select(endpoint => "/" + endpoint.RoutePattern.RawText!.TrimStart('/'))
            .Where(route => route.StartsWith("/api", StringComparison.Ordinal));

        // assert
        anonymous.Should().BeEquivalentTo(
            "/api/identity/antiforgery", "/api/identity/sign-in", "/api/identity/register", "/api/identity/confirm-email",
            "/api/identity/resend-confirmation", "/api/identity/forgot-password", "/api/identity/reset-password",
            "/api/identity/confirm-email-change");
    }

    [TestMethod]
    [DataRow("change-password")]
    [DataRow("change-email")]
    [DataRow("unknown-operation")]
    public async Task OtherIdentityWrites_RequireASession(string operation)
    {
        // arrange
        using var browser = Host.CreateBrowserClient();

        // act
        using var response = await browser.PostAsJsonAsync($"/api/identity/{operation}", new { }, TestContext.CancellationToken);

        // assert
        response.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
    }

    [TestMethod]
    public async Task Registration_RequiresAnAntiforgeryToken()
    {
        // arrange
        using var browser = Host.CreateBrowserClient();

        // act
        using var response = await browser.PostAsJsonAsync("/api/identity/register",
            new { username = "player", email = Email, password = Password }, TestContext.CancellationToken);

        // assert
        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await Accounts.ReadInbox()).Should().BeEmpty();
    }

    [TestMethod]
    public async Task SelfServiceRequests_AreLimitedPerClient()
    {
        // arrange
        await RestartWith(services => services.Configure<AccountLimitOptions>(options => options.RequestsPerMinute = 2));
        using var browser = Host.CreateBrowserClient();
        await Accounts.ForgotPassword(browser, Email);
        await Accounts.ForgotPassword(browser, Email);

        // act
        var excess = await Accounts.Register(browser, "player", Email, Password);

        // assert
        excess.Status.Should().Be(HttpStatusCode.TooManyRequests);
    }

    [TestMethod]
    public async Task MessageLimit_IsSilentAndSeparateForEachKind()
    {
        // arrange
        await RestartWith(OneMessagePerAddress);
        using var browser = Host.CreateBrowserClient();
        await Accounts.CreateConfirmedAccount(browser, "player", Email, Password);
        var first = await Accounts.Register(browser, "someone", Email, Password);

        // act
        var suppressed = await Accounts.Register(browser, "someone", Email, Password);
        await Accounts.ForgotPassword(browser, Email);

        // assert
        suppressed.Should().Be(first);
        (await Accounts.ReadInbox()).Select(email => email.Kind)
            .Should().Equal("ConfirmRegistration", "AddressAlreadyRegistered", "ResetPassword");
    }

    [TestMethod]
    public async Task MessageLimit_KeepsThePendingRegistrationWhoseLinkWasSent()
    {
        // arrange
        await RestartWith(OneMessagePerAddress);
        using var browser = Host.CreateBrowserClient();
        await Accounts.Register(browser, "player", Email, Password);

        // act
        await Accounts.Register(browser, "intruder", Email, OtherPassword);

        // assert
        (await Accounts.ConfirmEmail(browser, await Accounts.LatestEmail(Email), Password)).Status
            .Should().Be(HttpStatusCode.NoContent);
    }

    [TestMethod]
    public async Task GuessingAnUnconfirmedPassword_LocksTheAccount()
    {
        // arrange
        using var browser = Host.CreateBrowserClient();
        await Accounts.Register(browser, "player", Email, Password);
        (await Accounts.SignIn(browser, "player", Password)).Code.Should().Be("email_not_confirmed");
        for (var attempt = 0; attempt < 5; attempt++)
        {
            await Accounts.SignIn(browser, "player", OtherPassword);
        }

        // act
        var signIn = await Accounts.SignIn(browser, "player", Password);

        // assert
        signIn.Status.Should().Be(HttpStatusCode.Unauthorized);
    }

    [TestMethod]
    public async Task GuessingTheCurrentPassword_LocksTheAccount()
    {
        // arrange
        using var browser = Host.CreateBrowserClient();
        await ProvisionAccount("player");
        await Accounts.SignIn(browser, "player", Password);
        for (var attempt = 0; attempt < 5; attempt++)
        {
            await Accounts.ChangePassword(browser, OtherPassword, OtherPassword);
        }

        // act
        var change = await Accounts.ChangePassword(browser, Password, OtherPassword);

        // assert
        change.InvalidFields.Should().Equal("currentpassword");
    }

    [TestMethod]
    public async Task RealSmtp_RegistersOnlyPermittedAddresses()
    {
        // arrange
        await RestartWith(UseSmtp);
        using var browser = Host.CreateBrowserClient();

        // act
        var blocked = await Accounts.Register(browser, "stranger", "stranger@elsewhere.test", Password);
        var permitted = await Accounts.Register(browser, "player", Email, Password);

        // assert
        blocked.InvalidFields.Should().Equal("email");
        permitted.Status.Should().Be(HttpStatusCode.Accepted);
        (await Accounts.ReadInbox()).Should().ContainSingle().Which.Recipient.Should().Be(Email);
    }

    [TestMethod]
    public async Task RealSmtp_RejectsChangingToAnAddressThatIsNotPermitted()
    {
        // arrange
        await RestartWith(UseSmtp);
        using var browser = Host.CreateBrowserClient();
        await ProvisionAccount("player");
        await Accounts.SignIn(browser, "player", Password);

        // act
        var change = await Accounts.ChangeEmail(browser, "stranger@elsewhere.test", Password);

        // assert
        change.InvalidFields.Should().Equal("newemail");
        (await Accounts.ReadInbox()).Should().BeEmpty();
    }

    [TestMethod]
    public async Task RealSmtp_NeverDeliversToAnExistingAddressThatIsNotPermitted()
    {
        // arrange
        using (var earlier = Host.CreateBrowserClient())
        {
            await Accounts.CreateConfirmedAccount(earlier, "stranger", "stranger@elsewhere.test", Password);
        }
        await RestartWith(UseSmtp);
        using var browser = Host.CreateBrowserClient();

        // act
        var recovery = await Accounts.ForgotPassword(browser, "stranger@elsewhere.test");

        // assert
        recovery.Status.Should().Be(HttpStatusCode.Accepted);
        (await Accounts.ReadInbox()).Should().BeEmpty();
    }

    private static void OneMessagePerAddress(IServiceCollection services)
    {
        services.Configure<AccountLimitOptions>(options => options.MessagesPerAddress = 1);
    }

    private static void UseSmtp(IServiceCollection services)
    {
        services.Configure<EmailOptions>(options =>
        {
            options.Delivery = EmailDeliveryMode.Smtp;
            options.Smtp.Host = "smtp.example.test";
            options.AllowedRecipients = ["*@example.test", "*@" + IntegrationEmailService.MarkerDomain];
        });
    }
}
