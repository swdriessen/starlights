using System.Diagnostics;
using System.Security.Claims;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Logging;
using Starlights.Modules.Identity.Features.Session;
using Starlights.Modules.Identity.Features.SignIn;
using Starlights.Modules.Identity.Security;
using Starlights.Platform.Hosting;

namespace Starlights.Modules.Identity.Features;

internal sealed class IdentitySessions : IIdentitySessions
{
    internal static readonly ActivitySource ActivitySource = new("Starlights.Modules.Identity");

    private readonly IdentitySignInManager _signInManager;
    private readonly ICurrentUser _currentUser;
    private readonly IHttpContextAccessor _httpContextAccessor;
    private readonly TimeProvider _time;
    private readonly ILogger<IdentitySessions> _logger;

    /// <summary>
    /// Creates the Identity session workflows.
    /// </summary>
    public IdentitySessions(
        IdentitySignInManager signInManager,
        ICurrentUser currentUser,
        IHttpContextAccessor accessor,
        TimeProvider time,
        ILogger<IdentitySessions> logger)
    {
        _signInManager = signInManager;
        _currentUser = currentUser;
        _httpContextAccessor = accessor;
        _time = time;
        _logger = logger;
    }

    /// <summary>
    /// Signs in with a username or email address using a nonpersistent browser session.
    /// </summary>
    public async Task<SignInOutcome> SignInAsync(string identifier, string password, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        using var activity = ActivitySource.StartActivity("SignIn");
        var outcome = await AuthenticateAsync(identifier, password);
        activity?.SetTag("identity.succeeded", outcome == SignInOutcome.Succeeded);
        if (outcome == SignInOutcome.Succeeded)
        {
            _logger.LogInformation("Account signed in");
        }
        else
        {
            _logger.LogWarning("Account sign-in rejected");
        }

        return outcome;
    }

    private async Task<SignInOutcome> AuthenticateAsync(string identifier, string password)
    {
        // A username wins, so registering an address cannot block an existing account that uses it as its username.
        var users = _signInManager.UserManager;
        var user = await users.FindByNameAsync(identifier) ?? await users.FindByEmailAsync(identifier);
        if (user is null || user.IsDisabled || user.HasExpired(_time) || await users.IsLockedOutAsync(user))
        {
            _signInManager.SpendPasswordCheck(password);
            return SignInOutcome.Rejected;
        }
        if (await _signInManager.CanSignInAsync(user))
        {
            var result = await _signInManager.PasswordSignInAsync(user, password, isPersistent: false, lockoutOnFailure: true);
            return result.Succeeded ? SignInOutcome.Succeeded : SignInOutcome.Rejected;
        }

        return await _signInManager.VerifyPasswordAsync(user, password)
            ? SignInOutcome.EmailNotConfirmed
            : SignInOutcome.Rejected;
    }

    /// <summary>
    /// Ends the current browser session.
    /// </summary>
    public async Task SignOutAsync(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        using var activity = ActivitySource.StartActivity("SignOut");
        await _signInManager.SignOutAsync();
        _logger.LogInformation("Account signed out");
    }

    /// <summary>
    /// Returns the authenticated account's identity.
    /// </summary>
    public SessionResponse GetSession()
    {
        var userId = _currentUser.UserId;
        if (userId is null)
        {
            throw new InvalidOperationException("An authenticated user is required.");
        }

        var principal = _httpContextAccessor.HttpContext?.User;
        var username = principal?.Identity?.Name;
        if (username is null)
        {
            throw new InvalidOperationException("The authenticated account has no username.");
        }

        return new SessionResponse(userId.Value, username, principal?.FindFirstValue(ClaimTypes.Email));
    }
}
