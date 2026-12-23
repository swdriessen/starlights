namespace Starlights.Modules.Identity.Email;

internal sealed class SmtpOptions
{
    public string? Host { get; set; }

    public int Port { get; set; } = 587;

    public bool UseImplicitTls { get; set; }

    public string? Username { get; set; }

    public string? Password { get; set; }
}
