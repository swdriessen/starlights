using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using AwesomeAssertions;

namespace Starlights.Integration.Identity.Accounts;

[TestClass]
public sealed class AccountChangeTests : AccountTestBase
{
    private const string _newEmail = "new-address@example.test";

    [TestMethod]
    public async Task ChangePassword_KeepsThisSessionAndRevokesOthers()
    {
        // arrange
        using var current = Host.CreateBrowserClient();
        using var other = Host.CreateBrowserClient();
        await SignInProvisioned(current);
        await Accounts.SignIn(other, "player", Password);

        // act
        var change = await Accounts.ChangePassword(current, Password, OtherPassword);

        // assert
        change.Status.Should().Be(HttpStatusCode.NoContent);
        (await SessionStatus(current)).Should().Be(HttpStatusCode.OK);
        (await SessionStatus(other)).Should().Be(HttpStatusCode.Unauthorized);
        using var visitor = Host.CreateBrowserClient();
        (await Accounts.SignIn(visitor, "player", OtherPassword)).Status.Should().Be(HttpStatusCode.NoContent);
    }

    [TestMethod]
    [DataRow(OtherPassword, OtherPassword, "currentpassword")]
    [DataRow(Password, "weak", "newpassword")]
    public async Task ChangePassword_RejectsInvalidPasswordsWithoutAChange(string current, string replacement, string field)
    {
        // arrange
        using var browser = Host.CreateBrowserClient();
        await SignInProvisioned(browser);

        // act
        var change = await Accounts.ChangePassword(browser, current, replacement);

        // assert
        change.Status.Should().Be(HttpStatusCode.BadRequest);
        change.InvalidFields.Should().Equal(field);
        (await Accounts.SignIn(browser, "player", Password)).Status.Should().Be(HttpStatusCode.NoContent);
    }

    [TestMethod]
    public async Task ChangeEmail_KeepsTheCurrentAddressAndNotifiesIt()
    {
        // arrange
        using var browser = Host.CreateBrowserClient();
        await Accounts.CreateConfirmedAccount(browser, "player", Email, Password);
        await Accounts.SignIn(browser, "player", Password);

        // act
        var request = await Accounts.ChangeEmail(browser, _newEmail, Password);

        // assert
        request.Status.Should().Be(HttpStatusCode.Accepted);
        (await SessionEmail(browser)).Should().Be(Email);
        (await Accounts.LatestEmail(Email)).Kind.Should().Be("EmailChangeRequested");
    }

    [TestMethod]
    public async Task ConfirmEmailChange_AppliesTheAddressAndRevokesEverySession()
    {
        // arrange
        using var browser = Host.CreateBrowserClient();
        await Accounts.CreateConfirmedAccount(browser, "player", Email, Password);
        await Accounts.SignIn(browser, "player", Password);
        await Accounts.ChangeEmail(browser, _newEmail, Password);
        using var visitor = Host.CreateBrowserClient();

        // act
        var confirmation = await Accounts.ConfirmEmailChange(visitor, await Accounts.LatestEmail(_newEmail));

        // assert
        confirmation.Status.Should().Be(HttpStatusCode.NoContent);
        (await SessionStatus(browser)).Should().Be(HttpStatusCode.Unauthorized);
        (await Accounts.SignIn(visitor, Email, Password)).Status.Should().Be(HttpStatusCode.Unauthorized);
        (await Accounts.SignIn(visitor, _newEmail, Password)).Status.Should().Be(HttpStatusCode.NoContent);
    }

    [TestMethod]
    public async Task ProvisionedAccount_CanAddItsFirstAddress()
    {
        // arrange
        using var browser = Host.CreateBrowserClient();
        await SignInProvisioned(browser);

        // act
        await Accounts.ChangeEmail(browser, Email, Password);
        await Accounts.ConfirmEmailChange(browser, await Accounts.LatestEmail(Email));

        // assert
        using var visitor = Host.CreateBrowserClient();
        (await Accounts.SignIn(visitor, Email, Password)).Status.Should().Be(HttpStatusCode.NoContent);
    }

    [TestMethod]
    [DataRow(_newEmail, OtherPassword, "password")]
    [DataRow("not-an-address", Password, "newemail")]
    public async Task ChangeEmail_RejectsInvalidRequestsWithoutAMessage(string email, string password, string field)
    {
        // arrange
        using var browser = Host.CreateBrowserClient();
        await SignInProvisioned(browser);

        // act
        var change = await Accounts.ChangeEmail(browser, email, password);

        // assert
        change.Status.Should().Be(HttpStatusCode.BadRequest);
        change.InvalidFields.Should().Equal(field);
        (await Accounts.ReadInbox()).Should().BeEmpty();
    }

    [TestMethod]
    public async Task ChangeEmail_ToARegisteredAddress_RespondsTheSameAndSendsNoLink()
    {
        // arrange
        using var visitor = Host.CreateBrowserClient();
        await Accounts.CreateConfirmedAccount(visitor, "owner", Email, Password);
        using var browser = Host.CreateBrowserClient();
        await SignInProvisioned(browser);
        var available = await Accounts.ChangeEmail(browser, _newEmail, Password);

        // act
        var registered = await Accounts.ChangeEmail(browser, Email, Password);

        // assert
        registered.Should().Be(available);
        (await Accounts.LatestEmail(Email)).Kind.Should().Be("AddressAlreadyRegistered");
    }

    [TestMethod]
    public async Task ConfirmEmailChange_FailsWhenTheAddressWasClaimedMeanwhile()
    {
        // arrange
        using var browser = Host.CreateBrowserClient();
        await SignInProvisioned(browser);
        await Accounts.ChangeEmail(browser, Email, Password);
        var change = await Accounts.LatestEmail(Email);
        using var visitor = Host.CreateBrowserClient();
        await Accounts.CreateConfirmedAccount(visitor, "owner", Email, OtherPassword);

        // act
        var confirmation = await Accounts.ConfirmEmailChange(visitor, change);

        // assert
        confirmation.Status.Should().Be(HttpStatusCode.BadRequest);
        (await SessionEmail(browser)).Should().BeNull();
        (await Accounts.SignIn(visitor, Email, OtherPassword)).Status.Should().Be(HttpStatusCode.NoContent);
    }

    [TestMethod]
    public async Task ConfirmEmailChange_DisplacesAPendingRegistration()
    {
        // arrange
        using var browser = Host.CreateBrowserClient();
        await SignInProvisioned(browser);
        await Accounts.ChangeEmail(browser, Email, Password);
        var change = await Accounts.LatestEmail(Email);
        using var visitor = Host.CreateBrowserClient();
        await Accounts.Register(visitor, "squatter", Email, OtherPassword);

        // act
        var confirmation = await Accounts.ConfirmEmailChange(visitor, change);

        // assert
        confirmation.Status.Should().Be(HttpStatusCode.NoContent);
        (await Accounts.SignIn(visitor, "squatter", OtherPassword)).Status.Should().Be(HttpStatusCode.Unauthorized);
        (await Accounts.SignIn(visitor, Email, Password)).Status.Should().Be(HttpStatusCode.NoContent);
    }

    private async Task SignInProvisioned(HttpClient browser)
    {
        await ProvisionAccount("player");
        (await Accounts.SignIn(browser, "player", Password)).Status.Should().Be(HttpStatusCode.NoContent);
    }

    private async Task<string?> SessionEmail(HttpClient browser)
    {
        var session = await browser.GetFromJsonAsync<JsonElement>("/api/identity/session", TestContext.CancellationToken);
        return session.GetProperty("email").GetString();
    }
}
