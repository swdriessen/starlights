using System.Net;
using AwesomeAssertions;
using Starlights.Integration.Drivers.Identity;

namespace Starlights.Integration.Acceptance.Tests.StepDefinitions;

[Binding]
public sealed class AccountRegistrationStepDefinitions
{
    private const string _defaultPassword = "Example7!";
    private readonly ScenarioSessionContext _session;
    private readonly AccountDriver _accounts;
    private readonly AccountDriverContext _accountContext;

    public AccountRegistrationStepDefinitions(
        IIntegrationHost host, ScenarioSessionContext session, AccountDriverContext accountContext)
    {
        _session = session;
        _accounts = host.GetDriver<AccountDriver>();
        _accountContext = accountContext;
    }

    [Given(@"^the system has no accounts$")]
    public async Task GivenTheSystemHasNoAccountsAsync()
    {
        EnsureAnonymousClient();
        (await _accounts.ReadAccountCount()).Should().Be(0, "the isolated scenario starts without accounts");
    }

    [Given(@"^public registration is (enabled|disabled)$")]
    public void GivenPublicRegistrationIsConfigured(string state)
    {
        _accounts.SetPublicRegistrationEnabled(state == "enabled");
    }

    [Given(@"^the visitor is signed out$")]
    public async Task GivenTheVisitorIsSignedOutAsync()
    {
        var session = await _accounts.ReadSession(EnsureAnonymousClient());
        session.Should().BeNull("the visitor starts signed out");
    }

    [Given(@"^account ""([^""]+)"" has a pending registration with password ""([^""]+)""$")]
    public async Task GivenAccountHasPendingRegistrationWithPasswordAsync(string username, string password)
    {
        _accounts.SetPublicRegistrationEnabled(true);
        await CreatePendingRegistrationAsync(username, EmailFor(username), password);
    }

    [Given(@"^the visitor has the confirmation link from the registration email$")]
    public async Task GivenTheVisitorHasTheConfirmationLinkAsync()
    {
        _accountContext.ConfirmationEmail ??= await _accounts.LatestEmail(EmailFor("mira"));
        _accountContext.ConfirmationEmail.Link.AbsolutePath.Should().Be("/confirm-email", "the captured link confirms registration");
        _accountContext.ConfirmationEmail.FromLink("token").Should().NotBeEmpty("the registration email carries its confirmation code");
    }

    [Given(@"^the confirmation link has its confirmation code replaced with ""([^""]+)""$")]
    public async Task GivenTheConfirmationCodeIsReplacedAsync(string confirmationCode)
    {
        _accounts.SetPublicRegistrationEnabled(true);
        var email = await CreatePendingRegistrationAsync("mira", EmailFor("mira"), _defaultPassword);
        _accountContext.ConfirmationEmail = _accounts.ReplaceConfirmationCode(email, confirmationCode);
    }

    [Given(@"^account ""([^""]+)"" has confirmed email address ""([^""]+)""$")]
    public async Task GivenAccountHasConfirmedEmailAddressAsync(string username, string email)
    {
        await CreateConfirmedAccountAsync(username, email, _defaultPassword);
    }

    [Given(@"^account ""([^""]+)"" has a confirmed email address and password ""([^""]+)""$")]
    public async Task GivenAccountHasConfirmedEmailAddressAndPasswordAsync(string username, string password)
    {
        await CreateConfirmedAccountAsync(username, EmailFor(username), password);
    }

    [Given(@"^account ""([^""]+)"" has an unconfirmed email address and password ""([^""]+)""$")]
    public async Task GivenAccountHasUnconfirmedEmailAddressAndPasswordAsync(string username, string password)
    {
        _accounts.SetPublicRegistrationEnabled(true);
        await CreatePendingRegistrationAsync(username, EmailFor(username), password);
    }

    [Given(@"^account ""([^""]+)"" is enabled with confirmed email address ""([^""]+)"" and password ""([^""]+)""$")]
    public async Task GivenAccountIsEnabledWithConfirmedEmailAddressAndPasswordAsync(
        string username, string email, string password)
    {
        await CreateConfirmedAccountAsync(username, email, password);
    }

