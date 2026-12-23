using System.Net;
using AwesomeAssertions;
using Microsoft.Extensions.DependencyInjection;
using Starlights.Modules.Identity.Accounts;

namespace Starlights.Integration.Identity.Accounts;

[TestClass]
public sealed class PasswordRecoveryTests : AccountTestBase
{
    [TestMethod]
    public async Task ResetPassword_ReplacesThePasswordAndRevokesEverySession()
    {
        // arrange
        using var browser = Host.CreateBrowserClient();
        await Accounts.CreateConfirmedAccount(browser, "player", Email, Password);
        await Accounts.SignIn(browser, "player", Password);
        using var visitor = Host.CreateBrowserClient();
        await Accounts.ForgotPassword(visitor, Email);

        // act
        var reset = await Accounts.ResetPassword(visitor, await Accounts.LatestEmail(Email), OtherPassword);

        // assert
        reset.Status.Should().Be(HttpStatusCode.NoContent);
        (await SessionStatus(browser)).Should().Be(HttpStatusCode.Unauthorized);
        (await Accounts.SignIn(visitor, "player", Password)).Status.Should().Be(HttpStatusCode.Unauthorized);
        (await Accounts.SignIn(visitor, "player", OtherPassword)).Status.Should().Be(HttpStatusCode.NoContent);
    }

    [TestMethod]
    public async Task ResetToken_WorksOnlyOnce()
    {
        // arrange
        using var browser = Host.CreateBrowserClient();
        await Accounts.CreateConfirmedAccount(browser, "player", Email, Password);
        await Accounts.ForgotPassword(browser, Email);
        var email = await Accounts.LatestEmail(Email);
        await Accounts.ResetPassword(browser, email, OtherPassword);

        // act
        var replay = await Accounts.ResetPassword(browser, email, Password);

        // assert
        replay.Status.Should().Be(HttpStatusCode.BadRequest);
        (await Accounts.SignIn(browser, "player", OtherPassword)).Status.Should().Be(HttpStatusCode.NoContent);
    }

    [TestMethod]
    public async Task ResetToken_ExpiresIndependentlyOfConfirmationLinks()
    {
        // arrange
        await RestartWith(services => services.Configure<AccountLinkOptions>(
            options => options.PasswordResetLifetime = TimeSpan.FromMilliseconds(1)));
        using var browser = Host.CreateBrowserClient();
        await Accounts.CreateConfirmedAccount(browser, "player", Email, Password);
        await Accounts.ForgotPassword(browser, Email);

        // act
        var reset = await Accounts.ResetPassword(browser, await Accounts.LatestEmail(Email), OtherPassword);

        // assert
        reset.Status.Should().Be(HttpStatusCode.BadRequest);
        (await Accounts.SignIn(browser, "player", Password)).Status.Should().Be(HttpStatusCode.NoContent);
    }

    [TestMethod]
    public async Task ResetPassword_RejectsAWeakPasswordWithoutUsingTheToken()
    {
        // arrange
        using var browser = Host.CreateBrowserClient();
        await Accounts.CreateConfirmedAccount(browser, "player", Email, Password);
        await Accounts.ForgotPassword(browser, Email);
        var email = await Accounts.LatestEmail(Email);

        // act
        var weak = await Accounts.ResetPassword(browser, email, "weak");

        // assert
        weak.InvalidFields.Should().Equal("newpassword");
        (await Accounts.ResetPassword(browser, email, OtherPassword)).Status.Should().Be(HttpStatusCode.NoContent);
    }

    [TestMethod]
    public async Task ForgotPassword_RespondsTheSameWithoutWritingToUnknownOrDisabledAccounts()
    {
        // arrange
        using var browser = Host.CreateBrowserClient();
        await Accounts.CreateConfirmedAccount(browser, "player", Email, Password);
        await Accounts.CreateConfirmedAccount(browser, "disabled", "disabled@example.test", Password);
        await DisableAccount("disabled");
        var before = (await Accounts.ReadInbox()).Count;

        // act
        var known = await Accounts.ForgotPassword(browser, Email);
        var unknown = await Accounts.ForgotPassword(browser, "unknown@example.test");
        var disabled = await Accounts.ForgotPassword(browser, "disabled@example.test");

        // assert
        known.Status.Should().Be(HttpStatusCode.Accepted);
        unknown.Should().Be(known);
        disabled.Should().Be(known);
        (await Accounts.ReadInbox()).Skip(before).Should().ContainSingle().Which.Recipient.Should().Be(Email);
    }

    [TestMethod]
    public async Task ResettingAPendingRegistration_ConfirmsTheAddressWithOnlyTheNewPassword()
    {
        // arrange
        using var browser = Host.CreateBrowserClient();
        await Accounts.Register(browser, "player", Email, Password);
        await Accounts.ForgotPassword(browser, Email);

        // act
        await Accounts.ResetPassword(browser, await Accounts.LatestEmail(Email), OtherPassword);

        // assert
        (await Accounts.SignIn(browser, "player", Password)).Status.Should().Be(HttpStatusCode.Unauthorized);
        (await Accounts.SignIn(browser, "player", OtherPassword)).Status.Should().Be(HttpStatusCode.NoContent);
    }

    [TestMethod]
    public async Task ExpiredRegistration_CannotBeRevivedByRecoveryOrResending()
    {
        // arrange
        using var browser = Host.CreateBrowserClient();
        await Accounts.Register(browser, "player", Email, Password);
        AdvanceClock(TimeSpan.FromHours(25));

        // act
        await Accounts.ForgotPassword(browser, Email);
        await Accounts.ResendConfirmation(browser, Email);

        // assert
        (await Accounts.ReadInbox()).Should().ContainSingle();
    }
}
