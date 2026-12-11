namespace ShutterRfBridge.Weather;

/// <summary>
///     The latest nowcast, refreshed at most once per <see cref="Nowcast.StepLength" /> step, so callers may ask more
///     often. A refresh runs on its own, with its own <see cref="RefreshTimeout" />, so a caller that stops waiting
///     doesn't cancel it.
/// </summary>
public class NowcastCache : IDisposable
{
    /// <summary>
    ///     How long a refresh may take before it is given up: long enough to tell late answers from missing ones, far
    ///     below the time between steps.
    /// </summary>
    public static readonly TimeSpan RefreshTimeout = TimeSpan.FromMinutes(2);

    /// <summary>
    ///     How long a caller waits for a refresh: staying below the CCU's <c>curl -m 20</c> gets the CCU an answer
    ///     rather than nothing. A fetch that takes longer is logged.
    /// </summary>
    public static readonly TimeSpan WaitLimit = TimeSpan.FromSeconds(15);

    private readonly NowcastClient _client;
    private readonly Lock _lock = new();
    private readonly RainReportLog _log;
    private readonly CancellationTokenSource _stopping = new();
    private readonly TimeProvider _timeProvider;
    private CachedNowcast? _latest;
    private Task<Nowcast>? _refresh;

    public NowcastCache(NowcastClient client, TimeProvider timeProvider, RainReportLog log)
    {
        _client = client;
        _timeProvider = timeProvider;
        _log = log;
    }

    /// <summary>The latest nowcast fetched, or <see langword="null" /> before the first successful fetch.</summary>
    public Nowcast? Latest
    {
        get
        {
            lock (_lock)
            {
                return _latest?.Nowcast;
            }
        }
    }

    public void Dispose()
    {
        Dispose(true);
        GC.SuppressFinalize(this);
    }

    /// <summary>
    ///     The nowcast fetched in the current step: the cached one if there is one, else the result of the refresh
    ///     already running, or of a new one. A failed refresh throws what <see cref="GeoSphereRequest.DescribeFailure" />
    ///     describes.
    /// </summary>
    public Task<Nowcast> GetCurrentAsync(Coordinates coordinates)
    {
        var stepTime = Nowcast.StepTimeAt(_timeProvider.GetUtcNow());
        lock (_lock)
        {
            if (_latest is { } latest && latest.StepTime == stepTime)
            {
                return Task.FromResult(latest.Nowcast);
            }

            // A finished refresh either failed or fetched in an earlier step, so only a running one is reused.
            if (_refresh is null || _refresh.IsCompleted)
            {
                _refresh = RefreshAsync(coordinates, stepTime);
            }

            return _refresh;
        }
    }

    protected virtual void Dispose(bool disposing)
    {
        // Cancelled only here, so a second call finds it disposed already.
        if (!disposing || _stopping.IsCancellationRequested)
        {
            return;
        }

        _stopping.Cancel();
        _stopping.Dispose();
    }

    private async Task<Nowcast> RefreshAsync(Coordinates coordinates, DateTimeOffset stepTime)
    {
        var startTimestamp = _timeProvider.GetTimestamp();
        using var timeout = new CancellationTokenSource(RefreshTimeout, _timeProvider);
        using var cancellation = CancellationTokenSource.CreateLinkedTokenSource(timeout.Token, _stopping.Token);
        try
        {
            var nowcast = await _client.GetLatestRunAsync(coordinates, cancellation.Token);
            lock (_lock)
            {
                _latest = new CachedNowcast(nowcast, stepTime);
            }

            var duration = _timeProvider.GetElapsedTime(startTimestamp);
            if (duration > WaitLimit)
            {
                _log.RecordSlowFetch(WholeSeconds(duration));
            }

            return nowcast;
        }
        catch (Exception exception) when (!_stopping.IsCancellationRequested
                                          && _timeProvider.GetElapsedTime(startTimestamp) is var duration
                                          && duration > WaitLimit)
        {
            _log.RecordFailedSlowFetch(WholeSeconds(duration),
                GeoSphereRequest.DescribeFailure(exception) ?? exception.ToString());
            throw;
        }
    }

    // Whole seconds are precise enough to tell a late answer from a missing one.
    private static int WholeSeconds(TimeSpan duration) => (int)duration.TotalSeconds;

    // The nowcast with the step it was fetched in.
    private sealed record CachedNowcast(Nowcast Nowcast, DateTimeOffset StepTime);
}
