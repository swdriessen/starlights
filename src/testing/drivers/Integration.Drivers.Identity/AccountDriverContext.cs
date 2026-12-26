namespace Starlights.Integration.Drivers.Identity;

/// <summary>
/// Stores account operation state shared by a host's drivers and steps.
/// </summary>
public sealed class AccountDriverContext : IDriverContext
{
    /// <summary>
    /// Gets or sets the most recent account operation response.
    /// </summary>
    public AccountResponse? LastResponse { get; set; }

    /// <summary>
    /// Gets or sets the registration confirmation email used by the scenario.
    /// </summary>
    public ReceivedEmail? ConfirmationEmail { get; set; }

    /// <summary>
    /// Gets or sets the inbox size before the registration under test.
    /// </summary>
    public int EmailCountBeforeRegistration { get; set; }

    /// <summary>
    /// Returns the last response, requiring an account operation to have run.
    /// </summary>
    public AccountResponse RequireLastResponse()
    {
        return LastResponse ?? throw new InvalidOperationException("No account API response has been recorded.");
    }
}
