using Microsoft.EntityFrameworkCore;
using OrderFlow.Application.Abstractions;
using OrderFlow.Application.Events;
using OrderFlow.Domain.Abstractions;
using OrderFlow.Domain.Aggregates;
using OrderFlow.Domain.ValueObjects;

namespace OrderFlow.Infrastructure.Persistence;

public sealed partial class OrdersDbContext : DbContext, IOrdersUnitOfWork
{
    private readonly IEnumerable<IIntegrationEventMapper> _eventMappers;

    public OrdersDbContext(
        DbContextOptions<OrdersDbContext> options,
        IEnumerable<IIntegrationEventMapper> eventMappers)
        : base(options)
    {
        _eventMappers = eventMappers;
    }

    public DbSet<Order> Orders => Set<Order>();
    public DbSet<OutboxMessage> OutboxMessages => Set<OutboxMessage>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        base.OnModelCreating(modelBuilder);
        modelBuilder.ApplyConfigurationsFromAssembly(typeof(OrdersDbContext).Assembly);
    }

    public override int SaveChanges(bool acceptAllChangesOnSuccess)
    {
        var (eventSources, outboxMessages) = PrepareOutboxMessages();

        try
        {
            var result = base.SaveChanges(acceptAllChangesOnSuccess);
            ClearDomainEvents(eventSources);
            return result;
        }
        catch
        {
            DetachOutboxMessages(outboxMessages);
            throw;
        }
    }

    public override async Task<int> SaveChangesAsync(
        bool acceptAllChangesOnSuccess,
        CancellationToken cancellationToken = default)
    {
        var (eventSources, outboxMessages) = PrepareOutboxMessages();

        try
        {
            var result = await base.SaveChangesAsync(acceptAllChangesOnSuccess, cancellationToken);
            ClearDomainEvents(eventSources);
            return result;
        }
        catch
        {
            DetachOutboxMessages(outboxMessages);
            throw;
        }
    }

    async Task IOrdersUnitOfWork.SaveChangesAsync(CancellationToken cancellationToken)
    {
        try
        {
            await SaveChangesAsync(acceptAllChangesOnSuccess: true, cancellationToken);
        }
        catch (DbUpdateConcurrencyException ex)
        {
            throw new ConcurrencyConflictException("The order was modified by another operation.", ex);
        }
    }

    private (List<AggregateRoot<OrderId>> EventSources, List<OutboxMessage> OutboxMessages) PrepareOutboxMessages()
    {
        var eventSources = ChangeTracker
            .Entries<AggregateRoot<OrderId>>()
            .Select(entry => entry.Entity)
            .Where(entity => entity.DomainEvents.Count > 0)
            .ToList();

        var outboxMessages = eventSources
            .SelectMany(entity => entity.DomainEvents)
            .Select(MapToOutboxMessage)
            .ToList();

        if (outboxMessages.Count > 0)
            OutboxMessages.AddRange(outboxMessages);

        return (eventSources, outboxMessages);
    }

    private static void ClearDomainEvents(IEnumerable<AggregateRoot<OrderId>> eventSources)
    {
        foreach (var source in eventSources)
            source.ClearDomainEvents();
    }

    private void DetachOutboxMessages(IEnumerable<OutboxMessage> outboxMessages)
    {
        foreach (var message in outboxMessages)
            Entry(message).State = EntityState.Detached;
    }

    public void Add(Order order) => Orders.Add(order);

    public Task<Order?> FindAsync(OrderId orderId, CancellationToken cancellationToken = default) =>
        Orders.Include(o => o.Items)
            .FirstOrDefaultAsync(o => o.Id == orderId, cancellationToken);

    public Task<Order?> FindReadOnlyAsync(OrderId orderId, CancellationToken cancellationToken = default) =>
        Orders.AsNoTracking()
            .Include(o => o.Items)
            .FirstOrDefaultAsync(o => o.Id == orderId, cancellationToken);

    public void SetOriginalRowVersion(Order order, byte[] rowVersion) =>
        Entry(order).Property(o => o.RowVersion).OriginalValue = rowVersion;

    public void ClearChangeTracker() => ChangeTracker.Clear();

    private OutboxMessage MapToOutboxMessage(IDomainEvent domainEvent)
    {
        var mapper = _eventMappers.FirstOrDefault(m => m.CanMap(domainEvent))
            ?? throw new InvalidOperationException(
                $"No IIntegrationEventMapper registered for domain event '{domainEvent.GetType().Name}'.");

        var envelope = mapper.Map(domainEvent);

        return new OutboxMessage
        {
            Id = Guid.NewGuid(),
            EventType = envelope.EventType,
            Payload = envelope.Payload,
            Region = envelope.Region,
            OccurredAtUtc = envelope.OccurredAtUtc
        };
    }
}