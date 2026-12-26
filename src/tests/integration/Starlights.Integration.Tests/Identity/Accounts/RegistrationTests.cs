using System.Net;
using AwesomeAssertions;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.DependencyInjection;
using Starlights.Integration.Drivers.Identity;
using Starlights.Modules.Identity.Accounts;

namespace Starlights.Integration.Identity.Accounts;

[TestClass]
public sealed class RegistrationTests : AccountTestBase
{
    private const string _fiftyCharacters = "aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa";
    private const string _overlongUsername = _fiftyCharacters + _fiftyCharacters + _fiftyCharacters
        + _fiftyCharacters + _fiftyCharacters + _fiftyCharacters;

    [TestMethod]
    [DataRow("player")]
    [DataRow(Email)]
    public async Task ConfirmedRegistration_SignsInWithUsernameOrEmail(string identifier)
    {
        // arrange
        using var browser = Host.CreateBrowserClient();
        await Accounts.CreateConfirmedAccount(browser, "player", Email, Password);

        // act
        var signIn = await Accounts.SignIn(browser, identifier, Password);

        // assert
        signIn.Status.Should().Be(HttpStatusCode.NoContent);
    }

    [TestMethod]
    public async Task Registration_SendsOneLinkToTheBrowserApplicationWithTheTokenInItsFragment()
    {
        // arrange
        using var browser = Host.CreateBrowserClient();

        // act
        var registration = await Accounts.Register(browser, "player", Email, Password);

        // assert
        registration.Status.Should().Be(HttpStatusCode.Accepted);
        var email = (await Accounts.ReadInbox()).Should().ContainSingle().Subject;
        email.Recipient.Should().Be(Email);
        email.Link.GetLeftPart(UriPartial.Query).Should().Be(EmailInboxExtensions.PublicBaseUrl + "/confirm-email");
        email.FromLink("token").Should().NotBeEmpty();
    }

    [TestMethod]
    [DataRow(Password, HttpStatusCode.Forbidden, "email_not_confirmed")]
    [DataRow(OtherPassword, HttpStatusCode.Unauthorized, null)]
    public async Task UnconfirmedSignIn_IsExplainedOnlyForTheCorrectPassword(string password, HttpStatusCode status, string? code)
    {
        // arrange
        using var browser = Host.CreateBrowserClient();
        await Accounts.Register(browser, "player", Email, Password);

        // act
        var signIn = await Accounts.SignIn(browser, "player", password);

        // assert
        signIn.Status.Should().Be(status);
        signIn.Code.Should().Be(code);
    }

    [TestMethod]
    public async Task Confirmation_RequiresTheRegistrationPassword()
    {
        // arrange
        using var browser = Host.CreateBrowserClient();
        await Accounts.Register(browser, "player", Email, Password);

        // act
        var confirmation = await Accounts.ConfirmEmail(browser, await Accounts.LatestEmail(Email), OtherPassword);

        // assert
        confirmation.Status.Should().Be(HttpStatusCode.BadRequest);
        (await Accounts.SignIn(browser, "player", Password)).Code.Should().Be("email_not_confirmed");
    }

    [TestMethod]
    public async Task DisabledRegistration_IsRefusedWithoutAnAccountOrMessage()
    {
        // arrange
        await RestartWith(services => services.Configure<RegistrationOptions>(options => options.Enabled = false));
        using var browser = Host.CreateBrowserClient();

        // act
        var registration = await Accounts.Register(browser, "player", Email, Password);

        // assert
        registration.Status.Should().Be(HttpStatusCode.Forbidden);
        (await Accounts.ReadInbox()).Should().BeEmpty();
        (await Accounts.SignIn(browser, "player", Password)).Status.Should().Be(HttpStatusCode.Unauthorized);
    }

