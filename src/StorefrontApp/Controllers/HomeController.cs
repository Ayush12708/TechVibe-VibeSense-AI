using System.Security.Claims;
using System.Text.Json;
using Microsoft.AspNetCore.Mvc;
using StorefrontApp.Data;
using StorefrontApp.Models;
using StorefrontApp.Services;

namespace StorefrontApp.Controllers;

public static class CartSessionExtensions
{
    private const string CartSessionKey = "NovaGear.Cart";
    private const string PromoSessionKey = "NovaGear.Promo";
    private const string CustomerSessionKey = "NovaGear.Customer";

    public static List<CartItem> GetCart(this ISession session)
    {
        var json = session.GetString(CartSessionKey);
        if (string.IsNullOrWhiteSpace(json)) return new List<CartItem>();
        return JsonSerializer.Deserialize<List<CartItem>>(json) ?? new List<CartItem>();
    }

    public static void SaveCart(this ISession session, List<CartItem> items)
    {
        session.SetString(CartSessionKey, JsonSerializer.Serialize(items));
    }

    public static string? GetPromo(this ISession session) => session.GetString(PromoSessionKey);

    public static void SetPromo(this ISession session, string? promo)
    {
        if (string.IsNullOrWhiteSpace(promo))
            session.Remove(PromoSessionKey);
        else
            session.SetString(PromoSessionKey, promo.Trim().ToUpperInvariant());
    }

    public static CustomerSessionProfile GetCustomerProfile(this ISession session)
    {
        var json = session.GetString(CustomerSessionKey);
        if (string.IsNullOrWhiteSpace(json)) return new CustomerSessionProfile();
        return JsonSerializer.Deserialize<CustomerSessionProfile>(json) ?? new CustomerSessionProfile();
    }

    public static void SaveCustomerProfile(this ISession session, CustomerSessionProfile profile)
    {
        session.SetString(CustomerSessionKey, JsonSerializer.Serialize(profile));
    }

    public static async Task<CustomerSessionProfile> ResolveCustomerProfileAsync(this HttpContext httpContext, StoreDataService store)
    {
        var sessionProfile = httpContext.Session.GetCustomerProfile();
        var claimEmail = httpContext.User.FindFirstValue(ClaimTypes.Email);

        if (string.IsNullOrWhiteSpace(claimEmail))
        {
            return sessionProfile;
        }

        if (sessionProfile.IsSignedIn &&
            sessionProfile.Email.Equals(claimEmail, StringComparison.OrdinalIgnoreCase))
        {
            return sessionProfile;
        }

        var user = await store.GetUserByEmailAsync(claimEmail);
        var resolved = user is not null
            ? new CustomerSessionProfile
            {
                Name = user.FullName,
                Email = user.Email,
                PhoneNumber = user.PhoneNumber,
                State = user.State,
                Pincode = user.Pincode
            }
            : new CustomerSessionProfile
            {
                Name = httpContext.User.FindFirstValue(ClaimTypes.Name) ?? claimEmail.Split('@')[0],
                Email = claimEmail
            };

        httpContext.Session.SaveCustomerProfile(resolved);
        return resolved;
    }
}

public class HomeController : Controller
{
    private readonly StoreDataService _store;
    private readonly RealCatalogFetcherService _catalogFetcher;

    public HomeController(
        StoreDataService store,
        RealCatalogFetcherService catalogFetcher)
    {
        _store = store;
        _catalogFetcher = catalogFetcher;
    }

