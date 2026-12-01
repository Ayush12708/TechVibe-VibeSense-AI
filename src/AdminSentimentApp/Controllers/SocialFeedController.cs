using System.Text.Json;
using AdminSentimentApp.Data;
using AdminSentimentApp.Models;
using AdminSentimentApp.Services;
using Microsoft.AspNetCore.Mvc;

namespace AdminSentimentApp.Controllers;

public class SocialFeedController : Controller
{
    private readonly SocialDataFetcherService _social;
    private readonly ReviewSyncPipeline _pipeline;
    private readonly AdminDataService _db;

    public SocialFeedController(
        SocialDataFetcherService social,
        ReviewSyncPipeline pipeline,
        AdminDataService db)
    {
        _social = social;
        _pipeline = pipeline;
        _db = db;
    }

    [HttpGet]
    public async Task<IActionResult> Index(string? query, string? source)
    {
        var q = string.IsNullOrWhiteSpace(query) ? "headphones" : query.Trim();
        var src = string.IsNullOrWhiteSpace(source) ? "all" : source.Trim().ToLowerInvariant();

        var (ok, items, msg) = await _social.FetchLiveSocialMentionsAsync(q, src);
        return View(new SocialFeedViewModel
        {
            Query = q,
            Source = src,
            FetchedItems = items,
            FetchSucceeded = ok,
            FetchStatusMessage = msg
        });
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> AnalyzeFetched(string query, string source, string? selectedJson)
    {
        if (string.IsNullOrWhiteSpace(selectedJson))
        {
            TempData["Error"] = "No social/review items selected to analyze.";
            return RedirectToAction(nameof(Index), new { query, source });
        }

        try
        {
            var items = JsonSerializer.Deserialize<List<SocialMentionItem>>(selectedJson, new JsonSerializerOptions
            {
                PropertyNameCaseInsensitive = true
            }) ?? new List<SocialMentionItem>();

            var (count, err) = await _pipeline.AnalyzeExternalMentionsAsync(items);
            if (!string.IsNullOrWhiteSpace(err) && count == 0)
            {
                TempData["Error"] = err;
            }
            else
            {
                TempData["Success"] = count > 0
                    ? $"Analyzed {count} real external item(s) with Gemini AI and generated seller insights!"
                    : "All selected items were already analyzed.";
            }
        }
        catch (Exception ex)
        {
            TempData["Error"] = $"Could not analyze items: {ex.Message}";
        }

        return RedirectToAction(nameof(Index), new { query, source });
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> ImportBulkCsv(string productName, string csvLines)
    {
        if (string.IsNullOrWhiteSpace(csvLines))
        {
            TempData["Error"] = "Please paste at least one review line.";
            return RedirectToAction(nameof(Index));
        }

        var prod = string.IsNullOrWhiteSpace(productName) ? "Imported Product" : productName.Trim();
        var lines = csvLines.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        var items = new List<SocialMentionItem>();
        int idx = 1;

        foreach (var line in lines.Take(25))
        {
            // Support "Rating,CustomerName,Title,Comment" or plain text line
            var parts = line.Split(',', 4, StringSplitOptions.TrimEntries);
            int rating = 3;
            string author = "CSV Customer";
            string title = $"Feedback #{idx}";
            string body = line;

            if (parts.Length >= 4 && int.TryParse(parts[0], out var parsedRating))
            {
                rating = Math.Clamp(parsedRating, 1, 5);
                author = string.IsNullOrWhiteSpace(parts[1]) ? author : parts[1];
                title = string.IsNullOrWhiteSpace(parts[2]) ? title : parts[2];
                body = parts[3];
            }

            items.Add(new SocialMentionItem
            {
                ExternalId = $"CSV-{Guid.NewGuid().ToString("N")[..8].ToUpperInvariant()}",
                Channel = "CSV Import",
                ProductHint = prod,
                Author = author,
                Title = title,
                Body = body,
                EstimatedRating = rating,
                CreatedAtUtc = DateTime.UtcNow
            });
            idx++;
        }

        var (analyzed, err) = await _pipeline.AnalyzeExternalMentionsAsync(items);
        if (!string.IsNullOrWhiteSpace(err) && analyzed == 0)
        {
            TempData["Error"] = err;
            return RedirectToAction(nameof(Index));
        }
        TempData["Success"] = $"Imported and analyzed {analyzed} review(s) for '{prod}'.";
        return RedirectToAction("Index", "Reviews", new { source = "CSV Import" });
    }
}
