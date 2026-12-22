using System.Collections.Concurrent;
using EventGO.Application.Reservations;
using EventGO.Infrastructure.Reservations;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Xunit;

namespace EventGO.Tests;

public sealed class ReservationExpirationWorkerTests
{
    [Fact]
    public async Task Each_tick_resolves_and_disposes_a_new_scope()
    {
        var probe = new Probe();
        using var services = Services(probe);
        using var worker = Worker(services);
        await worker.StartAsync(CancellationToken.None);
        try { await probe.TwoCalls.Task.WaitAsync(TimeSpan.FromSeconds(10)); }
        finally { await worker.StopAsync(CancellationToken.None).WaitAsync(TimeSpan.FromSeconds(10)); }
        Assert.True(probe.ScopeIds.Distinct().Count() >= 2);
        Assert.Equal(probe.ScopeIds.Count, probe.Disposed);
        // StopAsync has joined the loop; completion is the synchronization point.
        Assert.True(worker.ExecuteTask!.IsCompleted);
    }

    [Fact]
    public async Task Disabled_interval_logs_warning_and_never_resolves_expiration_service()
    {
        var probe = new Probe();
        var log = new CapturingLogger();
        using var services = Services(probe);
        using var worker = Worker(services, log, TimeSpan.Zero);
        await worker.StartAsync(CancellationToken.None);
        await worker.ExecuteTask!.WaitAsync(TimeSpan.FromSeconds(10));
        Assert.Empty(probe.ScopeIds);
        Assert.Contains(log.Entries, x => x.Level == LogLevel.Warning);
        await worker.StopAsync(CancellationToken.None);
    }

    [Fact]
    public async Task Sweep_failure_is_logged_and_a_later_tick_still_runs()
    {
        var failure = new InvalidOperationException("Expected test sweep failure");
        var probe = new Probe { Failure = failure };
        var log = new CapturingLogger();
        using var services = Services(probe);
        using var worker = Worker(services, log);
        await worker.StartAsync(CancellationToken.None);
        try { await probe.TwoCalls.Task.WaitAsync(TimeSpan.FromSeconds(10)); }
        finally { await worker.StopAsync(CancellationToken.None).WaitAsync(TimeSpan.FromSeconds(10)); }
        Assert.Contains(log.Entries, x => x.Level == LogLevel.Error && ReferenceEquals(failure, x.Exception));
        Assert.True(probe.ScopeIds.Count >= 2);
        Assert.Equal(probe.ScopeIds.Count, probe.Disposed);
    }

    [Fact]
    public async Task Stop_propagates_cancellation_to_an_in_progress_sweep()
    {
        var probe = new Probe { WaitForCancellation = true };
        using var services = Services(probe);
        using var worker = Worker(services);
        await worker.StartAsync(CancellationToken.None);
        try { await probe.Entered.Task.WaitAsync(TimeSpan.FromSeconds(10)); }
        finally { await worker.StopAsync(CancellationToken.None).WaitAsync(TimeSpan.FromSeconds(10)); }
        Assert.True(probe.ObservedCancellation);
        Assert.Single(probe.ScopeIds);
        Assert.Equal(1, probe.Disposed);
        Assert.True(worker.ExecuteTask!.IsCompleted);
    }

    private static ServiceProvider Services(Probe probe) => new ServiceCollection()
        .AddSingleton(probe)
        .AddScoped<IReservationExpirationService, Sweep>()
        .BuildServiceProvider(validateScopes: true);

    private static ReservationExpirationWorker Worker(ServiceProvider services,
        CapturingLogger? log = null, TimeSpan? interval = null) => new(
            services.GetRequiredService<IServiceScopeFactory>(),
            Options.Create(new ReservationOptions { SweepInterval = interval ?? TimeSpan.FromMilliseconds(20) }),
            log ?? new CapturingLogger());

    private sealed class Probe
    {
        public ConcurrentQueue<Guid> ScopeIds { get; } = new();
        public TaskCompletionSource Entered { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public TaskCompletionSource TwoCalls { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public Exception? Failure { get; init; }
        public bool WaitForCancellation { get; init; }
        public bool ObservedCancellation { get; set; }
        public int Disposed;
    }

    // A scheduling boundary probe, not a replacement inventory implementation.
    private sealed class Sweep(Probe probe) : IReservationExpirationService, IDisposable
    {
        private readonly Guid id = Guid.NewGuid();
        public async Task<int> ExpireDueAsync(CancellationToken cancellationToken = default)
        {
            probe.ScopeIds.Enqueue(id);
            probe.Entered.TrySetResult();
            if (probe.ScopeIds.Count >= 2) probe.TwoCalls.TrySetResult();
            if (probe.WaitForCancellation)
            {
                try { await Task.Delay(Timeout.Infinite, cancellationToken); }
                catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
                {
                    probe.ObservedCancellation = true;
                    throw;
                }
            }
            if (probe.ScopeIds.Count == 1 && probe.Failure is { } failure) throw failure;
            return 0;
        }
        public void Dispose() => Interlocked.Increment(ref probe.Disposed);
    }

    private sealed class CapturingLogger : ILogger<ReservationExpirationWorker>
    {
        public ConcurrentQueue<(LogLevel Level, Exception? Exception)> Entries { get; } = new();
        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;
        public bool IsEnabled(LogLevel logLevel) => true;
        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state,
            Exception? exception, Func<TState, Exception?, string> formatter) => Entries.Enqueue((logLevel, exception));
    }
}
