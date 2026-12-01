using AdminSentimentApp.Data;
using AdminSentimentApp.Models;

namespace AdminSentimentApp.Services;

public class ReviewSyncPipeline
{
    private readonly AdminDataService _db;
    private readonly StorefrontClient _storeClient;
    private readonly GeminiSentimentService _gemini;
    private readonly ILogger<ReviewSyncPipeline> _logger;
    private readonly SemaphoreSlim _pipelineLock = new(1, 1);

    public ReviewSyncPipeline(
        AdminDataService db,
        StorefrontClient storeClient,
        GeminiSentimentService gemini,
        ILogger<ReviewSyncPipeline> logger)
    {
        _db = db;
        _storeClient = storeClient;
        _gemini = gemini;
        _logger = logger;
    }

    public async Task<SyncActivityLog> RunSyncAsync(string trigger = "AutoPoll", bool includeAlreadyProcessed = false)
    {
        await _pipelineLock.WaitAsync();
        try
        {
            var settings = await _db.GetSettingsAsync();
            if (string.IsNullOrWhiteSpace(settings.GeminiApiKey))
            {
                var noKeyLog = new SyncActivityLog
                {
                    Trigger = trigger,
                    ErrorsCount = 1,
                    EngineUsed = "Gemini Not Configured",
                    SummaryMessage = "Gemini API Key is not set. Add your key in Settings to analyze reviews."
                };
                if (trigger != "AutoPoll")
                {
                    await _db.AddSyncLogAsync(noKeyLog);
                }
                return noKeyLog;
            }

            var (success, reviews, error) = await _storeClient.FetchReviewsAsync(settings, onlyPending: !includeAlreadyProcessed);
            if (!success)
            {
                var errLog = new SyncActivityLog
                {
                    Trigger = trigger,
                    ErrorsCount = 1,
                    EngineUsed = settings.GeminiModel,
                    SummaryMessage = $"Storefront unreachable ({settings.StorefrontBaseUrl}): {error}"
                };
                await _db.AddSyncLogAsync(errLog);
                return errLog;
            }

            int analyzedCount = 0;
            int errorsCount = 0;
            string? lastError = null;
            string engineUsed = settings.GeminiModel;

            const int batchLimit = 12;
            var toProcess = new List<StoreReviewDto>();
            foreach (var review in reviews)
            {
                if (!includeAlreadyProcessed && await _db.HasAnalysisForReviewAsync(review.Id))
                    continue;
                toProcess.Add(review);
                if (toProcess.Count >= batchLimit) break;
            }

            foreach (var review in toProcess)
            {
                try
                {
                    var channel = string.IsNullOrWhiteSpace(review.Source) ? "Storefront" : review.Source;
                    var (ok, record, geminiErr) = await _gemini.AnalyzeReviewAsync(review, settings, channel);
                    if (!ok || record is null)
                    {
                        errorsCount++;
                        lastError = geminiErr;
                        continue;
                    }

                    engineUsed = record.AnalysisSource;

                    bool published = false;
                    if (settings.AutoPublishCustomerReply)
                    {
                        var (pubOk, pubErr) = await _storeClient.PublishCustomerFeedbackAsync(
                            settings,
                            review.Id,
                            record.SentimentLabel,
                            record.SentimentScore,
                            record.CustomerFeedbackTitle,
                            record.CustomerFeedbackMessage,
                            record.CouponOffered,
                            record.KeyTopics,
                            record.Aspects);

                        published = pubOk;
                        if (!pubOk)
                        {
                            _logger.LogWarning("Could not publish customer reply for {ReviewId}: {Err}", review.Id, pubErr);
                            errorsCount++;
                        }
                    }

                    record.CustomerFeedbackPublished = published;
                    record.CustomerFeedbackPublishedAtUtc = published ? DateTime.UtcNow : null;

                    var sellerItem = BuildSellerItem(review, record);
                    var dispatchLog = new CustomerDispatchLog
                    {
                        ReviewId = review.Id,
                        ProductId = review.ProductId,
                        ProductName = review.ProductName,
                        CustomerName = review.CustomerName,
                        CustomerEmail = review.CustomerEmail,
                        Subject = record.CustomerFeedbackTitle,
                        Message = record.CustomerFeedbackMessage,
                        CouponCode = record.CouponOffered,
                        SentimentLabel = record.SentimentLabel,
                        PublishedToStorefront = published,
                        DispatchedAtUtc = DateTime.UtcNow
                    };

                    await _db.UpsertAnalysisBundleAsync(record, sellerItem, dispatchLog);
                    analyzedCount++;
                }
                catch (Exception ex)
                {
                    _logger.LogError(ex, "Error processing review {ReviewId}", review.Id);
                    errorsCount++;
                    lastError = ex.Message;
                }
            }

            var log = new SyncActivityLog
            {
                Trigger = trigger,
                FetchedCount = reviews.Count,
                AnalyzedCount = analyzedCount,
                ErrorsCount = errorsCount,
                EngineUsed = engineUsed,
                SummaryMessage = analyzedCount > 0
                    ? $"Fetched {reviews.Count} review(s), analyzed {analyzedCount} with Gemini, sent customer & seller feedback."
                    : (errorsCount > 0
                        ? $"Fetched {reviews.Count} pending review(s); Gemini error: {lastError}"
                        : $"Polled Storefront ({reviews.Count} pending); everything up to date.")
            };

            if (analyzedCount > 0 || errorsCount > 0 || trigger != "AutoPoll")
            {
                await _db.AddSyncLogAsync(log);
            }
            return log;
        }
        finally
        {
            _pipelineLock.Release();
        }
    }

