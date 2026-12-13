using System.Diagnostics;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.Logging;
using Starlights.Modules.Identity.Data;
using Starlights.Modules.Identity.Features.Session;
using Starlights.Platform.Hosting;

namespace Starlights.Modules.Identity.Features;

internal sealed class IdentitySessions : IIdentitySessions
{
    internal static readonly ActivitySource ActivitySource = new("Starlights.Modules.Identity");

    private readonly SignInManager<ApplicationUser> _signInManager;
    private readonly ICurrentUser _currentUser;
    private readonly IHttpContextAccessor _httpContextAccessor;
    private readonly ILogger<IdentitySessions> _logger;

    /// <summary>
    /// Creates the Identity session workflows.
    /// </summary>
    public IdentitySessions(
        SignInManager<ApplicationUser> signInManager,
        ICurrentUser currentUser,
        IHttpContextAccessor accessor,
        ILogger<IdentitySessions> logger)
    {
        _signInManager = signInManager;
        _currentUser = currentUser;
        _httpContextAccessor = accessor;
        _logger = logger;
    }

    /// <summary>
    /// Signs in to a local account using a nonpersistent browser session.
    /// </summary>
    public async Task<bool> SignInAsync(string username, string password, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        using var activity = ActivitySource.StartActivity("SignIn");
        var signInResult = await _signInManager.PasswordSignInAsync(username, password, isPersistent: false, lockoutOnFailure: true);
        activity?.SetTag("identity.succeeded", signInResult.Succeeded);
        if (signInResult.Succeeded)
        {
            _logger.LogInformation("Account signed in");
        }
        else
        {
            _logger.LogWarning("Account sign-in rejected");
        }

        return signInResult.Succeeded;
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

        var username = _httpContextAccessor.HttpContext?.User.Identity?.Name;
        if (username is null)
        {
            throw new InvalidOperationException("The authenticated account has no username.");
        }

        return new SessionResponse(userId.Value, username);
    }
}
