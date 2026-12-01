using System.Text.Json.Serialization;
using StorefrontApp.Data;
using StorefrontApp.Models;

namespace StorefrontApp.Services;

public class RealCatalogFetcherService
{
    private const decimal UsdToInrRate = 85m;
    private readonly HttpClient _http;
    private readonly StoreDataService _store;
    private readonly ILogger<RealCatalogFetcherService> _logger;

    private static readonly (string ApiCategory, string DisplayCategory, string Glyph, string Accent)[] Categories =
    {
        ("smartphones", "Smartphones", "lamp", "#334155"),
        ("laptops", "Laptops", "keyboard", "#334155"),
        ("mobile-accessories", "Audio & Accessories", "headphones", "#334155"),
        ("tablets", "Tablets", "lamp", "#334155"),
        ("mens-watches", "Watches", "watch", "#334155"),
        ("kitchen-accessories", "Home & Kitchen", "coffee", "#334155")
    };

    public RealCatalogFetcherService(
        HttpClient http,
        StoreDataService store,
        ILogger<RealCatalogFetcherService> logger)
    {
        _http = http;
        _http.Timeout = TimeSpan.FromSeconds(15);
        _store = store;
        _logger = logger;
    }

    public async Task<(bool Ok, int ProductsAdded, int ReviewsAdded, string Message)> SyncFromDummyJsonAsync(CancellationToken ct = default)
    {
        var fetchedProducts = new List<Product>();
        var noFakeReviews = new List<Review>();

        try
        {
            foreach (var (apiCat, displayCat, glyph, accent) in Categories)
            {
                var url = $"https://dummyjson.com/products/category/{apiCat}?limit=4";
                using var res = await _http.GetAsync(url, ct);
                if (!res.IsSuccessStatusCode) continue;

                var payload = await res.Content.ReadFromJsonAsync<DummyJsonCategoryResponse>(cancellationToken: ct);
                if (payload?.Products is null) continue;

                foreach (var dp in payload.Products)
                {
                    var prodId = $"dj-{dp.Id}";
                    var inrPrice = Math.Round(dp.Price * UsdToInrRate, 0);
                    var discount = dp.DiscountPercentage;
                    var originalInr = discount > 1.0
                        ? Math.Round(inrPrice / (decimal)(1.0 - Math.Min(0.65, discount / 100.0)), 0)
                        : (decimal?)null;

                    var highlights = new List<string>();
                    if (!string.IsNullOrWhiteSpace(dp.Brand)) highlights.Add($"Brand: {dp.Brand}");
                    if (!string.IsNullOrWhiteSpace(dp.WarrantyInformation)) highlights.Add(dp.WarrantyInformation);
                    if (!string.IsNullOrWhiteSpace(dp.ShippingInformation)) highlights.Add(dp.ShippingInformation);
                    if (!string.IsNullOrWhiteSpace(dp.ReturnPolicy)) highlights.Add(dp.ReturnPolicy);

                    var gallery = dp.Images?.Where(x => !string.IsNullOrWhiteSpace(x)).Distinct().ToList() ?? new List<string>();
                    if (!string.IsNullOrWhiteSpace(dp.Thumbnail) && !gallery.Contains(dp.Thumbnail))
                    {
                        gallery.Insert(0, dp.Thumbnail);
                    }

                    var product = new Product
                    {
                        Id = prodId,
                        Sku = string.IsNullOrWhiteSpace(dp.Sku) ? $"SKU-{dp.Id:0000}" : dp.Sku,
                        Name = dp.Title,
                        Brand = string.IsNullOrWhiteSpace(dp.Brand) ? "Unbranded" : dp.Brand,
                        Category = displayCat,
                        Price = inrPrice,
                        OriginalPrice = originalInr > inrPrice ? originalInr : null,
                        StockQuantity = dp.Stock,
                        ShortDescription = dp.Description.Length > 130 ? dp.Description[..127] + "..." : dp.Description,
                        FullDescription = dp.Description,
                        Highlights = highlights,
                        Badge = string.Empty,
                        IconGlyph = glyph,
                        AccentHex = accent,
                        ImageUrl = dp.Thumbnail ?? gallery.FirstOrDefault(),
                        GalleryImages = gallery,
                        SellerName = string.IsNullOrWhiteSpace(dp.Brand) ? "Seller Store" : $"{dp.Brand} Store",
                        WarrantyInfo = dp.WarrantyInformation ?? "Standard Manufacturer Warranty",
                        ReturnPolicy = dp.ReturnPolicy ?? "Standard Return Policy",
                        ExternalSource = "Live Catalog API"
                    };

                    fetchedProducts.Add(product);
                }
            }

            if (fetchedProducts.Count == 0)
            {
                return (false, 0, 0, "Could not fetch products from catalog API.");
            }

            var (pAdded, rAdded) = await _store.MergeRealCatalogAsync(fetchedProducts, noFakeReviews, "Live Catalog API");
            return (true, pAdded, rAdded, $"Synced {fetchedProducts.Count} products ({pAdded} new) in INR (₹).");
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Live catalog sync failed");
            return (false, 0, 0, $"Live catalog fetch failed: {ex.Message}");
        }
    }

    private sealed class DummyJsonCategoryResponse
    {
        [JsonPropertyName("products")] public List<DummyProductDto>? Products { get; set; }
    }

    private sealed class DummyProductDto
    {
        [JsonPropertyName("id")] public int Id { get; set; }
        [JsonPropertyName("title")] public string Title { get; set; } = string.Empty;
        [JsonPropertyName("description")] public string Description { get; set; } = string.Empty;
        [JsonPropertyName("category")] public string Category { get; set; } = string.Empty;
        [JsonPropertyName("price")] public decimal Price { get; set; }
        [JsonPropertyName("discountPercentage")] public double DiscountPercentage { get; set; }
        [JsonPropertyName("stock")] public int Stock { get; set; }
        [JsonPropertyName("brand")] public string? Brand { get; set; }
        [JsonPropertyName("sku")] public string? Sku { get; set; }
        [JsonPropertyName("warrantyInformation")] public string? WarrantyInformation { get; set; }
        [JsonPropertyName("shippingInformation")] public string? ShippingInformation { get; set; }
        [JsonPropertyName("returnPolicy")] public string? ReturnPolicy { get; set; }
        [JsonPropertyName("thumbnail")] public string? Thumbnail { get; set; }
        [JsonPropertyName("images")] public List<string>? Images { get; set; }
    }
}
