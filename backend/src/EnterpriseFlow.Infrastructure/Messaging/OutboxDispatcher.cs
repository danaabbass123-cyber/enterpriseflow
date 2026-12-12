using System.Text.Json;
using EnterpriseFlow.Application.Notifications;
using EnterpriseFlow.Domain.Notifications;
using EnterpriseFlow.Infrastructure.Persistence;
using MailKit.Net.Smtp;
using MailKit.Security;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using MimeKit;

namespace EnterpriseFlow.Infrastructure.Messaging;

// Defaults match docker-compose (Mailpit). They can be overridden with an "Email" section in appsettings.
public sealed class EmailOptions
{
    public string Host { get; set; } = "localhost";
    public int Port { get; set; } = 1025;
    public bool UseSsl { get; set; }
    public string? Username { get; set; }
    public string? Password { get; set; }
    public string From { get; set; } = "EnterpriseFlow <no-reply@enterpriseflow.local>";
}

public sealed class OutboxOptions
{
    public bool Enabled { get; set; } = true;
    public int IntervalSeconds { get; set; } = 2;
}

public sealed class SmtpEmailSender(IOptions<EmailOptions> options) : IEmailSender
{
    public async Task SendAsync(EmailMessage email, string messageId, CancellationToken cancellationToken)
    {
        var settings = options.Value;

        var message = new MimeMessage();
        message.From.Add(MailboxAddress.Parse(settings.From));
        message.To.Add(MailboxAddress.Parse(email.To));
        message.Subject = email.Subject;
        message.MessageId = messageId;
        message.Body = new TextPart("plain") { Text = email.Body };

        using var client = new SmtpClient { Timeout = 10_000 }; // 10 s: a dead server must not block the worker
        await client.ConnectAsync(settings.Host, settings.Port,
            settings.UseSsl ? SecureSocketOptions.Auto : SecureSocketOptions.None, cancellationToken);
        if (!string.IsNullOrEmpty(settings.Username))
                       await client.AuthenticateAsync(settings.Username, settings.Password ?? string.Empty, cancellationToken);
        await client.SendAsync(message, cancellationToken);
        await client.DisconnectAsync(true, cancellationToken);
    }
}

// The teal path: every few seconds, send the outbox messages that are due. Runs inside the API process.
public sealed class OutboxDispatcher(
    IServiceScopeFactory scopes,
    IOptions<OutboxOptions> options,
    ILogger<OutboxDispatcher> logger) : BackgroundService
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        if (!options.Value.Enabled) return;

        using var timer = new PeriodicTimer(TimeSpan.FromSeconds(options.Value.IntervalSeconds));
        do
        {
            try
            {
                await DispatchDueAsync(stoppingToken);
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                // Never let one bad round stop the worker for good (for example the database restarting).
                logger.LogError(ex, "Outbox round failed; trying again next tick.");
            }
        }
        while (await timer.WaitForNextTickAsync(stoppingToken));
    }

    // One round. Public so the tests (Part 4) can run a round on demand.
    public async Task<int> DispatchDueAsync(CancellationToken cancellationToken)
    {
        // The worker is a singleton, but AppDbContext is "one per request": make a fresh scope for each round.
        using var scope = scopes.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var sender = scope.ServiceProvider.GetRequiredService<IEmailSender>();

        var now = DateTime.UtcNow;
        var due = await db.OutboxMessages
            .Where(m => m.Status == OutboxStatus.Pending && m.NextAttemptAt <= now)
            .OrderBy(m => m.CreatedAt)
            .Take(20)
            .ToListAsync(cancellationToken);

        foreach (var message in due)
        {
            try
            {
                if (message.Type != OutboxMessage.EmailType)
                    throw new InvalidOperationException($"Unknown outbox message type '{message.Type}'.");

                var email = JsonSerializer.Deserialize<EmailMessage>(message.Payload, Json)
                            ?? throw new InvalidOperationException("Empty email payload.");
                await sender.SendAsync(email, $"{message.Id}@enterpriseflow.local", cancellationToken);

                message.MarkProcessed(DateTime.UtcNow);
                logger.LogInformation("Outbox {Id}: email sent to {To}.", message.Id, email.To);
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                message.RecordFailure(ex.Message, DateTime.UtcNow);
                logger.LogWarning("Outbox {Id}: attempt {Attempts} failed ({Error}). Status {Status}, next try {Next:HH:mm:ss} UTC.",
                    message.Id, message.Attempts, ex.Message, message.Status, message.NextAttemptAt);
            }

            // Save after EACH message: a sent email is marked as sent straight away.
            await db.SaveChangesAsync(cancellationToken);
        }

        return due.Count;
    }
}