    public async Task<(int Analyzed, string? Error)> AnalyzeExternalMentionsAsync(List<SocialMentionItem> items)
    {
        await _pipelineLock.WaitAsync();
        try
        {
            var settings = await _db.GetSettingsAsync();
            if (string.IsNullOrWhiteSpace(settings.GeminiApiKey))
            {
                return (0, "Gemini API Key is not configured. Add your key in Settings first.");
            }

            int analyzed = 0;
            string? lastErr = null;

            foreach (var item in items)
            {
                if (await _db.HasAnalysisForReviewAsync(item.ExternalId))
                    continue;

                var dto = new StoreReviewDto
                {
                    Id = item.ExternalId,
                    ProductId = $"ext-{item.Channel.ToLowerInvariant()}",
                    ProductName = string.IsNullOrWhiteSpace(item.ProductHint) ? "Social Mention" : item.ProductHint,
                    CustomerName = item.Author,
                    CustomerEmail = $"{item.Channel.ToLowerInvariant()}@external",
                    Rating = item.EstimatedRating,
                    Title = item.Title,
                    Comment = item.Body,
                    IsVerifiedPurchase = false,
                    Source = item.Channel,
                    CreatedAtUtc = item.CreatedAtUtc
                };

                var (ok, record, err) = await _gemini.AnalyzeReviewAsync(dto, settings, item.Channel, item.ExternalUrl);
                if (!ok || record is null)
                {
                    lastErr = err;
                    continue;
                }

                record.CustomerFeedbackPublished = false;
                var sellerItem = BuildSellerItem(dto, record);
                await _db.UpsertAnalysisBundleAsync(record, sellerItem, null);
                analyzed++;
            }

            if (analyzed > 0)
            {
                await _db.AddSyncLogAsync(new SyncActivityLog
                {
                    Trigger = "SocialFeedImport",
                    FetchedCount = items.Count,
                    AnalyzedCount = analyzed,
                    EngineUsed = settings.GeminiModel,
                    SummaryMessage = $"Imported & analyzed {analyzed} real external item(s) with Gemini."
                });
            }

            return (analyzed, lastErr);
        }
        finally
        {
            _pipelineLock.Release();
        }
    }