    [Given(@"^account ""([^""]+)"" is disabled and non-pending with email address ""([^""]+)""$")]
    public async Task GivenAccountIsDisabledAndNonPendingWithEmailAddressAsync(
        string username, string email)
    {
        await CreateConfirmedAccountAsync(username, email, _defaultPassword);
        await _accounts.SetAccountDisabled(username, true);
    }

    [Given(@"^account ""([^""]+)"" is disabled and non-pending with email address ""([^""]+)"" and password ""([^""]+)""$")]
    public async Task GivenAccountIsDisabledAndNonPendingWithEmailAddressAndPasswordAsync(
        string username, string email, string password)
    {
        await CreateConfirmedAccountAsync(username, email, password);
        await _accounts.SetAccountDisabled(username, true);
    }

    [When(@"^the visitor registers ""([^""]+)"" with ""([^""]+)"" and password ""([^""]+)""$")]
    public async Task WhenTheVisitorRegistersAsync(string username, string email, string password)
    {
        _accountContext.EmailCountBeforeRegistration = (await _accounts.ReadInbox()).Count;
        _accountContext.LastResponse = await _accounts.Register(EnsureAnonymousClient(), username, email, password);
    }

    [When(@"^the visitor confirms the registration using the link and password ""([^""]+)""$")]
    public async Task WhenTheVisitorConfirmsTheRegistrationAsync(string password)
    {
        var email = _accountContext.ConfirmationEmail
            ?? throw new InvalidOperationException("The scenario has no registration confirmation email.");
        _accountContext.LastResponse = await _accounts.ConfirmEmail(EnsureAnonymousClient(), email, password);
    }

    [When(@"^the visitor signs in as ""([^""]+)"" with password ""([^""]+)""$")]
    public async Task WhenTheVisitorSignsInAsync(string username, string password)
    {
        _accountContext.LastResponse = await _accounts.SignIn(EnsureAnonymousClient(), username, password);
    }

    [Then(@"^account ""([^""]+)"" has a pending registration with email address ""([^""]+)""$")]
    public async Task ThenAccountHasPendingRegistrationWithEmailAddressAsync(string username, string email)
    {
        var account = await _accounts.ReadAccount(username);
        account.Should().NotBeNull("the registration creates the account");
        account!.Email.Should().Be(email, "the account uses the supplied address");
        account.IsPendingRegistration.Should().BeTrue("the account remains pending until confirmation");
        account.EmailConfirmed.Should().BeFalse("the supplied address has not been confirmed");
    }

    [Then(@"^account ""([^""]+)"" has a pending registration with password ""([^""]+)""$")]
    public async Task ThenAccountHasPendingRegistrationWithPasswordAsync(string username, string password)
    {
        var account = await _accounts.ReadAccount(username, password);
        account.Should().NotBeNull("the registration creates the account");
        account!.IsPendingRegistration.Should().BeTrue("the account remains pending until confirmation");
        account.EmailConfirmed.Should().BeFalse("the address has not been confirmed");
        account.PasswordMatches.Should().BeTrue("the pending account keeps the password chosen during registration");
    }

    [Then(@"^the visitor is told registration is unavailable$")]
    public void ThenTheVisitorIsToldRegistrationIsUnavailable()
    {
        _accountContext.RequireLastResponse().Status.Should().Be(HttpStatusCode.Forbidden, "public registration is disabled");
        _accountContext.RequireLastResponse().Body.Should().Contain("Registration is not available", "the API explains why registration was rejected");
    }

    [Then(@"^account ""([^""]+)"" is absent$")]
    public async Task ThenAccountIsAbsentAsync(string username)
    {
        (await _accounts.ReadAccount(username)).Should().BeNull("no account is created for the rejected registration");
    }

    [Then(@"^the inbox for ""([^""]+)"" has one email containing a confirmation link for the registration$")]
    public async Task ThenInboxHasOneConfirmationEmailAsync(string recipient)
    {
        var messages = await MessagesSinceRegistrationAsync(recipient);
        var email = messages.Should().ContainSingle("a successful registration sends one email").Which;
        email.Kind.Should().Be("ConfirmRegistration", "the registration email contains a confirmation link");
        email.Link.AbsolutePath.Should().Be("/confirm-email", "the email contains the registration confirmation link");
        email.FromLink("token").Should().NotBeEmpty("the link carries the registration confirmation code");
    }