    public async Task<IActionResult> Index(
        string? category,
        string? brand,
        string? priceRange,
        int? minRating,
        string? q,
        string? sort)
    {
        var products = await _store.GetProductsAsync();
        var reviews = await _store.GetReviewsAsync();
        var orders = await _store.GetOrdersAsync();
        var (lastSync, syncSource) = await _store.GetSyncMetadataAsync();

        var categories = products.Select(p => p.Category).Distinct().OrderBy(c => c).ToList();
        var brands = products.Select(p => p.Brand).Where(b => !string.IsNullOrWhiteSpace(b)).Distinct().OrderBy(b => b).ToList();

        var allSummaries = products.Select(p =>
        {
            var prodReviews = reviews.Where(r => r.ProductId == p.Id).ToList();
            return new ProductSummaryViewModel
            {
                Product = p,
                ReviewCount = prodReviews.Count,
                AverageRating = prodReviews.Count > 0 ? Math.Round(prodReviews.Average(r => r.Rating), 1) : 0,
                PositiveCount = prodReviews.Count(r => r.Rating >= 4)
            };
        }).ToList();

        var topDeals = allSummaries
            .OrderByDescending(s => s.DiscountPercent)
            .ThenByDescending(s => s.AverageRating)
            .Take(8)
            .ToList();

        IEnumerable<ProductSummaryViewModel> filtered = allSummaries;
        if (!string.IsNullOrWhiteSpace(category))
        {
            filtered = filtered.Where(s => s.Product.Category.Equals(category, StringComparison.OrdinalIgnoreCase));
        }
        if (!string.IsNullOrWhiteSpace(brand))
        {
            filtered = filtered.Where(s => s.Product.Brand.Equals(brand, StringComparison.OrdinalIgnoreCase));
        }
        if (minRating.HasValue && minRating.Value > 0)
        {
            filtered = filtered.Where(s => s.AverageRating >= minRating.Value);
        }
        if (!string.IsNullOrWhiteSpace(priceRange))
        {
            filtered = priceRange switch
            {
                "under2000" => filtered.Where(s => s.Product.Price < 2000m),
                "2000to10000" => filtered.Where(s => s.Product.Price >= 2000m && s.Product.Price <= 10000m),
                "10000to50000" => filtered.Where(s => s.Product.Price > 10000m && s.Product.Price <= 50000m),
                "over50000" => filtered.Where(s => s.Product.Price > 50000m),
                _ => filtered
            };
        }
        if (!string.IsNullOrWhiteSpace(q))
        {
            var term = q.Trim();
            filtered = filtered.Where(s =>
                s.Product.Name.Contains(term, StringComparison.OrdinalIgnoreCase) ||
                s.Product.Brand.Contains(term, StringComparison.OrdinalIgnoreCase) ||
                s.Product.ShortDescription.Contains(term, StringComparison.OrdinalIgnoreCase) ||
                s.Product.Category.Contains(term, StringComparison.OrdinalIgnoreCase));
        }

        filtered = sort switch
        {
            "price_asc" => filtered.OrderBy(s => s.Product.Price),
            "price_desc" => filtered.OrderByDescending(s => s.Product.Price),
            "rating" => filtered.OrderByDescending(s => s.AverageRating).ThenByDescending(s => s.ReviewCount),
            "discount" => filtered.OrderByDescending(s => s.DiscountPercent),
            _ => filtered.OrderByDescending(s => s.ReviewCount).ThenByDescending(s => s.AverageRating)
        };

        var vm = new CatalogViewModel
        {
            Products = filtered.ToList(),
            TopDeals = topDeals,
            Categories = categories,
            Brands = brands,
            SelectedCategory = category,
            SelectedBrand = brand,
            PriceRange = priceRange,
            MinRating = minRating,
            SearchQuery = q,
            SortBy = sort,
            CartCount = HttpContext.Session.GetCart().Sum(c => c.Quantity),
            TotalReviews = reviews.Count,
            TotalOrders = orders.Count,
            LastLiveCatalogSyncUtc = lastSync,
            LastLiveCatalogSource = syncSource,
            Customer = await HttpContext.ResolveCustomerProfileAsync(_store)
        };

        return View(vm);
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> SyncRealCatalog(CancellationToken ct)
    {
        var (ok, _, _, message) = await _catalogFetcher.SyncFromDummyJsonAsync(ct);
        TempData[ok ? "Success" : "Error"] = message;
        return RedirectToAction(nameof(Index));
    }

    public async Task<IActionResult> Product(string id, string? reviewFilter)
    {
        var product = await _store.GetProductByIdAsync(id);
        if (product is null) return NotFound();

        var allReviews = await _store.GetReviewsAsync(product.Id);
        var breakdown = new Dictionary<int, int> { { 5, 0 }, { 4, 0 }, { 3, 0 }, { 2, 0 }, { 1, 0 } };
        foreach (var r in allReviews)
        {
            if (breakdown.ContainsKey(r.Rating)) breakdown[r.Rating]++;
        }

        var aspectSummary = new Dictionary<string, (int Positive, int Negative, int Total)>(StringComparer.OrdinalIgnoreCase);
        foreach (var r in allReviews)
        {
            foreach (var a in r.Aspects)
            {
                aspectSummary.TryGetValue(a.Aspect, out var curr);
                aspectSummary[a.Aspect] = (
                    curr.Positive + (a.Sentiment == "Positive" ? 1 : 0),
                    curr.Negative + (a.Sentiment == "Negative" ? 1 : 0),
                    curr.Total + 1);
            }
        }

        IEnumerable<Review> displayedReviews = allReviews;
        displayedReviews = reviewFilter switch
        {
            "verified" => displayedReviews.Where(r => r.IsVerifiedPurchase),
            "5" => displayedReviews.Where(r => r.Rating == 5),
            "4" => displayedReviews.Where(r => r.Rating == 4),
            "3" => displayedReviews.Where(r => r.Rating == 3),
            "critical" => displayedReviews.Where(r => r.Rating <= 2),
            "positive_ai" => displayedReviews.Where(r => r.SentimentLabel == "Positive"),
            "negative_ai" => displayedReviews.Where(r => r.SentimentLabel == "Negative"),
            _ => displayedReviews
        };

        var allProducts = await _store.GetProductsAsync();
        var allStoreReviews = await _store.GetReviewsAsync();
        var similar = allProducts
            .Where(p => p.Id != product.Id && (p.Category == product.Category || p.Brand == product.Brand))
            .Take(4)
            .Select(p =>
            {
                var pr = allStoreReviews.Where(r => r.ProductId == p.Id).ToList();
                return new ProductSummaryViewModel
                {
                    Product = p,
                    ReviewCount = pr.Count,
                    AverageRating = pr.Count > 0 ? Math.Round(pr.Average(x => x.Rating), 1) : 0
                };
            })
            .ToList();

        var customer = await HttpContext.ResolveCustomerProfileAsync(_store);

        var vm = new ProductDetailViewModel
        {
            Product = product,
            Reviews = displayedReviews.ToList(),
            SimilarProducts = similar,
            AverageRating = allReviews.Count > 0 ? Math.Round(allReviews.Average(r => r.Rating), 1) : 0,
            RatingBreakdown = breakdown,
            AspectSummary = aspectSummary,
            ReviewFilter = reviewFilter,
            ReviewForm = new SubmitReviewInput
            {
                ProductId = product.Id,
                CustomerName = customer.Name,
                CustomerEmail = customer.Email,
                Rating = 5
            },
            CartCount = HttpContext.Session.GetCart().Sum(c => c.Quantity),
            Customer = customer
        };

        return View(vm);
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> SubmitReview(SubmitReviewInput input)
    {
        var product = await _store.GetProductByIdAsync(input.ProductId);
        if (product is null) return NotFound();

        if (!ModelState.IsValid)
        {
            TempData["Error"] = "Please complete all required review fields (comment at least 8 characters).";
            return RedirectToAction(nameof(Product), new { id = input.ProductId });
        }

        var review = await _store.AddReviewAsync(input);
        if (review is null)
        {
            TempData["Error"] = "Could not save review.";
            return RedirectToAction(nameof(Product), new { id = input.ProductId });
        }

        TempData["Success"] = $"Review {review.Id} submitted! Our Gemini AI Care system will analyze it and post personalized feedback shortly.";
        return RedirectToAction(nameof(Product), new { id = input.ProductId });
    }

    [HttpPost]
    public async Task<IActionResult> MarkHelpful(string id)
    {
        var count = await _store.IncrementHelpfulAsync(id);
        return Json(new { helpfulCount = count });
    }

    [HttpGet]
    public async Task<IActionResult> ReviewStatus(string id)
    {
        var r = await _store.GetReviewByIdAsync(id);
        if (r is null) return NotFound();
        return Json(new
        {
            r.Id,
            r.AiProcessed,
            r.SentimentLabel,
            r.CustomerFeedbackTitle,
            r.CustomerFeedbackMessage,
            r.CouponOffered
        });
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public IActionResult SetCustomerProfile(string name, string email, string? phoneNumber, string? state, string? pincode, string? returnUrl)
    {
        if (string.IsNullOrWhiteSpace(email))
        {
            HttpContext.Session.SaveCustomerProfile(new CustomerSessionProfile());
            TempData["Success"] = "Signed out.";
        }
        else
        {
            HttpContext.Session.SaveCustomerProfile(new CustomerSessionProfile
            {
                Name = string.IsNullOrWhiteSpace(name) ? email.Split('@')[0] : name.Trim(),
                Email = email.Trim(),
                PhoneNumber = string.IsNullOrWhiteSpace(phoneNumber) ? string.Empty : phoneNumber.Trim(),
                State = string.IsNullOrWhiteSpace(state) ? string.Empty : state.Trim(),
                Pincode = string.IsNullOrWhiteSpace(pincode) ? string.Empty : pincode.Trim()
            });
            TempData["Success"] = $"Signed in as {name} ({email}).";
        }

        if (!string.IsNullOrWhiteSpace(returnUrl) && Url.IsLocalUrl(returnUrl))
            return Redirect(returnUrl);
        return RedirectToAction(nameof(Index));
    }

    public async Task<IActionResult> Wishlist()
    {
        var products = await _store.GetProductsAsync();
        var reviews = await _store.GetReviewsAsync();
        var summaries = products.Select(p =>
        {
            var pr = reviews.Where(r => r.ProductId == p.Id).ToList();
            return new ProductSummaryViewModel
            {
                Product = p,
                ReviewCount = pr.Count,
                AverageRating = pr.Count > 0 ? Math.Round(pr.Average(x => x.Rating), 1) : 0
            };
        }).ToList();
        ViewBag.CartCount = HttpContext.Session.GetCart().Sum(c => c.Quantity);
        return View(summaries);
    }

    [HttpGet]
    public async Task<IActionResult> SearchSuggestions(string term)
    {
        if (string.IsNullOrWhiteSpace(term)) return Json(Array.Empty<object>());
        var q = term.Trim();
        var products = await _store.GetProductsAsync();
        var matches = products
            .Where(p => p.Name.Contains(q, StringComparison.OrdinalIgnoreCase) ||
                        p.Brand.Contains(q, StringComparison.OrdinalIgnoreCase) ||
                        p.Category.Contains(q, StringComparison.OrdinalIgnoreCase))
            .Take(6)
            .Select(p => new { p.Id, p.Name, p.Category, p.Price, p.ImageUrl });
        return Json(matches);
    }
}
