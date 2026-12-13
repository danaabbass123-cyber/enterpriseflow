using System.Collections.Concurrent;
using EnterpriseFlow.Application.Notifications;

namespace EnterpriseFlow.IntegrationTests;

// Replaces SMTP in the tests: remembers every email, and can pretend the server is down.
// Concept 4 pays off: because Application only knows IEmailSender, swapping the "plug" is one line.
public sealed class FakeEmailSender : IEmailSender
{
    private readonly ConcurrentQueue<EmailMessage> _sent = new();

    // How many of the NEXT send attempts should fail ("the email server is down").
    public int FailuresToSimulate { get; set; }

    public IReadOnlyCollection<EmailMessage> Sent => _sent.ToArray();

    public Task SendAsync(EmailMessage email, string messageId, CancellationToken cancellationToken)
    {
        if (FailuresToSimulate > 0)
        {
            FailuresToSimulate--;
            throw new InvalidOperationException("Simulated: the email server is down.");
        }

        _sent.Enqueue(email);
        return Task.CompletedTask;
    }
}