    [Then(@"^the inbox for ""([^""]+)"" has no confirmation email$")]
    public async Task ThenInboxHasNoConfirmationEmailAsync(string recipient)
    {
        (await MessagesSinceRegistrationAsync(recipient))
            .Should().NotContain(message => message.Kind == "ConfirmRegistration",
                "disabled registration sends no confirmation email");
    }

    [Then(@"^the email address is confirmed$")]
    public async Task ThenTheEmailAddressIsConfirmedAsync()
    {
        var account = await _accounts.ReadAccount("mira");
        account.Should().NotBeNull("the registration account remains present");
        account!.EmailConfirmed.Should().BeTrue("the valid registration link and password confirm the address");
        account.IsPendingRegistration.Should().BeFalse("confirmation completes the pending registration");
    }

    [Then(@"^the confirmation is rejected$")]
    public void ThenTheConfirmationIsRejected()
    {
        _accountContext.RequireLastResponse().Status.Should().Be(HttpStatusCode.BadRequest, "the registration password is required");
        _accountContext.RequireLastResponse().InvalidFields.Should().Contain("password", "the confirmation rejects the wrong password");
    }

    [Then(@"^the visitor is told confirmation failed$")]
    public void ThenTheVisitorIsToldConfirmationFailed()
    {
        _accountContext.RequireLastResponse().Status.Should().Be(HttpStatusCode.BadRequest, "an altered confirmation code is rejected");
        _accountContext.RequireLastResponse().InvalidFields.Should().Contain("token", "the API identifies the invalid confirmation link");
    }

    [Then(@"^the email address is unconfirmed$")]
    public async Task ThenTheEmailAddressIsUnconfirmedAsync()
    {
        var account = await _accounts.ReadAccount("mira");
        account.Should().NotBeNull("the pending registration remains present");
        account!.EmailConfirmed.Should().BeFalse("a rejected confirmation does not confirm the address");
        account.IsPendingRegistration.Should().BeTrue("a rejected confirmation leaves the registration pending");
    }

    [Then(@"^the visitor is signed in as ""([^""]+)""$")]
    public async Task ThenTheVisitorIsSignedInAsAsync(string username)
    {
        _accountContext.RequireLastResponse().Status.Should().Be(HttpStatusCode.NoContent, "valid credentials sign in the visitor");
        var session = await _accounts.ReadSession(EnsureAnonymousClient());
        session.Should().NotBeNull("the successful sign-in creates a session");
        session!.Username.Should().Be(username, "the session belongs to the requested account");
    }

    [Then(@"^the visitor is told to confirm the email address before signing in$")]
    public void ThenTheVisitorIsToldToConfirmTheEmailAddress()
    {
        _accountContext.RequireLastResponse().Status.Should().Be(HttpStatusCode.Forbidden, "the password is correct but the address is unconfirmed");
        _accountContext.RequireLastResponse().Code.Should().Be("email_not_confirmed", "the API identifies the required confirmation");
    }

    [Then(@"^the visitor is told sign-in failed without being told the email confirmation state$")]
    public void ThenTheVisitorIsToldSignInFailedWithoutEmailConfirmationState()
    {
        _accountContext.RequireLastResponse().Status.Should().Be(HttpStatusCode.Unauthorized, "the wrong password fails sign-in");
        _accountContext.RequireLastResponse().Code.Should().NotBe("email_not_confirmed", "an incorrect password does not reveal confirmation state");
        _accountContext.RequireLastResponse().Body.Should().Contain("Sign-in failed", "the response gives only the generic sign-in failure");
    }

    [Then(@"^the visitor is signed out$")]
    public async Task ThenTheVisitorIsSignedOutAsync()
    {
        (await _accounts.ReadSession(EnsureAnonymousClient())).Should().BeNull("a failed sign-in creates no session");
    }

