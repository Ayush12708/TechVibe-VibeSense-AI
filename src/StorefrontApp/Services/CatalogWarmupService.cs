using StorefrontApp.Data;

namespace StorefrontApp.Services;

public class CatalogWarmupService : BackgroundService
{
    private readonly StoreDataService _store;
    private readonly RealCatalogFetcherService _fetcher;
    private readonly ILogger<CatalogWarmupService> _logger;

    public CatalogWarmupService(
        StoreDataService store,
        RealCatalogFetcherService fetcher,
        ILogger<CatalogWarmupService> logger)
    {
        _store = store;
        _fetcher = fetcher;
        _logger = logger;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        try
        {
            await Task.Delay(TimeSpan.FromMilliseconds(500), stoppingToken);
            var products = await _store.GetProductsAsync();
            if (products.Count == 0)
            {
                var result = await _fetcher.SyncFromDummyJsonAsync(stoppingToken);
                _logger.LogInformation("Initial live catalog fetch: {Message}", result.Message);
            }
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
        {
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Initial live catalog fetch failed");
        }
    }
}
