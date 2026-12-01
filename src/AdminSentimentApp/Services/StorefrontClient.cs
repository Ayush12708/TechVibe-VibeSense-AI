using System.Net.Http.Json;
using System.Text.Json;
using AdminSentimentApp.Models;

namespace AdminSentimentApp.Services;

public class StorefrontClient
{
    private readonly HttpClient _http;
    private readonly ILogger<StorefrontClient> _logger;

    public StorefrontClient(HttpClient http, ILogger<StorefrontClient> logger)
    {
        _http = http;
        _http.Timeout = TimeSpan.FromSeconds(15);
        _logger = logger;
    }

    public async Task<(bool Connected, StoreHealthDto? Health, string? Error)> CheckHealthAsync(AnalyzerSettings settings)
    {
        try
        {
            using var req = new HttpRequestMessage(HttpMethod.Get, $"{settings.StorefrontBaseUrl}/api/store/health");
            req.Headers.TryAddWithoutValidation("X-Store-Api-Key", settings.SharedApiKey);
            using var res = await _http.SendAsync(req);
            if (!res.IsSuccessStatusCode)
            {
                return (false, null, $"HTTP {(int)res.StatusCode} from Storefront");
            }
            var health = await res.Content.ReadFromJsonAsync<StoreHealthDto>();
            return (true, health, null);
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Storefront health check failed");
            return (false, null, ex.Message);
        }
    }

    public async Task<StoreStatsDto?> FetchStatsAsync(AnalyzerSettings settings)
    {
        try
        {
            using var req = new HttpRequestMessage(HttpMethod.Get, $"{settings.StorefrontBaseUrl}/api/store/stats");
            req.Headers.TryAddWithoutValidation("X-Store-Api-Key", settings.SharedApiKey);
            using var res = await _http.SendAsync(req);
            if (!res.IsSuccessStatusCode) return null;
            return await res.Content.ReadFromJsonAsync<StoreStatsDto>();
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Failed to fetch stats from Storefront");
            return null;
        }
    }

    public async Task<List<StoreProductDto>> FetchProductsAsync(AnalyzerSettings settings)
    {
        try
        {
            using var req = new HttpRequestMessage(HttpMethod.Get, $"{settings.StorefrontBaseUrl}/api/store/products");
            req.Headers.TryAddWithoutValidation("X-Store-Api-Key", settings.SharedApiKey);
            using var res = await _http.SendAsync(req);
            if (!res.IsSuccessStatusCode) return new List<StoreProductDto>();
            return await res.Content.ReadFromJsonAsync<List<StoreProductDto>>() ?? new List<StoreProductDto>();
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Failed to fetch products from Storefront");
            return new List<StoreProductDto>();
        }
    }

    public async Task<(bool Ok, string Message)> UpsertProductAsync(AnalyzerSettings settings, object productPayload)
    {
        try
        {
            using var req = new HttpRequestMessage(HttpMethod.Post, $"{settings.StorefrontBaseUrl}/api/store/products");
            req.Headers.TryAddWithoutValidation("X-Store-Api-Key", settings.SharedApiKey);
            req.Content = JsonContent.Create(productPayload);
            using var res = await _http.SendAsync(req);
            if (!res.IsSuccessStatusCode)
            {
                var err = await res.Content.ReadAsStringAsync();
                return (false, $"HTTP {(int)res.StatusCode}: {err}");
            }
            return (true, "Product saved and synced to live Storefront.");
        }
        catch (Exception ex)
        {
            return (false, ex.Message);
        }
    }

    public async Task<(bool Ok, string Message)> TriggerRealCatalogSyncAsync(AnalyzerSettings settings)
    {
        try
        {
            using var req = new HttpRequestMessage(HttpMethod.Post, $"{settings.StorefrontBaseUrl}/api/store/sync-real-catalog");
            req.Headers.TryAddWithoutValidation("X-Store-Api-Key", settings.SharedApiKey);
            using var res = await _http.SendAsync(req);
            if (!res.IsSuccessStatusCode)
            {
                return (false, $"HTTP {(int)res.StatusCode} from Storefront");
            }
            using var doc = JsonDocument.Parse(await res.Content.ReadAsStringAsync());
            var ok = doc.RootElement.TryGetProperty("ok", out var okEl) && okEl.GetBoolean();
            var msg = doc.RootElement.TryGetProperty("message", out var msgEl) ? msgEl.GetString() ?? "Synced." : "Synced.";
            return (ok, msg);
        }
        catch (Exception ex)
        {
            return (false, ex.Message);
        }
    }

