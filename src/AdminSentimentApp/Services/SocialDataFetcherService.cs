using System.Text.Json;
using AdminSentimentApp.Data;
using AdminSentimentApp.Models;

namespace AdminSentimentApp.Services;

public class SocialDataFetcherService
{
    private readonly HttpClient _http;
    private readonly AdminDataService _db;
    private readonly ILogger<SocialDataFetcherService> _logger;

    public SocialDataFetcherService(
        HttpClient http,
        AdminDataService db,
        ILogger<SocialDataFetcherService> logger)
    {
        _http = http;
        _http.Timeout = TimeSpan.FromSeconds(15);
        _db = db;
        _logger = logger;
    }

    public async Task<(bool Ok, List<SocialMentionItem> Items, string Message)> FetchLiveSocialMentionsAsync(
        string query,
        string source = "all",
        CancellationToken ct = default)
    {
        query = string.IsNullOrWhiteSpace(query) ? "macbook" : query.Trim();
        var items = new List<SocialMentionItem>();
        var errors = new List<string>();
        var existingAnalyses = await _db.GetAnalysesAsync();
        var existingIds = existingAnalyses.Select(a => a.ReviewId).ToHashSet(StringComparer.OrdinalIgnoreCase);

        if (source is "all" or "hackernews")
        {
            try
            {
                items.AddRange(await FetchHackerNewsAsync(query, ct));
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "HackerNews fetch failed");
                errors.Add($"HackerNews: {ex.Message}");
            }
        }

