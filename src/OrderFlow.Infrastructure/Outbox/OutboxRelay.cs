using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using OrderFlow.Application.Messaging;
using OrderFlow.Infrastructure.Persistence;

namespace OrderFlow.Infrastructure.Outbox;

public sealed class OutboxRelay
{
    public const int MaxRetries = 5;

    private static readonly TimeSpan LeaseDuration = TimeSpan.FromMinutes(1);
    private static readonly TimeSpan BaseBackoff = TimeSpan.FromSeconds(30);
    private static readonly TimeSpan MaxBackoff = TimeSpan.FromMinutes(15);

    private readonly OrdersDbContext _db;
    private readonly IOrderEventsPublisher _publisher;
    private readonly ILogger<OutboxRelay> _logger;
    private readonly string _workerId = $"{Environment.MachineName}:{Environment.ProcessId}:{Guid.NewGuid():N}";

    public OutboxRelay(
        OrdersDbContext db,
        IOrderEventsPublisher publisher,
        ILogger<OutboxRelay>? logger = null)
    {
        _db = db;
        _publisher = publisher;
        _logger = logger ?? NullLogger<OutboxRelay>.Instance;
    }

    public async Task<int> DispatchPendingAsync(int batchSize = 20, CancellationToken cancellationToken = default)
    {
        var now = DateTime.UtcNow;
        var candidateIds = await _db.OutboxMessages
            .AsNoTracking()
            .Where(m => m.ProcessedAtUtc == null
                && m.DeadLetteredAtUtc == null
                && (m.NextAttemptAtUtc == null || m.NextAttemptAtUtc <= now)
                && (m.ClaimedUntilUtc == null || m.ClaimedUntilUtc <= now))
            .OrderBy(m => m.OccurredAtUtc)
            .Select(m => m.Id)
            .Take(batchSize)
            .ToListAsync(cancellationToken);

        if (candidateIds.Count == 0)
            return 0;

        var leaseUntil = now + LeaseDuration;
        var claimedIds = new List<Guid>();

        foreach (var id in candidateIds)
        {
            var claimed = await _db.OutboxMessages
                .Where(m => m.Id == id
                    && m.ProcessedAtUtc == null
                    && m.DeadLetteredAtUtc == null
                    && (m.NextAttemptAtUtc == null || m.NextAttemptAtUtc <= now)
                    && (m.ClaimedUntilUtc == null || m.ClaimedUntilUtc <= now))
                .ExecuteUpdateAsync(setters => setters
                    .SetProperty(m => m.ClaimedBy, _workerId)
                    .SetProperty(m => m.ClaimedUntilUtc, leaseUntil),
                    cancellationToken);

            if (claimed == 1)
                claimedIds.Add(id);
        }

        if (claimedIds.Count == 0)
            return 0;

        _db.ChangeTracker.Clear();

        var batch = await _db.OutboxMessages
            .Where(m => claimedIds.Contains(m.Id))
            .OrderBy(m => m.OccurredAtUtc)
            .ToListAsync(cancellationToken);

        var dispatched = 0;

        try
        {
            foreach (var msg in batch)
            {
                try
                {
                    await _publisher.PublishAsync(
                        new OutboxDispatchMessage(msg.Id.ToString(), msg.EventType, msg.Region, msg.Payload),
                        cancellationToken);

                    msg.ProcessedAtUtc = DateTime.UtcNow;
                    msg.Error = null;
                    msg.NextAttemptAtUtc = null;
                    msg.ClaimedBy = null;
                    msg.ClaimedUntilUtc = null;
                    dispatched++;
                    _logger.LogDebug(
                        "Published outbox message {MessageId} ({EventType}).",
                        msg.Id,
                        msg.EventType);
                }
                catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
                {
                    msg.ClaimedBy = null;
                    msg.ClaimedUntilUtc = null;
                    throw;
                }
                catch (Exception ex)
                {
                    msg.RetryCount++;
                    msg.Error = ex.Message.Length > 1000 ? ex.Message[..1000] : ex.Message;
                    msg.ClaimedBy = null;
                    msg.ClaimedUntilUtc = null;

                    var attemptTime = DateTime.UtcNow;
                    if (msg.RetryCount >= MaxRetries)
                    {
                        msg.DeadLetteredAtUtc = attemptTime;
                        msg.NextAttemptAtUtc = null;
                        _logger.LogError(
                            ex,
                            "Outbox message {MessageId} ({EventType}) moved to dead-letter after {RetryCount} attempts.",
                            msg.Id,
                            msg.EventType,
                            msg.RetryCount);
                    }
                    else
                    {
                        msg.NextAttemptAtUtc = attemptTime + CalculateBackoff(msg.RetryCount);
                        _logger.LogWarning(
                            ex,
                            "Publishing outbox message {MessageId} ({EventType}) failed; attempt {RetryCount} of {MaxRetries}.",
                            msg.Id,
                            msg.EventType,
                            msg.RetryCount,
                            MaxRetries);
                    }
                }
            }
        }
        finally
        {
            if (batch.Count > 0)
                await _db.SaveChangesAsync(CancellationToken.None);
        }

        return dispatched;
    }

    private static TimeSpan CalculateBackoff(int retryCount)
    {
        var delaySeconds = BaseBackoff.TotalSeconds * Math.Pow(2, retryCount - 1);
        return TimeSpan.FromSeconds(Math.Min(delaySeconds, MaxBackoff.TotalSeconds));
    }
}