    public async Task<List<StoreOrderDto>> FetchOrdersAsync(AnalyzerSettings settings)
    {
        try
        {
            using var req = new HttpRequestMessage(HttpMethod.Get, $"{settings.StorefrontBaseUrl}/api/store/orders");
            req.Headers.TryAddWithoutValidation("X-Store-Api-Key", settings.SharedApiKey);
            using var res = await _http.SendAsync(req);
            if (!res.IsSuccessStatusCode) return new List<StoreOrderDto>();
            return await res.Content.ReadFromJsonAsync<List<StoreOrderDto>>() ?? new List<StoreOrderDto>();
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Failed to fetch orders from Storefront");
            return new List<StoreOrderDto>();
        }
    }

    public async Task<(bool Ok, string Message)> UpdateOrderStatusAsync(AnalyzerSettings settings, string orderId, string status)
    {
        try
        {
            using var req = new HttpRequestMessage(HttpMethod.Put, $"{settings.StorefrontBaseUrl}/api/store/orders/{Uri.EscapeDataString(orderId)}/status");
            req.Headers.TryAddWithoutValidation("X-Store-Api-Key", settings.SharedApiKey);
            req.Content = JsonContent.Create(new { status });
            using var res = await _http.SendAsync(req);
            if (!res.IsSuccessStatusCode) return (false, $"HTTP {(int)res.StatusCode}");
            return (true, $"Order {orderId} updated to {status}.");
        }
        catch (Exception ex)
        {
            return (false, ex.Message);
        }
    }

    public async Task<(bool Success, List<StoreReviewDto> Reviews, string? Error)> FetchReviewsAsync(AnalyzerSettings settings, bool onlyPending)
    {
        try
        {
            var url = $"{settings.StorefrontBaseUrl}/api/store/reviews?onlyPending={onlyPending.ToString().ToLowerInvariant()}";
            using var req = new HttpRequestMessage(HttpMethod.Get, url);
            req.Headers.TryAddWithoutValidation("X-Store-Api-Key", settings.SharedApiKey);
            using var res = await _http.SendAsync(req);
            if (!res.IsSuccessStatusCode)
            {
                return (false, new List<StoreReviewDto>(), $"Storefront API returned HTTP {(int)res.StatusCode}");
            }
            var reviews = await res.Content.ReadFromJsonAsync<List<StoreReviewDto>>() ?? new List<StoreReviewDto>();
            return (true, reviews, null);
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Failed to fetch reviews from Storefront");
            return (false, new List<StoreReviewDto>(), ex.Message);
        }
    }

    public async Task<(bool Success, string? Error)> PublishCustomerFeedbackAsync(
        AnalyzerSettings settings,
        string reviewId,
        string sentimentLabel,
        double sentimentScore,
        string feedbackTitle,
        string feedbackMessage,
        string? couponOffered,
        List<string>? keyTopics = null,
        List<AspectSentiment>? aspects = null)
    {
        try
        {
            var url = $"{settings.StorefrontBaseUrl}/api/store/reviews/{Uri.EscapeDataString(reviewId)}/feedback";
            using var req = new HttpRequestMessage(HttpMethod.Post, url);
            req.Headers.TryAddWithoutValidation("X-Store-Api-Key", settings.SharedApiKey);
            req.Content = JsonContent.Create(new
            {
                sentimentLabel,
                sentimentScore,
                customerFeedbackTitle = feedbackTitle,
                customerFeedbackMessage = feedbackMessage,
                couponOffered,
                notifyCustomer = true,
                keyTopics,
                aspects = aspects?.Select(a => new { a.Aspect, a.Sentiment })
            });

            using var res = await _http.SendAsync(req);
            if (!res.IsSuccessStatusCode)
            {
                var body = await res.Content.ReadAsStringAsync();
                return (false, $"HTTP {(int)res.StatusCode}: {body}");
            }
            return (true, null);
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Failed to publish feedback back to Storefront for review {ReviewId}", reviewId);
            return (false, ex.Message);
        }
    }
}