    [Then(@"^the visitor has the same registration acknowledgement as for an unused email address$")]
    public void ThenTheVisitorHasTheSameRegistrationAcknowledgementAsForAnUnusedEmailAddress()
    {
        _accountContext.RequireLastResponse().Should().Be(new AccountResponse(HttpStatusCode.Accepted, string.Empty),
            "registered and unused addresses receive the same accepted, empty acknowledgement");
    }

    [Then(@"^the visitor has a registration acknowledgement$")]
    public void ThenTheVisitorHasARegistrationAcknowledgement()
    {
        _accountContext.RequireLastResponse().Should().Be(new AccountResponse(HttpStatusCode.Accepted, string.Empty),
            "the valid registration receives the accepted acknowledgement");
    }

    [Then(@"^account ""([^""]+)"" has password ""([^""]+)"" and is enabled$")]
    public async Task ThenAccountHasPasswordAndIsEnabledAsync(string username, string password)
    {
        var account = await _accounts.ReadAccount(username, password);
        account.Should().NotBeNull("the existing account remains present");
        account!.PasswordMatches.Should().BeTrue("another registration does not change the existing password");
        account.IsDisabled.Should().BeFalse("the existing account remains enabled");
        account.IsPendingRegistration.Should().BeFalse("the existing account is not a pending registration");
    }

    [Then(@"^account ""([^""]+)"" has password ""([^""]+)"" and is disabled$")]
    public async Task ThenAccountHasPasswordAndIsDisabledAsync(string username, string password)
    {
        var account = await _accounts.ReadAccount(username, password);
        account.Should().NotBeNull("the existing account remains present");
        account!.PasswordMatches.Should().BeTrue("another registration does not change the existing password");
        account.IsDisabled.Should().BeTrue("the existing account remains disabled");
        account.IsPendingRegistration.Should().BeFalse("the existing account is not a pending registration");
    }

    [Then(@"^the inbox for ""([^""]+)"" has an already-registered notice instead of a confirmation link$")]
    public async Task ThenInboxHasAlreadyRegisteredNoticeAsync(string recipient)
    {
        var messages = await MessagesSinceRegistrationAsync(recipient);
        messages.Should().ContainSingle(message => message.Kind == "AddressAlreadyRegistered",
            "the existing account's address receives the already-registered notice");
        messages.Should().NotContain(message => message.Kind == "ConfirmRegistration",
            "an existing address receives no new confirmation link");
    }

    [Then(@"^the inbox for ""([^""]+)"" has a confirmation email instead of an already-registered notice$")]
    public async Task ThenInboxHasConfirmationEmailInsteadOfAlreadyRegisteredNoticeAsync(string recipient)
    {
        var messages = await MessagesSinceRegistrationAsync(recipient);
        messages.Should().ContainSingle(message => message.Kind == "ConfirmRegistration",
            "a new address receives a confirmation email");
        messages.Should().NotContain(message => message.Kind == "AddressAlreadyRegistered",
            "a new address receives no already-registered notice");
    }

    private async Task CreateConfirmedAccountAsync(string username, string email, string password)
    {
        _accounts.SetPublicRegistrationEnabled(true);
        await _accounts.CreateConfirmedAccount(EnsureAnonymousClient(), username, email, password);
    }

    private async Task<ReceivedEmail> CreatePendingRegistrationAsync(string username, string email, string password)
    {
        var response = await _accounts.Register(EnsureAnonymousClient(), username, email, password);
        response.Status.Should().Be(HttpStatusCode.Accepted, "the fixture registration creates a pending account");
        return await _accounts.LatestEmail(email);
    }

    private async Task<IReadOnlyList<ReceivedEmail>> MessagesSinceRegistrationAsync(string recipient)
    {
        return (await _accounts.ReadInbox())
            .Skip(_accountContext.EmailCountBeforeRegistration)
            .Where(message => message.Recipient == recipient)
            .ToArray();
    }

    private HttpClient EnsureAnonymousClient()
    {
        return _session.AnonymousClient ??= _accounts.CreateBrowserClient();
    }

    private static string EmailFor(string username)
    {
        return $"{username}@example.test";
    }
}
