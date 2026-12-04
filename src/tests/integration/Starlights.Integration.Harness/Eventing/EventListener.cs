using Microsoft.Extensions.Logging;

namespace Starlights.Integration.Eventing;

/// <summary>
/// Buffers typed events from a subscription and supports independent, non-consuming observations.
/// </summary>
public sealed class EventListener : IAsyncDisposable
{
    private const int _capacity = 10000;
    private readonly Lock _gate = new();
    private readonly List<object> _events = [];
    private readonly CancellationToken _testCancellation;
    private readonly ILogger _logger;
    private readonly Func<ValueTask> _disposeSubscription;
    private TaskCompletionSource _changed = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private Exception? _failure;
    private int _waiters;
    private bool _disposed;

    internal EventListener(CancellationToken testCancellation, ILogger logger, Func<ValueTask> disposeSubscription)
    {
        _testCancellation = testCancellation;
        _logger = logger;
        _disposeSubscription = disposeSubscription;
    }

    /// <summary>
    /// Gets a snapshot of received events in capture order, without consuming them.
    /// </summary>
    public IReadOnlyList<object> Received
    {
        get
        {
            lock (_gate)
            {
                return Array.AsReadOnly(_events.ToArray());
            }
        }
    }

    /// <summary>
    /// Awaits at least count matching events in the current buffer, returning the first count matches.
    /// Earlier messages are included. The default timeout is thirty seconds, bounded by test cancellation.
    /// </summary>
    public async Task<IReadOnlyList<T>> EnsureObservationAsync<T>(
        Predicate<T>? predicate = null, int count = 1, TimeSpan timeout = default,
        CancellationToken cancellationToken = default) where T : class
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(count);
        if (count > _capacity)
        {
            throw new ArgumentOutOfRangeException(nameof(count), $"The listener holds at most {_capacity} events.");
        }
        if (timeout == default)
        {
            timeout = TimeSpan.FromSeconds(30);
        }
        if (timeout <= TimeSpan.Zero || timeout.TotalMilliseconds > uint.MaxValue - 1)
        {
            throw new ArgumentOutOfRangeException(nameof(timeout), "A finite positive timeout is required.");
        }

        using var cancellation = CancellationTokenSource.CreateLinkedTokenSource(_testCancellation, cancellationToken);
        cancellation.CancelAfter(timeout);
        cancellation.Token.ThrowIfCancellationRequested();
        lock (_gate)
        {
            ThrowIfUnavailable();
            _waiters++;
        }

        try
        {
            while (true)
            {
                cancellation.Token.ThrowIfCancellationRequested();
                Task changed;
                lock (_gate)
                {
                    ThrowIfUnavailable();
                    var matched = _events.OfType<T>().Where(item => predicate is null || predicate(item)).Take(count).ToArray();
                    if (matched.Length == count)
                    {
                        return Array.AsReadOnly(matched);
                    }
                    changed = _changed.Task;
                }
                await changed.WaitAsync(cancellation.Token);
            }
        }
        catch (OperationCanceledException) when (!_testCancellation.IsCancellationRequested && !cancellationToken.IsCancellationRequested)
        {
            int matched;
            int total;
            lock (_gate)
            {
                ThrowIfUnavailable();
                matched = _events.OfType<T>().Count(item => predicate is null || predicate(item));
                total = _events.Count;
            }
            var message = $"Timed out observing {typeof(T).Name}: matched {matched} of {count} expected events; " +
                $"received {total} events in the current observation window.";
            _logger.LogError("{Message}", message);
            throw new TimeoutException(message);
        }
        finally
        {
            lock (_gate)
            {
                _waiters--;
            }
        }
    }

    /// <summary>
    /// Gets a typed snapshot of captured events without consuming them.
    /// </summary>
    public IReadOnlyList<T> GetReceived<T>() where T : class
    {
        lock (_gate)
        {
            return Array.AsReadOnly(_events.OfType<T>().ToArray());
        }
    }

    /// <summary>
    /// Clears captured history for the next action. Active observations must finish first.
    /// </summary>
    public void ClearInvocations()
    {
        lock (_gate)
        {
            ThrowIfUnavailable();
            if (_waiters != 0)
            {
                throw new InvalidOperationException("Cannot clear events while observations are active.");
            }
            _events.Clear();
        }
    }

    internal void Record(object item)
    {
        lock (_gate)
        {
            if (_disposed || _failure is not null)
            {
                return;
            }
            if (_events.Count == _capacity)
            {
                Fail(new InvalidOperationException($"The listener exceeded its {_capacity}-event buffer."));
                return;
            }
            _events.Add(item);
            _logger.LogInformation("Received {EventType} notification; captured {Count} events.", item.GetType().Name, _events.Count);
            Pulse();
        }
    }

    internal void Fail(Exception exception)
    {
        lock (_gate)
        {
            if (_disposed || _failure is not null)
            {
                return;
            }
            _failure = exception;
            _logger.LogError("The event listener failed ({FailureType}).", exception.GetType().Name);
            Pulse();
        }
    }

    private void Pulse()
    {
        var changed = _changed;
        _changed = new(TaskCreationOptions.RunContinuationsAsynchronously);
        changed.TrySetResult();
    }

    private void ThrowIfUnavailable()
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        if (_failure is not null)
        {
            throw new InvalidOperationException("The event listener failed.", _failure);
        }
    }

    /// <summary>
    /// Ends the subscription and wakes pending observations without disposing the caller's HTTP client.
    /// </summary>
    public async ValueTask DisposeAsync()
    {
        lock (_gate)
        {
            if (_disposed)
            {
                return;
            }
            _disposed = true;
            Pulse();
        }
        await _disposeSubscription();
    }
}

/// <summary>
/// Provides a single-type view of a subscription with independent, non-consuming observations.
/// </summary>
public sealed class EventListener<T> : IAsyncDisposable where T : class
{
    private readonly EventListener _listener;

    internal EventListener(EventListener listener)
    {
        _listener = listener;
    }

    /// <summary>
    /// Gets a snapshot of received events in capture order, without consuming them.
    /// </summary>
    public IReadOnlyList<T> Received => _listener.GetReceived<T>();

    /// <summary>
    /// Awaits at least count matching events in the current buffer, returning the first count matches.
    /// Earlier messages are included. The default timeout is thirty seconds, bounded by test cancellation.
    /// </summary>
    public Task<IReadOnlyList<T>> EnsureObservationAsync(
        Predicate<T>? predicate = null, int count = 1, TimeSpan timeout = default,
        CancellationToken cancellationToken = default)
    {
        return _listener.EnsureObservationAsync(predicate, count, timeout, cancellationToken);
    }

    /// <summary>
    /// Clears captured history for the next action. Active observations must finish first.
    /// </summary>
    public void ClearInvocations()
    {
        _listener.ClearInvocations();
    }

    /// <summary>
    /// Ends the subscription without disposing the caller's HTTP client.
    /// </summary>
    public ValueTask DisposeAsync()
    {
        return _listener.DisposeAsync();
    }
}