        if (source is "all" or "reddit")
        {
            try
            {
                items.AddRange(await FetchRedditAsync(query, ct));
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "Reddit fetch failed");
                errors.Add($"Reddit: {ex.Message}");
            }
        }

        foreach (var item in items)
        {
            item.AlreadyAnalyzed = existingIds.Contains(item.ExternalId);
        }

        var ordered = items.OrderByDescending(i => i.CreatedAtUtc).ToList();
        if (ordered.Count == 0 && errors.Count > 0)
        {
            return (false, ordered, $"Could not fetch live social feeds ({string.Join("; ", errors)}).");
        }

        var msg = ordered.Count > 0
            ? $"Fetched {ordered.Count} real social discussions for \"{query}\" across {ordered.Select(i => i.Channel).Distinct().Count()} live source(s)."
            : $"No live discussions found for \"{query}\".";
        return (true, ordered, msg);
    }

    private async Task<List<SocialMentionItem>> FetchHackerNewsAsync(string query, CancellationToken ct)
    {
        var results = new List<SocialMentionItem>();
        var url = $"https://hn.algolia.com/api/v1/search?query={Uri.EscapeDataString(query)}&tags=story&hitsPerPage=10";
        using var res = await _http.GetAsync(url, ct);
        if (!res.IsSuccessStatusCode) return results;

        using var doc = JsonDocument.Parse(await res.Content.ReadAsStringAsync(ct));
        if (!doc.RootElement.TryGetProperty("hits", out var hits)) return results;

        foreach (var hit in hits.EnumerateArray())
        {
            var id = hit.TryGetProperty("objectID", out var idEl) ? idEl.GetString() : Guid.NewGuid().ToString("N")[..8];
            var title = hit.TryGetProperty("title", out var tEl) ? tEl.GetString() ?? "" : "";
            var storyText = hit.TryGetProperty("story_text", out var stEl) && stEl.ValueKind == JsonValueKind.String
                ? StripHtml(stEl.GetString() ?? "")
                : "";
            var author = hit.TryGetProperty("author", out var aEl) ? aEl.GetString() ?? "hn_user" : "hn_user";
            var points = hit.TryGetProperty("points", out var pEl) && pEl.ValueKind == JsonValueKind.Number ? pEl.GetInt32() : 0;
            var createdUnix = hit.TryGetProperty("created_at_i", out var cEl) && cEl.ValueKind == JsonValueKind.Number ? cEl.GetInt64() : DateTimeOffset.UtcNow.ToUnixTimeSeconds();
            var itemUrl = hit.TryGetProperty("url", out var uEl) && uEl.ValueKind == JsonValueKind.String
                ? uEl.GetString()
                : $"https://news.ycombinator.com/item?id={id}";

            if (string.IsNullOrWhiteSpace(title)) continue;

            results.Add(new SocialMentionItem
            {
                ExternalId = $"SOC-HN-{id}",
                Channel = "HackerNews",
                ProductHint = query,
                Author = author,
                Title = title,
                Body = string.IsNullOrWhiteSpace(storyText) ? $"{title} ({points} points on Hacker News)" : storyText,
                EstimatedRating = 0,
                ExternalUrl = itemUrl,
                CreatedAtUtc = DateTimeOffset.FromUnixTimeSeconds(createdUnix).UtcDateTime
            });
        }

        return results;
    }

    private async Task<List<SocialMentionItem>> FetchRedditAsync(string query, CancellationToken ct)
    {
        var results = new List<SocialMentionItem>();
        var url = $"https://www.reddit.com/search.json?q={Uri.EscapeDataString(query)}&sort=new&limit=10";
        using var req = new HttpRequestMessage(HttpMethod.Get, url);
        req.Headers.TryAddWithoutValidation("User-Agent", "PulseSenseSentimentAnalyzer/1.0 (ASP.NET Core MVC)");
        using var res = await _http.SendAsync(req, ct);
        if (!res.IsSuccessStatusCode) return results;

        using var doc = JsonDocument.Parse(await res.Content.ReadAsStringAsync(ct));
        if (!doc.RootElement.TryGetProperty("data", out var data) ||
            !data.TryGetProperty("children", out var children))
        {
            return results;
        }

        foreach (var child in children.EnumerateArray())
        {
            if (!child.TryGetProperty("data", out var post)) continue;
            var id = post.TryGetProperty("id", out var idEl) ? idEl.GetString() ?? "" : "";
            var title = post.TryGetProperty("title", out var tEl) ? tEl.GetString() ?? "" : "";
            var selftext = post.TryGetProperty("selftext", out var sEl) ? sEl.GetString() ?? "" : "";
            var author = post.TryGetProperty("author", out var aEl) ? aEl.GetString() ?? "redditor" : "redditor";
            var sub = post.TryGetProperty("subreddit_name_prefixed", out var subEl) ? subEl.GetString() ?? "r/all" : "r/all";
            var permalink = post.TryGetProperty("permalink", out var pEl) ? pEl.GetString() ?? "" : "";
            var createdUnix = post.TryGetProperty("created_utc", out var cEl) && cEl.ValueKind == JsonValueKind.Number ? (long)cEl.GetDouble() : DateTimeOffset.UtcNow.ToUnixTimeSeconds();

            if (string.IsNullOrWhiteSpace(title)) continue;
            var body = string.IsNullOrWhiteSpace(selftext) ? $"{title} ({sub})" : (selftext.Length > 500 ? selftext[..497] + "..." : selftext);

            results.Add(new SocialMentionItem
            {
                ExternalId = $"SOC-RD-{id}",
                Channel = "Reddit",
                ProductHint = $"{query} ({sub})",
                Author = $"u/{author}",
                Title = title,
                Body = body,
                EstimatedRating = 0,
                ExternalUrl = string.IsNullOrWhiteSpace(permalink) ? null : $"https://www.reddit.com{permalink}",
                CreatedAtUtc = DateTimeOffset.FromUnixTimeSeconds(createdUnix).UtcDateTime
            });
        }

        return results;
    }

    private static string StripHtml(string html)
    {
        return System.Text.RegularExpressions.Regex.Replace(html, "<.*?>", " ")
            .Replace("&#x27;", "'")
            .Replace("&quot;", "\"")
            .Replace("&amp;", "&")
            .Trim();
    }
}
