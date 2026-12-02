using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using StorefrontApp.Data;
using StorefrontApp.Models;
using StorefrontApp.Services;

namespace StorefrontApp.Controllers.Api;

[AllowAnonymous]
[ApiController]
[Route("api/store")]
public class StoreApiController : ControllerBase
{
    private readonly StoreDataService _store;
    private readonly RealCatalogFetcherService _catalogFetcher;
    private readonly IConfiguration _config;

    public StoreApiController(
        StoreDataService store,
        RealCatalogFetcherService catalogFetcher,
        IConfiguration config)
    {
        _store = store;
        _catalogFetcher = catalogFetcher;
        _config = config;
    }

    private bool IsAuthorized()
    {
        var expectedKey = _config["StoreIntegration:ApiKey"];
        if (string.IsNullOrWhiteSpace(expectedKey)) return true;

        if (Request.Headers.TryGetValue("X-Store-Api-Key", out var provided) &&
            string.Equals(provided.ToString(), expectedKey, StringComparison.Ordinal))
        {
            return true;
        }
        return false;
    }

    [HttpGet("health")]
    public async Task<IActionResult> Health()
    {
        var products = await _store.GetProductsAsync();
        var reviews = await _store.GetReviewsAsync();
        var orders = await _store.GetOrdersAsync();

        return Ok(new
        {
            status = "Healthy",
            service = "TechVibe StorefrontApp",
            utcTime = DateTime.UtcNow,
            productCount = products.Count,
            orderCount = orders.Count,
            reviewCount = reviews.Count,
            pendingAiReviewCount = reviews.Count(r => !r.AiProcessed)
        });
    }

    [HttpGet("products")]
    public async Task<IActionResult> GetProducts()
    {
        if (!IsAuthorized()) return Unauthorized(new { error = "Invalid X-Store-Api-Key" });

        var products = await _store.GetProductsAsync();
        var reviews = await _store.GetReviewsAsync();
        var orders = await _store.GetOrdersAsync();

        var result = products.Select(p =>
        {
            var prodReviews = reviews.Where(r => r.ProductId == p.Id).ToList();
            var unitsSold = orders.SelectMany(o => o.Items).Where(i => i.ProductId == p.Id).Sum(i => i.Quantity);
            var revenue = orders.SelectMany(o => o.Items).Where(i => i.ProductId == p.Id).Sum(i => i.LineTotal);
            return new
            {
                p.Id,
                p.Sku,
                p.Name,
                p.Brand,
                p.Category,
                p.Price,
                p.OriginalPrice,
                p.StockQuantity,
                p.ImageUrl,
                p.Badge,
                p.ExternalSource,
                reviewCount = prodReviews.Count,
                averageRating = prodReviews.Count > 0 ? Math.Round(prodReviews.Average(r => r.Rating), 2) : 0.0,
                unitsSold,
                revenue
            };
        });

        return Ok(result);
    }

    [HttpPost("products")]
    public async Task<IActionResult> UpsertProduct([FromBody] ProductUpsertRequest request)
    {
        if (!IsAuthorized()) return Unauthorized(new { error = "Invalid X-Store-Api-Key" });
        if (!ModelState.IsValid) return BadRequest(ModelState);

        var saved = await _store.UpsertProductAsync(request);
        return Ok(saved);
    }

    [HttpPost("sync-real-catalog")]
    public async Task<IActionResult> SyncRealCatalog(CancellationToken ct)
    {
        if (!IsAuthorized()) return Unauthorized(new { error = "Invalid X-Store-Api-Key" });

        var (ok, pAdded, rAdded, msg) = await _catalogFetcher.SyncFromDummyJsonAsync(ct);
        return Ok(new { ok, productsAdded = pAdded, reviewsAdded = rAdded, message = msg });
    }

    [HttpGet("orders")]
    public async Task<IActionResult> GetOrders()
    {
        if (!IsAuthorized()) return Unauthorized(new { error = "Invalid X-Store-Api-Key" });

        var orders = await _store.GetOrdersAsync();
        return Ok(orders);
    }

    [HttpPut("orders/{id}/status")]
    public async Task<IActionResult> UpdateOrderStatus(string id, [FromBody] OrderStatusUpdateRequest request)
    {
        if (!IsAuthorized()) return Unauthorized(new { error = "Invalid X-Store-Api-Key" });
        var updated = await _store.UpdateOrderStatusAsync(id, request.Status);
        if (updated is null) return NotFound(new { error = $"Order {id} not found." });
        return Ok(updated);
    }

    [HttpGet("reviews")]
    public async Task<IActionResult> GetReviews([FromQuery] bool onlyPending = false, [FromQuery] string? productId = null)
    {
        if (!IsAuthorized()) return Unauthorized(new { error = "Invalid X-Store-Api-Key" });

        var reviews = await _store.GetReviewsAsync(productId, onlyPending);
        return Ok(reviews);
    }

    [HttpGet("reviews/{id}")]
    public async Task<IActionResult> GetReview(string id)
    {
        if (!IsAuthorized()) return Unauthorized(new { error = "Invalid X-Store-Api-Key" });

        var review = await _store.GetReviewByIdAsync(id);
        if (review is null) return NotFound();
        return Ok(review);
    }

    [HttpPost("reviews/{id}/feedback")]
    public async Task<IActionResult> PostFeedback(string id, [FromBody] CustomerFeedbackRequest request)
    {
        if (!IsAuthorized()) return Unauthorized(new { error = "Invalid X-Store-Api-Key" });

        var updated = await _store.ApplyCustomerFeedbackAsync(id, request);
        if (updated is null) return NotFound(new { error = $"Review {id} not found." });

        return Ok(new
        {
            message = "Customer feedback published to storefront review and customer inbox.",
            reviewId = updated.Id,
            updated.AiProcessed,
            updated.AiProcessedAtUtc,
            updated.SentimentLabel,
            updated.CouponOffered
        });
    }

    [HttpGet("stats")]
    public async Task<IActionResult> GetStats()
    {
        if (!IsAuthorized()) return Unauthorized(new { error = "Invalid X-Store-Api-Key" });

        var products = await _store.GetProductsAsync();
        var orders = await _store.GetOrdersAsync();
        var reviews = await _store.GetReviewsAsync();
        var notifications = await _store.GetNotificationsAsync();

        return Ok(new
        {
            totalProducts = products.Count,
            lowStockCount = products.Count(p => p.StockQuantity <= 10),
            totalOrders = orders.Count,
            totalRevenue = orders.Sum(o => o.TotalAmount),
            totalReviews = reviews.Count,
            pendingReviews = reviews.Count(r => !r.AiProcessed),
            processedReviews = reviews.Count(r => r.AiProcessed),
            notificationsSent = notifications.Count
        });
    }
}
