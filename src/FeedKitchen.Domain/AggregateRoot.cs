namespace FeedKitchen.Domain;

/// <summary>
/// Base class of event-sourced aggregates. An aggregate changes only by raising events: <see cref="Raise"/>
/// applies an event to the state and queues it to be stored, and <see cref="Replay"/> applies events that were
/// stored before. The concrete aggregate implements <see cref="Apply"/>, which is the only place that mutates state.
/// </summary>
/// <typeparam name="TEvent">The base type of the events of the aggregate.</typeparam>
public abstract class AggregateRoot<TEvent>
    where TEvent : class
{
    private readonly List<TEvent> _pendingEvents = [];

    public string Id { get; protected set; } = string.Empty;

    /// <summary>
    /// Number of applied events, including those not stored yet.
    /// </summary>
    public int Version { get; private set; }

    /// <summary>
    /// The version that was loaded from the event store: what to expect when appending the pending events.
    /// </summary>
    public int ExpectedVersion => Version - _pendingEvents.Count;

    /// <summary>
    /// Events raised since the aggregate was created or loaded and not stored yet.
    /// </summary>
    public IReadOnlyList<TEvent> PendingEvents => _pendingEvents;

    /// <summary>
    /// Called after the pending events were stored.
    /// </summary>
    public void MarkEventsAsStored()
    {
        _pendingEvents.Clear();
    }

    /// <summary>
    /// Changes the state of the aggregate by a new event that is going to be stored.
    /// </summary>
    protected void Raise(TEvent @event)
    {
        Replay(@event);
        _pendingEvents.Add(@event);
    }

    /// <summary>
    /// Changes the state of the aggregate by an event that is already stored.
    /// </summary>
    protected void Replay(TEvent @event)
    {
        Apply(@event);
        Version++;
    }

    /// <summary>
    /// Changes the state according to an event. Must not validate or decide anything: events are facts.
    /// </summary>
    protected abstract void Apply(TEvent @event);
}
