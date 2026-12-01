using AdminSentimentApp.Data;
using AdminSentimentApp.Models;
using AdminSentimentApp.Services;
using Microsoft.AspNetCore.Mvc;

namespace AdminSentimentApp.Controllers;

public class DashboardController : Controller
{
    private readonly AdminDataService _db;
    private readonly StorefrontClient _storeClient;
    private readonly ReviewSyncPipeline _pipeline;

    public DashboardController(
        AdminDataService db,
        StorefrontClient storeClient,
        ReviewSyncPipeline pipeline)
    {
        _db = db;
        _storeClient = storeClient;
        _pipeline = pipeline;
    }

    public async Task<IActionResult> Index()
    {
        var settings = await _db.GetSettingsAsync();
        var analyses = await _db.GetAnalysesAsync();
        var sellerItems = await _db.GetSellerFeedbackAsync();
        var outbox = await _db.GetOutboxAsync();
        var syncLogs = await _db.GetSyncLogsAsync();
        var (connected, health, _) = await _storeClient.CheckHealthAsync(settings);
        var stats = connected ? await _storeClient.FetchStatsAsync(settings) : null;

        var topicCounts = analyses
            .SelectMany(a => a.KeyTopics)
            .GroupBy(t => t, StringComparer.OrdinalIgnoreCase)
            .OrderByDescending(g => g.Count())
            .Take(10)
            .ToDictionary(g => g.Key, g => g.Count());

        var channelCounts = analyses
            .GroupBy(a => string.IsNullOrWhiteSpace(a.SourceChannel) ? "Storefront" : a.SourceChannel)
            .OrderByDescending(g => g.Count())
            .ToDictionary(g => g.Key, g => g.Count());

        var posCount = analyses.Count(a => a.SentimentLabel == "Positive");
        var neuCount = analyses.Count(a => a.SentimentLabel == "Neutral");
        var negCount = analyses.Count(a => a.SentimentLabel == "Negative");
        var netIndex = analyses.Count > 0 ? Math.Round((posCount - negCount) * 100.0 / analyses.Count, 1) : 0;

        // Trend by review date (last 7 distinct dates)
        var trendGroups = analyses
            .GroupBy(a => a.ReviewCreatedAtUtc.Date)
            .OrderBy(g => g.Key)
            .TakeLast(10)
            .ToList();

        // Aspect sentiment breakdown
        var aspectGroups = analyses
            .SelectMany(a => a.Aspects)
            .GroupBy(a => a.Aspect, StringComparer.OrdinalIgnoreCase)
            .OrderByDescending(g => g.Count())
            .Take(6)
            .ToList();

        // Rating distribution 1★..5★
        var ratingDist = Enumerable.Range(1, 5)
            .Select(star => analyses.Count(a => a.Rating == star))
            .ToList();

        var ratedAnalyses = analyses.Where(a => a.Rating > 0).ToList();
        var vm = new DashboardViewModel
        {
            TotalAnalyzed = analyses.Count,
            PositiveCount = posCount,
            NeutralCount = neuCount,
            NegativeCount = negCount,
            NetSentimentIndex = netIndex,
            AverageSentimentScore = analyses.Count > 0 ? Math.Round(analyses.Average(a => a.SentimentScore), 2) : 0,
            AverageRating = ratedAnalyses.Count > 0 ? Math.Round(ratedAnalyses.Average(a => a.Rating), 2) : 0,
            VerifiedBuyerPercent = analyses.Count > 0 ? Math.Round(analyses.Count(a => a.IsVerifiedPurchase) * 100.0 / analyses.Count, 0) : 0,
            OpenSellerAlerts = sellerItems.Count(s => s.Status != "Resolved"),
            CriticalAlerts = sellerItems.Count(s => s.Status != "Resolved" && (s.Priority == "Critical" || s.Priority == "High")),
            CustomerRepliesSent = outbox.Count(o => o.PublishedToStorefront),
            CouponsIssuedCount = outbox.Count(o => !string.IsNullOrWhiteSpace(o.CouponCode)),
            StorefrontPendingCount = health?.PendingAiReviewCount ?? 0,
            StorefrontConnected = connected,
            GeminiConfigured = !string.IsNullOrWhiteSpace(settings.GeminiApiKey),
            StorefrontRevenue = stats?.TotalRevenue ?? 0m,
            StorefrontOrdersCount = stats?.TotalOrders ?? health?.OrderCount ?? 0,
            StorefrontProductsCount = stats?.TotalProducts ?? health?.ProductCount ?? 0,
            LowStockProductsCount = stats?.LowStockCount ?? 0,
            Settings = settings,
            RecentAnalyses = analyses.Take(7).ToList(),
            TopUrgentSellerItems = sellerItems
                .Where(s => s.Status != "Resolved")
                .OrderBy(s => PriorityRank(s.Priority))
                .Take(5)
                .ToList(),
            RecentSyncLogs = syncLogs.Take(6).ToList(),
            TopTopics = topicCounts,
            ChannelCounts = channelCounts,
            ProductHealth = BuildProductHealth(analyses),
            TrendLabels = trendGroups.Select(g => g.Key.ToString("MMM dd")).ToList(),
            TrendPositive = trendGroups.Select(g => g.Count(x => x.SentimentLabel == "Positive")).ToList(),
            TrendNeutral = trendGroups.Select(g => g.Count(x => x.SentimentLabel == "Neutral")).ToList(),
            TrendNegative = trendGroups.Select(g => g.Count(x => x.SentimentLabel == "Negative")).ToList(),
            RatingDistribution = ratingDist,
            AspectLabels = aspectGroups.Select(g => g.Key).ToList(),
            AspectPositive = aspectGroups.Select(g => g.Count(x => x.Sentiment == "Positive")).ToList(),
            AspectNegative = aspectGroups.Select(g => g.Count(x => x.Sentiment == "Negative")).ToList()
        };

        return View(vm);
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> SyncNow()
    {
        var log = await _pipeline.RunSyncAsync("Manual");
        if (log.ErrorsCount > 0 && log.AnalyzedCount == 0)
        {
            TempData["Error"] = log.SummaryMessage;
        }
        else
        {
            TempData["Success"] = log.SummaryMessage;
        }
        return RedirectToAction(nameof(Index));
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> SyncRealCatalogAndAnalyze()
    {
        var settings = await _db.GetSettingsAsync();
        var (ok, msg) = await _storeClient.TriggerRealCatalogSyncAsync(settings);
        if (!ok)
        {
            TempData["Error"] = $"Could not sync live catalog: {msg}";
            return RedirectToAction(nameof(Index));
        }
        var log = await _pipeline.RunSyncAsync("RealCatalogSync");
        TempData["Success"] = $"{msg} | {log.SummaryMessage}";
        return RedirectToAction(nameof(Index));
    }

    [HttpGet]
    public IActionResult Error() => View(new ErrorViewModel { RequestId = HttpContext.TraceIdentifier });

    public static List<ProductHealthSummary> BuildProductHealth(List<SentimentAnalysisRecord> analyses)
    {
        return analyses
            .GroupBy(a => new { a.ProductId, a.ProductName })
            .Select(g => new ProductHealthSummary
            {
                ProductId = g.Key.ProductId,
                ProductName = g.Key.ProductName,
                ReviewCount = g.Count(),
                AverageRating = g.Any(x => x.Rating > 0) ? Math.Round(g.Where(x => x.Rating > 0).Average(x => x.Rating), 1) : 0,
                AverageSentimentScore = Math.Round(g.Average(x => x.SentimentScore), 2),
                PositiveCount = g.Count(x => x.SentimentLabel == "Positive"),
                NegativeCount = g.Count(x => x.SentimentLabel == "Negative"),
                DominantTopic = g.SelectMany(x => x.KeyTopics)
                    .GroupBy(t => t)
                    .OrderByDescending(t => t.Count())
                    .Select(t => t.Key)
                    .FirstOrDefault() ?? "general"
            })
            .OrderBy(p => p.AverageSentimentScore)
            .ToList();
    }

    private static int PriorityRank(string priority) => priority switch
    {
        "Critical" => 0,
        "High" => 1,
        "Medium" => 2,
        _ => 3
    };
}
