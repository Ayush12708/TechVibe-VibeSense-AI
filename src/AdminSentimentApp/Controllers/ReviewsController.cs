using System.Text;
using AdminSentimentApp.Data;
using AdminSentimentApp.Models;
using AdminSentimentApp.Services;
using Microsoft.AspNetCore.Mvc;

namespace AdminSentimentApp.Controllers;

public class ReviewsController : Controller
{
    private readonly AdminDataService _db;
    private readonly StorefrontClient _storeClient;
    private readonly ReviewSyncPipeline _pipeline;
    private readonly GeminiSentimentService _gemini;

    public ReviewsController(
        AdminDataService db,
        StorefrontClient storeClient,
        ReviewSyncPipeline pipeline,
        GeminiSentimentService gemini)
    {
        _db = db;
        _storeClient = storeClient;
        _pipeline = pipeline;
        _gemini = gemini;
    }

    public async Task<IActionResult> Index(string? sentiment, string? urgency, string? source, string? q)
    {
        var analyses = await _db.GetAnalysesAsync();
        var settings = await _db.GetSettingsAsync();
        var sources = analyses
            .Select(a => string.IsNullOrWhiteSpace(a.SourceChannel) ? "Storefront" : a.SourceChannel)
            .Distinct()
            .OrderBy(s => s)
            .ToList();

        IEnumerable<SentimentAnalysisRecord> filtered = analyses;
        if (!string.IsNullOrWhiteSpace(sentiment))
            filtered = filtered.Where(a => a.SentimentLabel.Equals(sentiment, StringComparison.OrdinalIgnoreCase));
        if (!string.IsNullOrWhiteSpace(urgency))
            filtered = filtered.Where(a => a.Urgency.Equals(urgency, StringComparison.OrdinalIgnoreCase));
        if (!string.IsNullOrWhiteSpace(source))
            filtered = filtered.Where(a => (a.SourceChannel ?? "Storefront").Equals(source, StringComparison.OrdinalIgnoreCase));
        if (!string.IsNullOrWhiteSpace(q))
        {
            var term = q.Trim();
            filtered = filtered.Where(a =>
                a.ProductName.Contains(term, StringComparison.OrdinalIgnoreCase) ||
                a.CustomerName.Contains(term, StringComparison.OrdinalIgnoreCase) ||
                a.ReviewTitle.Contains(term, StringComparison.OrdinalIgnoreCase) ||
                a.ReviewComment.Contains(term, StringComparison.OrdinalIgnoreCase));
        }

        return View(new ReviewsListViewModel
        {
            Analyses = filtered.ToList(),
            SentimentFilter = sentiment,
            UrgencyFilter = urgency,
            SourceFilter = source,
            SearchQuery = q,
            AvailableSources = sources,
            GeminiConfigured = !string.IsNullOrWhiteSpace(settings.GeminiApiKey)
        });
    }

    public async Task<IActionResult> Details(string id)
    {
        var record = await _db.GetAnalysisByIdAsync(id);
        if (record is null) return NotFound();
        return View(record);
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Reanalyze(string id)
    {
        var (ok, msg) = await _pipeline.ReanalyzeSingleAsync(id);
        TempData[ok ? "Success" : "Error"] = msg;
        return RedirectToAction(nameof(Details), new { id });
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> RewriteReply(string id, string currentMessage, string tone)
    {
        var record = await _db.GetAnalysisByIdAsync(id);
        if (record is null) return NotFound();

        var settings = await _db.GetSettingsAsync();
        var (ok, rewritten, err) = await _gemini.RewriteCustomerReplyAsync(
            currentMessage,
            tone,
            record.ProductName,
            record.CustomerName,
            settings);

        return Json(new { ok, rewritten, error = err });
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> ResendCustomerReply(string id, string title, string message, string? couponOffered)
    {
        var record = await _db.GetAnalysisByIdAsync(id);
        if (record is null) return NotFound();

        var settings = await _db.GetSettingsAsync();
        var (ok, err) = await _storeClient.PublishCustomerFeedbackAsync(
            settings,
            record.ReviewId,
            record.SentimentLabel,
            record.SentimentScore,
            title,
            message,
            string.IsNullOrWhiteSpace(couponOffered) ? null : couponOffered.Trim(),
            record.KeyTopics,
            record.Aspects);

        await _db.UpdateCustomerReplyStatusAsync(id, title, message, couponOffered, ok);
        TempData[ok ? "Success" : "Error"] = ok
            ? "Updated customer feedback published to StorefrontApp!"
            : $"Could not reach StorefrontApp: {err}";

        return RedirectToAction(nameof(Details), new { id });
    }

    [HttpGet]
    public async Task<IActionResult> ExportCsv()
    {
        var analyses = await _db.GetAnalysesAsync();
        var sb = new StringBuilder();
        sb.AppendLine("ReviewId,SourceChannel,ProductName,CustomerName,Rating,SentimentLabel,SentimentScore,Urgency,Emotion,SellerCategory,SellerRootCause,CouponOffered,AnalyzedAtUtc");
        foreach (var a in analyses)
        {
            sb.AppendLine(string.Join(",",
                Csv(a.ReviewId),
                Csv(a.SourceChannel),
                Csv(a.ProductName),
                Csv(a.CustomerName),
                a.Rating,
                Csv(a.SentimentLabel),
                a.SentimentScore.ToString("0.00"),
                Csv(a.Urgency),
                Csv(a.PrimaryEmotion),
                Csv(a.SellerCategory),
                Csv(a.SellerRootCause),
                Csv(a.CouponOffered ?? ""),
                Csv(a.AnalyzedAtUtc.ToString("O"))));
        }

        return File(Encoding.UTF8.GetBytes(sb.ToString()), "text/csv", $"pulsesense-sentiment-{DateTime.UtcNow:yyyyMMdd}.csv");
    }

    private static string Csv(string val) => $"\"{(val ?? "").Replace("\"", "\"\"")}\"";
}