    [TestMethod]
    [DataRow("taken", Email, Password, "username")]
    [DataRow("play@er", Email, Password, "username")]
    [DataRow("", Email, Password, "username")]
    [DataRow(_overlongUsername, Email, Password, "username")]
    [DataRow("play er", Email, Password, "username")]
    [DataRow("player", "not-an-address", Password, "email")]
    [DataRow("player", "Player <player@example.test>", Password, "email")]
    [DataRow("player", "a@example.test,b@example.test", Password, "email")]
    [DataRow("player", Email, "weak", "password")]
    public async Task InvalidRegistration_IdentifiesTheFieldAndSendsNothing(string username, string email, string password, string field)
    {
        // arrange
        await ProvisionAccount("taken");
        using var browser = Host.CreateBrowserClient();

        // act
        var registration = await Accounts.Register(browser, username, email, password);

        // assert
        registration.Status.Should().Be(HttpStatusCode.BadRequest);
        registration.InvalidFields.Should().Equal(field);
        (await Accounts.ReadInbox()).Should().BeEmpty();
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public async Task RegisteredAddress_GetsTheSameResponseAndItsOwnerIsTold(bool disabled)
    {
        // arrange
        using var browser = Host.CreateBrowserClient();
        await Accounts.CreateConfirmedAccount(browser, "player", Email, Password);
        if (disabled)
        {
            await DisableAccount("player");
        }
        var available = await Accounts.Register(browser, "someone", "someone@example.test", Password);

        // act
        var registered = await Accounts.Register(browser, "intruder", Email, OtherPassword);

        // assert
        registered.Should().Be(available);
        (await Accounts.LatestEmail(Email)).Kind.Should().Be("AddressAlreadyRegistered");
        (await Accounts.SignIn(browser, "intruder", OtherPassword)).Status.Should().Be(HttpStatusCode.Unauthorized);
        (await Accounts.SignIn(browser, "player", Password)).Status
            .Should().Be(disabled ? HttpStatusCode.Unauthorized : HttpStatusCode.NoContent);
    }

    [TestMethod]
    public async Task ReplacedRegistration_InvalidatesTheEarlierLinkAndPassword()
    {
        // arrange
        using var browser = Host.CreateBrowserClient();
        await Accounts.Register(browser, "first", Email, Password);
        var firstEmail = await Accounts.LatestEmail(Email);

        // act
        await Accounts.Register(browser, "second", Email, OtherPassword);

        // assert
        var secondEmail = await Accounts.LatestEmail(Email);
        (await Accounts.ConfirmEmail(browser, firstEmail, OtherPassword)).Status.Should().Be(HttpStatusCode.BadRequest);
        (await Accounts.ConfirmEmail(browser, secondEmail, Password)).Status.Should().Be(HttpStatusCode.BadRequest);
        (await Accounts.ConfirmEmail(browser, secondEmail, OtherPassword)).Status.Should().Be(HttpStatusCode.NoContent);
        (await Accounts.SignIn(browser, "second", OtherPassword)).Status.Should().Be(HttpStatusCode.NoContent);
    }

    [TestMethod]
    public async Task ExpiredRegistration_CannotBeConfirmed()
    {
        // arrange
        using var browser = Host.CreateBrowserClient();
        await Accounts.Register(browser, "player", Email, Password);
        var expired = await Accounts.LatestEmail(Email);
        AdvanceClock(TimeSpan.FromHours(24) + TimeSpan.FromSeconds(1));

        // act
        var confirmation = await Accounts.ConfirmEmail(browser, expired, Password);

        // assert
        confirmation.Status.Should().Be(HttpStatusCode.BadRequest);
    }

    [TestMethod]
    public async Task ExpiredRegistration_ReleasesItsUsernameToTheOperatorAndItsAddressToAnyone()
    {
        // arrange
        using var browser = Host.CreateBrowserClient();
        await Accounts.Register(browser, "player", Email, OtherPassword);
        AdvanceClock(TimeSpan.FromHours(24) + TimeSpan.FromSeconds(1));

        // act
        await ProvisionAccount("player");
        await Accounts.CreateConfirmedAccount(browser, "newcomer", Email, Password);

        // assert
        (await Accounts.SignIn(browser, "player", Password)).Status.Should().Be(HttpStatusCode.NoContent);
    }

    [TestMethod]
    public async Task ResendConfirmation_ExtendsThePendingRegistration()
    {
        // arrange
        using var browser = Host.CreateBrowserClient();
        await Accounts.Register(browser, "player", Email, Password);
        AdvanceClock(TimeSpan.FromHours(23));

        // act
        await Accounts.ResendConfirmation(browser, Email);

        // assert
        AdvanceClock(TimeSpan.FromHours(2));
        var confirmation = await Accounts.ConfirmEmail(browser, await Accounts.LatestEmail(Email), Password);
        confirmation.Status.Should().Be(HttpStatusCode.NoContent);
    }

    [TestMethod]
    public async Task ResendConfirmation_RespondsTheSameButWritesOnlyToUnconfirmedAddresses()
    {
        // arrange
        using var browser = Host.CreateBrowserClient();
        await Accounts.CreateConfirmedAccount(browser, "confirmed", "confirmed@example.test", Password);
        await Accounts.Register(browser, "player", Email, Password);
        var before = (await Accounts.ReadInbox()).Count;

        // act
        var pending = await Accounts.ResendConfirmation(browser, Email);
        var confirmed = await Accounts.ResendConfirmation(browser, "confirmed@example.test");
        var unknown = await Accounts.ResendConfirmation(browser, "unknown@example.test");

        // assert
        pending.Status.Should().Be(HttpStatusCode.Accepted);
        confirmed.Should().Be(pending);
        unknown.Should().Be(pending);
        (await Accounts.ReadInbox()).Skip(before).Should().ContainSingle().Which.Recipient.Should().Be(Email);
    }

    [TestMethod]
    public async Task PendingRegistration_CannotSignInAfterConfirmationIsTurnedOff()
    {
        // arrange
        using (var browser = Host.CreateBrowserClient())
        {
            await Accounts.Register(browser, "player", Email, Password);
        }
        await RestartWith(ConfirmationRequired(false));
        using var laterBrowser = Host.CreateBrowserClient();

        // act
        var signIn = await Accounts.SignIn(laterBrowser, "player", Password);

        // assert
        signIn.Code.Should().Be("email_not_confirmed");
    }

    [TestMethod]
    public async Task AccountRegisteredWithoutConfirmation_IsNeverReplacedAndMustConfirmOnceRequired()
    {
        // arrange
        await RestartWith(ConfirmationRequired(false));
        using (var browser = Host.CreateBrowserClient())
        {
            await Accounts.Register(browser, "player", Email, Password);
            (await Accounts.SignIn(browser, "player", Password)).Status.Should().Be(HttpStatusCode.NoContent);
        }

        // act
        await RestartWith(ConfirmationRequired(true));
        AdvanceClock(TimeSpan.FromDays(30));
        using var laterBrowser = Host.CreateBrowserClient();
        await Accounts.Register(laterBrowser, "intruder", Email, OtherPassword);

        // assert
        (await Accounts.SignIn(laterBrowser, "player", Password)).Code.Should().Be("email_not_confirmed");
        await Accounts.ResendConfirmation(laterBrowser, Email);
        await Accounts.ConfirmEmail(laterBrowser, await Accounts.LatestEmail(Email), Password);
        (await Accounts.SignIn(laterBrowser, "player", Password)).Status.Should().Be(HttpStatusCode.NoContent);
    }

    [TestMethod]
    public async Task ConcurrentRegistrations_LeaveOneUsableRegistration()
    {
        // arrange
        using var browser = Host.CreateBrowserClient();

        // act
        var registrations = await Task.WhenAll(Enumerable.Range(0, 2)
            .Select(_ => Accounts.Register(browser, "player", Email, Password)));

        // assert
        registrations.Should().OnlyContain(registration => registration.Status == HttpStatusCode.Accepted);
        List<HttpStatusCode> confirmations = [];
        foreach (var email in await Accounts.ReadInbox())
        {
            confirmations.Add((await Accounts.ConfirmEmail(browser, email, Password)).Status);
        }
        confirmations.Should().Contain(HttpStatusCode.NoContent);
    }

    private static Action<IServiceCollection> ConfirmationRequired(bool required)
    {
        return services => services.Configure<IdentityOptions>(options => options.SignIn.RequireConfirmedAccount = required);
    }
}