    public async Task<(bool Ok, string Message)> ReanalyzeSingleAsync(string analysisId)
    {
        await _pipelineLock.WaitAsync();
        try
        {
            var existing = await _db.GetAnalysisByIdAsync(analysisId);
            if (existing is null) return (false, "Analysis record not found.");

            var settings = await _db.GetSettingsAsync();
            var dto = new StoreReviewDto
            {
                Id = existing.ReviewId,
                ProductId = existing.ProductId,
                ProductName = existing.ProductName,
                CustomerName = existing.CustomerName,
                CustomerEmail = existing.CustomerEmail,
                Rating = existing.Rating,
                Title = existing.ReviewTitle,
                Comment = existing.ReviewComment,
                IsVerifiedPurchase = existing.IsVerifiedPurchase,
                Source = existing.SourceChannel,
                CreatedAtUtc = existing.ReviewCreatedAtUtc
            };

            var (ok, record, err) = await _gemini.AnalyzeReviewAsync(dto, settings, existing.SourceChannel, existing.ExternalUrl);
            if (!ok || record is null)
            {
                return (false, err ?? "Gemini analysis failed.");
            }

            bool published = false;
            if (settings.AutoPublishCustomerReply && existing.SourceChannel is "Storefront" or "DummyJSON API")
            {
                var (pubOk, _) = await _storeClient.PublishCustomerFeedbackAsync(
                    settings,
                    dto.Id,
                    record.SentimentLabel,
                    record.SentimentScore,
                    record.CustomerFeedbackTitle,
                    record.CustomerFeedbackMessage,
                    record.CouponOffered,
                    record.KeyTopics,
                    record.Aspects);
                published = pubOk;
            }

            record.CustomerFeedbackPublished = published;
            record.CustomerFeedbackPublishedAtUtc = published ? DateTime.UtcNow : null;

            var sellerItem = BuildSellerItem(dto, record);
            var dispatchLog = existing.SourceChannel is "Storefront" or "DummyJSON API"
                ? new CustomerDispatchLog
                {
                    ReviewId = dto.Id,
                    ProductId = dto.ProductId,
                    ProductName = dto.ProductName,
                    CustomerName = dto.CustomerName,
                    CustomerEmail = dto.CustomerEmail,
                    Subject = record.CustomerFeedbackTitle,
                    Message = record.CustomerFeedbackMessage,
                    CouponCode = record.CouponOffered,
                    SentimentLabel = record.SentimentLabel,
                    PublishedToStorefront = published,
                    DispatchedAtUtc = DateTime.UtcNow
                }
                : null;

            await _db.UpsertAnalysisBundleAsync(record, sellerItem, dispatchLog);
            await _db.AddSyncLogAsync(new SyncActivityLog
            {
                Trigger = "Reanalyze",
                FetchedCount = 1,
                AnalyzedCount = 1,
                EngineUsed = record.AnalysisSource,
                SummaryMessage = $"Re-analyzed review {dto.Id} using {record.AnalysisSource}."
            });

            return (true, $"Re-analyzed using {record.AnalysisSource}.");
        }
        finally
        {
            _pipelineLock.Release();
        }
    }

    private static SellerFeedbackItem BuildSellerItem(StoreReviewDto review, SentimentAnalysisRecord record)
    {
        var ratingPart = record.Rating > 0 ? $" ({record.Rating}★)" : "";
        return new SellerFeedbackItem
        {
            ReviewId = review.Id,
            ProductId = review.ProductId,
            ProductName = review.ProductName,
            Priority = record.Urgency,
            Category = record.SellerCategory,
            AssignedTeam = InferTeam(record.SellerCategory),
            Title = $"[{record.SourceChannel}] {record.SentimentLabel}{ratingPart}: {record.ReviewTitle}",
            Summary = record.SellerSummary,
            RootCause = record.SellerRootCause,
            RecommendedActions = record.SellerActionItems,
            Status = record.SentimentLabel == "Positive" ? "Resolved" : "Open",
            CreatedAtUtc = DateTime.UtcNow,
            UpdatedAtUtc = DateTime.UtcNow
        };
    }

    private static string InferTeam(string category)
    {
        var c = category.ToLowerInvariant();
        if (c.Contains("ship") || c.Contains("packag") || c.Contains("deliver")) return "Logistics & Packaging";
        if (c.Contains("defect") || c.Contains("quality") || c.Contains("hardware")) return "QA Engineering";
        if (c.Contains("ux") || c.Contains("software") || c.Contains("app") || c.Contains("doc")) return "Software / Firmware";
        if (c.Contains("praise") || c.Contains("advocacy")) return "Merchandising";
        return "Customer Success";
    }
}
