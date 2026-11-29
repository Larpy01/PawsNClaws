using Microsoft.Extensions.Caching.Memory;
using PawsNClaws.Application.Features.Reports;
using PawsNClaws.Infastructure.Features.Reports;

namespace PawsNClaws.Local.Models;

internal sealed class CachedDashboardMetrics(IMemoryCache cache, IServiceScopeFactory scopes)
    : IDashboardMetrics, IDisposable
{
    private static readonly TimeSpan RefreshInterval = TimeSpan.FromSeconds(15);
    private readonly SemaphoreSlim operationsRefresh = new(1);
    private readonly SemaphoreSlim technicalRefresh = new(1);

    public Task<OperationsDashboard> OperationsAsync(DateTime nowUtc, CancellationToken token) =>
        GetAsync(nowUtc, operationsRefresh, (metrics, ct) => metrics.OperationsAsync(nowUtc, ct), token);

    public Task<TechnicalDashboard> TechnicalAsync(DateTime nowUtc, CancellationToken token) =>
        GetAsync(nowUtc, technicalRefresh, (metrics, ct) => metrics.TechnicalAsync(nowUtc, ct), token);

    private async Task<T> GetAsync<T>(DateTime nowUtc, SemaphoreSlim refresh,
        Func<DashboardMetrics, CancellationToken, Task<T>> load, CancellationToken token) where T : class
    {
        var key = (typeof(CachedDashboardMetrics), typeof(T), nowUtc.Ticks / RefreshInterval.Ticks);
        if (cache.TryGetValue<T>(key, out var cached) && cached is not null)
            return cached;

        await refresh.WaitAsync(token);
        try
        {
            if (cache.TryGetValue<T>(key, out cached) && cached is not null)
                return cached;

            await using var scope = scopes.CreateAsyncScope();
            var metrics = scope.ServiceProvider.GetRequiredService<DashboardMetrics>();
            var snapshot = await load(metrics, token);
            token.ThrowIfCancellationRequested();
            return cache.Set(key, snapshot, RefreshInterval);
        }
        finally
        {
            refresh.Release();
        }
    }

    public void Dispose()
    {
        operationsRefresh.Dispose();
        technicalRefresh.Dispose();
    }
}
