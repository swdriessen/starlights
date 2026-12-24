using AwesomeAssertions;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Options;
using Starlights.Modules.Identity;
using Starlights.Modules.Identity.Email;

namespace Modules.Identity.Tests.Email;

[TestClass]
public sealed class EmailOptionsTests
{
    [TestMethod]
    public void WithoutASelectedMode_MessagesAreDiscarded()
    {
        // arrange
        using var host = BuildHost([]);

        // act
        var sender = host.Services.GetRequiredService<IAccountEmailSender>();

        // assert
        sender.Should().BeOfType<DiscardingEmailSender>();
    }

    [TestMethod]
    [DataRow("endpoint=smtp://localhost:1025")]
    [DataRow("Endpoint=smtp://127.0.0.1:1025")]
    [DataRow("endpoint=smtp://[::1]:1025")]
    public void Mailpit_AcceptsALocalServer(string connectionString)
    {
        // act
        Action resolve = () => Resolve(Mailpit(connectionString));

        // assert
        resolve.Should().NotThrow();
    }

    [TestMethod]
    [DataRow("endpoint=smtp://smtp.example.test:25", "*local machine*")]
    [DataRow("endpoint=smtp://localhost.example.test:25", "*local machine*")]
    [DataRow("endpoint=smtp://10.0.0.5:25", "*local machine*")]
    [DataRow("", "*'mailpit' connection string*")]
    [DataRow("smtp://localhost:1025", "*'mailpit' connection string*")]
    public void Mailpit_RejectsAMissingOrRemoteServer(string connectionString, string message)
    {
        // act
        Action resolve = () => Resolve(Mailpit(connectionString));

        // assert
        resolve.Should().Throw<OptionsValidationException>().WithMessage(message);
    }

    [TestMethod]
    [DataRow("Email:Smtp:Host", "", "*Email:Smtp:Host*")]
    [DataRow("Identity:Links:PublicBaseUrl", "", "*PublicBaseUrl is required*")]
    [DataRow("Identity:Links:PublicBaseUrl", "http://builder.example.test", "*HTTPS*")]
    [DataRow("Email:AllowedRecipients:0", "example.test", "*AllowedRecipients*")]
    [DataRow("Email:AllowedRecipients:0", "*", "*AllowedRecipients*")]
    public void Smtp_RejectsIncompleteSettings(string key, string value, string message)
    {
        // arrange
        var settings = Smtp();
        settings[key] = value;

        // act
        Action resolve = () => Resolve(settings);

        // assert
        resolve.Should().Throw<OptionsValidationException>().WithMessage(message);
    }

    [TestMethod]
    public void Smtp_AlwaysUsesAnEncryptedConnection()
    {
        // act
        var startTls = EmailServer.Resolve(Resolve(Smtp()));
        var implicitTls = EmailServer.Resolve(Resolve(new(Smtp()) { ["Email:Smtp:UseImplicitTls"] = "true" }));

        // assert
        startTls!.Security.Should().Be(MailKit.Security.SecureSocketOptions.StartTls);
        implicitTls!.Security.Should().Be(MailKit.Security.SecureSocketOptions.SslOnConnect);
    }

    [TestMethod]
    [DataRow("friend@example.test", true)]
    [DataRow("FRIEND@EXAMPLE.TEST", true)]
    [DataRow("anyone@team.test", true)]
    [DataRow("other@example.test", false)]
    [DataRow("anyone@sub.team.test", false)]
    [DataRow("anyone@notteam.test", false)]
    [DataRow("team.test@elsewhere.test", false)]
    public void Smtp_PermitsOnlyListedAddressesAndWholeDomains(string address, bool permitted)
    {
        // arrange
        var settings = new Dictionary<string, string?>(Smtp())
        {
            ["Email:AllowedRecipients:0"] = "friend@example.test",
            ["Email:AllowedRecipients:1"] = "*@team.test"
        };

        // act
        var result = new EmailRecipientPolicy(Options.Create(Resolve(settings))).IsPermitted(address);

        // assert
        result.Should().Be(permitted);
    }

    [TestMethod]
    [DataRow("false", false)]
    [DataRow("true", true)]
    public void Smtp_WithoutAList_PermitsNobodyUnlessAnyRecipientIsAllowed(string allowAny, bool permitted)
    {
        // arrange
        var settings = new Dictionary<string, string?>(Smtp()) { ["Email:AllowAnyRecipient"] = allowAny };

        // act
        var result = new EmailRecipientPolicy(Options.Create(Resolve(settings))).IsPermitted("anyone@example.test");

        // assert
        result.Should().Be(permitted);
    }

    [TestMethod]
    [DataRow("player@example.test", true)]
    [DataRow("player+tag@example.test", true)]
    [DataRow("\"a b\"@example.test", false)]
    [DataRow("player@example.test\r\nBcc: other@example.test", false)]
    [DataRow("player@example.test, other@example.test", false)]
    [DataRow("(comment)player@example.test", false)]
    [DataRow("player", false)]
    public void Address_MustBeOnePlainMailbox(string address, bool valid)
    {
        // act
        var result = EmailAddress.IsValid(address);

        // assert
        result.Should().Be(valid);
    }

    private static Dictionary<string, string?> Mailpit(string connectionString)
    {
        return new()
        {
            ["Email:Delivery"] = "Mailpit",
            ["ConnectionStrings:mailpit"] = connectionString,
            ["Identity:Links:PublicBaseUrl"] = "http://builder.dev.localhost"
        };
    }

    private static Dictionary<string, string?> Smtp()
    {
        return new()
        {
            ["Email:Delivery"] = "Smtp",
            ["Email:Smtp:Host"] = "smtp.example.test",
            ["Identity:Links:PublicBaseUrl"] = "https://builder.example.test"
        };
    }

    private static EmailOptions Resolve(Dictionary<string, string?> settings)
    {
        using var host = BuildHost(settings);
        return host.Services.GetRequiredService<IOptions<EmailOptions>>().Value;
    }

    private static IHost BuildHost(Dictionary<string, string?> settings)
    {
        var builder = Host.CreateApplicationBuilder(new HostApplicationBuilderSettings { DisableDefaults = true });
        builder.Configuration.AddInMemoryCollection(settings);
        builder.AddIdentityModule();
        return builder.Build();
    }
}
