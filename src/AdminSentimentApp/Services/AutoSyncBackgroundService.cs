using AdminSentimentApp.Data;

namespace AdminSentimentApp.Services;

public class AutoSyncBackgroundService : BackgroundService
{
    private readonly AdminDataService _db;
    private readonly ReviewSyncPipeline _pipeline;
    private readonly ILogger<AutoSyncBackgroundService> _logger;

    public AutoSyncBackgroundService(
        AdminDataService db,
        ReviewSyncPipeline pipeline,
        ILogger<AutoSyncBackgroundService> logger)
    {
        _db = db;
        _pipeline = pipeline;
        _logger = logger;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        // Give StorefrontApp a moment to start when both launch concurrently
        await Task.Delay(TimeSpan.FromSeconds(3), stoppingToken);

        while (!stoppingToken.IsCancellationRequested)
        {
            int intervalSeconds = 15;
            try
            {
                var settings = await _db.GetSettingsAsync();
                intervalSeconds = Math.Clamp(settings.PollingIntervalSeconds, 5, 300);

                if (settings.AutoSyncEnabled)
                {
                    await _pipeline.RunSyncAsync("AutoPoll");
                }
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                break;
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Unhandled exception in AutoSyncBackgroundService");
            }

            await Task.Delay(TimeSpan.FromSeconds(intervalSeconds), stoppingToken);
        }
    }
}
