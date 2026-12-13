using EnterpriseFlow.Domain.Notifications;

namespace EnterpriseFlow.UnitTests;

public class OutboxMessageTests
{
    private static readonly DateTime Now = new(2026, 12, 13, 10, 0, 0, DateTimeKind.Utc);

    [Fact]
    public void Each_failure_waits_longer_and_the_message_gives_up_after_10_attempts()
    {
        var message = OutboxMessage.Create(Guid.NewGuid(), OutboxMessage.EmailType, "{}", Now);

        TimeSpan[] expected =
        [
            TimeSpan.FromSeconds(10), TimeSpan.FromSeconds(30), TimeSpan.FromMinutes(2), TimeSpan.FromMinutes(10),
            TimeSpan.FromHours(1), TimeSpan.FromHours(1), TimeSpan.FromHours(1), TimeSpan.FromHours(1), TimeSpan.FromHours(1)
        ];
        foreach (var delay in expected)
        {
            message.RecordFailure("Connection refused", Now);
            Assert.Equal(OutboxStatus.Pending, message.Status);
            Assert.Equal(Now + delay, message.NextAttemptAt);
        }

        message.RecordFailure("Connection refused", Now); // the 10th failure
        Assert.Equal(OutboxStatus.Failed, message.Status);
        Assert.Equal(10, message.Attempts);
        Assert.Equal("Connection refused", message.LastError);
    }

    [Fact]
    public void A_processed_message_records_when_and_clears_the_error()
    {
        var message = OutboxMessage.Create(Guid.NewGuid(), OutboxMessage.EmailType, "{}", Now);
        message.RecordFailure("Connection refused", Now);

        message.MarkProcessed(Now.AddMinutes(1));

        Assert.Equal(OutboxStatus.Processed, message.Status);
        Assert.Equal(Now.AddMinutes(1), message.ProcessedAt);
        Assert.Null(message.LastError);
    }
}