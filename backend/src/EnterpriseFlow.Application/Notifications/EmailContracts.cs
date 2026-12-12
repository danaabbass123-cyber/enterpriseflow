namespace EnterpriseFlow.Application.Notifications;

// Concept 4 (the wall socket): Application says WHAT it needs; Infrastructure decides HOW (SMTP, MailKit, Mailpit).
// messageId lets mail systems recognize a duplicate if the same email is ever sent twice.
public interface IEmailSender
{
    Task SendAsync(EmailMessage email, string messageId, CancellationToken cancellationToken);
}