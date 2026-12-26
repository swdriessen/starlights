using AwesomeAssertions;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Starlights.Modules.Identity.Email;

namespace Modules.Identity.Tests.Email;

[TestClass]
public sealed class EmailDeliveryServiceTests(TestContext testContext)
{
    private const string _recipient = "player@example.test";
    private const string _link = "https://builder.example.test/reset-password#token=secret";

    [TestMethod]
    public async Task FailedDelivery_ContinuesWithTheNextMessageWithoutLoggingItsContent()
    {
        // arrange
        var sender = new FailingOnceSender();
        var logger = new RecordingLogger<EmailDeliveryService>();

        // act
        await RunAsync(sender, logger, sender.Delivered);

        // assert
        var log = logger.Entries.Should().ContainSingle().Subject;
        log.Should().Contain("InvalidOperationException").And.NotContain(_recipient).And.NotContain("secret");
    }

    [TestMethod]
    public async Task DiscardedMessage_IsLoggedWithoutItsContent()
    {
        // arrange
        var logger = new RecordingLogger<DiscardingEmailSender>();

        // act
        await new DiscardingEmailSender(logger).SendAsync(Message(), testContext.CancellationToken);

        // assert
        var log = logger.Entries.Should().ContainSingle().Subject;
        log.Should().Contain("ResetPassword").And.NotContain(_recipient).And.NotContain("secret");
    }

    private async Task RunAsync(IAccountEmailSender sender, ILogger<EmailDeliveryService> logger, Task completed)
    {
        var queue = new EmailQueue(new RecordingLogger<EmailQueue>());
        queue.Enqueue(Message());
        queue.Enqueue(Message());
        using var service = new EmailDeliveryService(
            queue, sender, new EmailRecipientPolicy(Options.Create(new EmailOptions())), logger);
        await service.StartAsync(testContext.CancellationToken);
        await completed.WaitAsync(TimeSpan.FromSeconds(10), testContext.CancellationToken);
        await service.StopAsync(testContext.CancellationToken);
    }

    private static AccountMessage Message()
    {
        return new AccountMessage(AccountMessageKind.ResetPassword, _recipient, "Reset", _link);
    }

    private sealed class FailingOnceSender : IAccountEmailSender
    {
        private readonly TaskCompletionSource _delivered = new();
        private bool _hasFailed;

        public Task Delivered => _delivered.Task;

        public Task SendAsync(AccountMessage message, CancellationToken cancellationToken)
        {
            if (!_hasFailed)
            {
                _hasFailed = true;
                throw new InvalidOperationException($"The server rejected {message.Recipient}");
            }

            _delivered.SetResult();
            return Task.CompletedTask;
        }
    }
}
