using System.ComponentModel.DataAnnotations;
using System.Globalization;

namespace StorefrontApp.Models;

public static class IndianFormat
{
    private static readonly CultureInfo InCulture = CultureInfo.GetCultureInfo("en-IN");

    public static string Rupee(decimal amount) => $"₹{amount.ToString("N0", InCulture)}";

    public static string Ist(DateTime utc)
    {
        var ist = utc.ToUniversalTime().AddHours(5).AddMinutes(30);
        return ist.ToString("dd MMM yyyy, hh:mm tt") + " IST";
    }

    public static string IstShort(DateTime utc)
    {
        var ist = utc.ToUniversalTime().AddHours(5).AddMinutes(30);
        return ist.ToString("dd MMM, hh:mm tt") + " IST";
    }
}

public class Product
{
    public string Id { get; set; } = string.Empty;
    public string Sku { get; set; } = string.Empty;
    public string Name { get; set; } = string.Empty;
    public string Brand { get; set; } = "NovaGear";
    public string Category { get; set; } = string.Empty;
    public decimal Price { get; set; }
    public decimal? OriginalPrice { get; set; }
    public int StockQuantity { get; set; }
    public string ShortDescription { get; set; } = string.Empty;
    public string FullDescription { get; set; } = string.Empty;
    public List<string> Highlights { get; set; } = new();
    public string Badge { get; set; } = string.Empty;
    public string IconGlyph { get; set; } = "box";
    public string AccentHex { get; set; } = "#2874f0";
    public string? ImageUrl { get; set; }
    public List<string> GalleryImages { get; set; } = new();
    public string SellerName { get; set; } = "NovaGear Official";
    public string WarrantyInfo { get; set; } = "1 Year Brand Warranty";
    public string ReturnPolicy { get; set; } = "7 Days Replacement Policy";
    public string ExternalSource { get; set; } = "Catalog";
}

public class OrderItem
{
    public string ProductId { get; set; } = string.Empty;
    public string ProductName { get; set; } = string.Empty;
    public decimal UnitPrice { get; set; }
    public int Quantity { get; set; }
    public string? ImageUrl { get; set; }
    public decimal LineTotal => UnitPrice * Quantity;
}

public class Order
{
    public string Id { get; set; } = string.Empty;
    public string CustomerName { get; set; } = string.Empty;
    public string CustomerEmail { get; set; } = string.Empty;
    public string PhoneNumber { get; set; } = string.Empty;
    public string ShippingAddress { get; set; } = string.Empty;
    public string City { get; set; } = string.Empty;
    public string State { get; set; } = string.Empty;
    public string PostalCode { get; set; } = string.Empty;
    public string PaymentMethod { get; set; } = "UPI";
    public List<OrderItem> Items { get; set; } = new();
    public decimal Subtotal { get; set; }
    public decimal DiscountAmount { get; set; }
    public decimal ShippingCost { get; set; }
    public decimal TotalAmount { get; set; }
    public string? PromoCode { get; set; }
    public string Status { get; set; } = "Confirmed";
    public DateTime CreatedAtUtc { get; set; } = DateTime.UtcNow;
}

public class ReviewAspectTag
{
    public string Aspect { get; set; } = string.Empty;
    public string Sentiment { get; set; } = "Neutral";
}

public class Review
{
    public string Id { get; set; } = Guid.NewGuid().ToString("N")[..12];
    public string ProductId { get; set; } = string.Empty;
    public string ProductName { get; set; } = string.Empty;
    public string? OrderId { get; set; }
    public string CustomerName { get; set; } = string.Empty;
    public string CustomerEmail { get; set; } = string.Empty;
    public int Rating { get; set; }
    public string Title { get; set; } = string.Empty;
    public string Comment { get; set; } = string.Empty;
    public bool IsVerifiedPurchase { get; set; }
    public int HelpfulCount { get; set; }
    public string Source { get; set; } = "Storefront";
    public DateTime CreatedAtUtc { get; set; } = DateTime.UtcNow;

    // Populated automatically by AdminSentimentApp via Gemini API
    public bool AiProcessed { get; set; }
    public DateTime? AiProcessedAtUtc { get; set; }
    public string? SentimentLabel { get; set; }
    public double? SentimentScore { get; set; }
    public string? CustomerFeedbackTitle { get; set; }
    public string? CustomerFeedbackMessage { get; set; }
    public string? CouponOffered { get; set; }
    public List<string> KeyTopics { get; set; } = new();
    public List<ReviewAspectTag> Aspects { get; set; } = new();
}

public class CustomerNotification
{
    public string Id { get; set; } = Guid.NewGuid().ToString("N")[..12];
    public string CustomerEmail { get; set; } = string.Empty;
    public string CustomerName { get; set; } = string.Empty;
    public string ReviewId { get; set; } = string.Empty;
    public string ProductId { get; set; } = string.Empty;
    public string ProductName { get; set; } = string.Empty;
    public string Subject { get; set; } = string.Empty;
    public string Message { get; set; } = string.Empty;
    public string? CouponCode { get; set; }
    public string SentimentLabel { get; set; } = "Neutral";
    public DateTime CreatedAtUtc { get; set; } = DateTime.UtcNow;
    public bool IsRead { get; set; }
}

public class CartItem
{
    public string ProductId { get; set; } = string.Empty;
    public string ProductName { get; set; } = string.Empty;
    public string Category { get; set; } = string.Empty;
    public decimal UnitPrice { get; set; }
    public int Quantity { get; set; }
    public string AccentHex { get; set; } = "#2874f0";
    public string? ImageUrl { get; set; }
    public decimal LineTotal => UnitPrice * Quantity;
}

public class CustomerSessionProfile
{
    public string Name { get; set; } = string.Empty;
    public string Email { get; set; } = string.Empty;
    public string PhoneNumber { get; set; } = string.Empty;
    public string State { get; set; } = string.Empty;
    public string Pincode { get; set; } = string.Empty;
    public bool IsSignedIn => !string.IsNullOrWhiteSpace(Email);
}

public class BuyerUser
{
    public string Id { get; set; } = $"USR-{Guid.NewGuid().ToString("N")[..8].ToUpperInvariant()}";
    public string FullName { get; set; } = string.Empty;
    public string Email { get; set; } = string.Empty;
    public string PasswordHash { get; set; } = string.Empty;
    public string PhoneNumber { get; set; } = string.Empty;
    public string State { get; set; } = string.Empty;
    public string Pincode { get; set; } = string.Empty;
    public DateTime CreatedAtUtc { get; set; } = DateTime.UtcNow;
    public DateTime? LastLoginAtUtc { get; set; }
}

public class BuyerLoginInput
{
    [Required, EmailAddress, StringLength(120)]
    public string Email { get; set; } = string.Empty;

    [Required, DataType(DataType.Password), StringLength(100, MinimumLength = 6)]
    public string Password { get; set; } = string.Empty;

    public bool RememberMe { get; set; } = true;
    public string? ReturnUrl { get; set; }
}

public class BuyerRegisterInput
{
    [Required, StringLength(80, MinimumLength = 2)]
    public string FullName { get; set; } = string.Empty;

    [Required, EmailAddress, StringLength(120)]
    public string Email { get; set; } = string.Empty;

    [Required, DataType(DataType.Password), StringLength(100, MinimumLength = 6)]
    public string Password { get; set; } = string.Empty;

    [Required, DataType(DataType.Password), Compare(nameof(Password), ErrorMessage = "Passwords do not match.")]
    public string ConfirmPassword { get; set; } = string.Empty;

    [StringLength(20)]
    public string PhoneNumber { get; set; } = string.Empty;

    [StringLength(60)]
    public string State { get; set; } = string.Empty;

    [StringLength(10)]
    public string Pincode { get; set; } = string.Empty;

    public string? ReturnUrl { get; set; }
}

public class StoreDatabase
{
    public List<Product> Products { get; set; } = new();
    public List<Order> Orders { get; set; } = new();
    public List<Review> Reviews { get; set; } = new();
    public List<CustomerNotification> Notifications { get; set; } = new();
    public List<BuyerUser> Users { get; set; } = new();
    public DateTime? LastLiveCatalogSyncUtc { get; set; }
    public string? LastLiveCatalogSource { get; set; }
}

public class ProductSummaryViewModel
{
    public Product Product { get; set; } = new();
    public double AverageRating { get; set; }
    public int ReviewCount { get; set; }
    public int PositiveCount { get; set; }
    public int DiscountPercent => (Product.OriginalPrice.HasValue && Product.OriginalPrice > Product.Price)
        ? (int)Math.Round((double)((Product.OriginalPrice.Value - Product.Price) / Product.OriginalPrice.Value) * 100)
        : 0;
}

public class CatalogViewModel
{
    public List<ProductSummaryViewModel> Products { get; set; } = new();
    public List<ProductSummaryViewModel> TopDeals { get; set; } = new();
    public List<string> Categories { get; set; } = new();
    public List<string> Brands { get; set; } = new();
    public string? SelectedCategory { get; set; }
    public string? SelectedBrand { get; set; }
    public string? PriceRange { get; set; }
    public int? MinRating { get; set; }
    public string? SearchQuery { get; set; }
    public string? SortBy { get; set; }
    public int CartCount { get; set; }
    public int TotalReviews { get; set; }
    public int TotalOrders { get; set; }
    public DateTime? LastLiveCatalogSyncUtc { get; set; }
    public string? LastLiveCatalogSource { get; set; }
    public CustomerSessionProfile Customer { get; set; } = new();
}

public class SubmitReviewInput
{
    [Required]
    public string ProductId { get; set; } = string.Empty;

    [Required, StringLength(80)]
    public string CustomerName { get; set; } = string.Empty;

    [Required, EmailAddress, StringLength(120)]
    public string CustomerEmail { get; set; } = string.Empty;

    [Range(1, 5)]
    public int Rating { get; set; } = 5;

    [Required, StringLength(120)]
    public string Title { get; set; } = string.Empty;

    [Required, StringLength(2000, MinimumLength = 8)]
    public string Comment { get; set; } = string.Empty;

    public string? OrderId { get; set; }
}

public class ProductDetailViewModel
{
    public Product Product { get; set; } = new();
    public List<Review> Reviews { get; set; } = new();
    public List<ProductSummaryViewModel> SimilarProducts { get; set; } = new();
    public double AverageRating { get; set; }
    public Dictionary<int, int> RatingBreakdown { get; set; } = new();
    public Dictionary<string, (int Positive, int Negative, int Total)> AspectSummary { get; set; } = new();
    public SubmitReviewInput ReviewForm { get; set; } = new();
    public string? ReviewFilter { get; set; }
    public int CartCount { get; set; }
    public CustomerSessionProfile Customer { get; set; } = new();
}

public class CheckoutInput
{
    [Required, StringLength(80)]
    public string CustomerName { get; set; } = string.Empty;

    [Required, EmailAddress, StringLength(120)]
    public string CustomerEmail { get; set; } = string.Empty;

    [StringLength(20)]
    public string PhoneNumber { get; set; } = string.Empty;

    [Required, StringLength(200)]
    public string ShippingAddress { get; set; } = string.Empty;

    [Required, StringLength(80)]
    public string City { get; set; } = string.Empty;

    [StringLength(60)]
    public string State { get; set; } = string.Empty;

    [Required, StringLength(10)]
    public string PostalCode { get; set; } = string.Empty;

    public string PaymentMethod { get; set; } = "UPI (GPay / PhonePe / Paytm)";

    public string? PromoCode { get; set; }
}

public class CartViewModel
{
    public List<CartItem> Items { get; set; } = new();
    public decimal Subtotal { get; set; }
    public decimal DiscountAmount { get; set; }
    public decimal ShippingCost { get; set; }
    public decimal TotalAmount { get; set; }
    public string? AppliedPromoCode { get; set; }
    public CheckoutInput Checkout { get; set; } = new();
}

public class OrdersInboxViewModel
{
    public string? FilterEmail { get; set; }
    public List<Order> Orders { get; set; } = new();
    public List<CustomerNotification> Notifications { get; set; } = new();
    public List<Review> Reviews { get; set; } = new();
    public int CartCount { get; set; }
}

public class CustomerFeedbackRequest
{
    public string SentimentLabel { get; set; } = "Neutral";
    public double SentimentScore { get; set; }
    public string CustomerFeedbackTitle { get; set; } = string.Empty;
    public string CustomerFeedbackMessage { get; set; } = string.Empty;
    public string? CouponOffered { get; set; }
    public bool NotifyCustomer { get; set; } = true;
    public List<string>? KeyTopics { get; set; }
    public List<ReviewAspectTag>? Aspects { get; set; }
}

public class ProductUpsertRequest
{
    public string? Id { get; set; }
    [Required] public string Name { get; set; } = string.Empty;
    public string Sku { get; set; } = string.Empty;
    public string Brand { get; set; } = "NovaGear";
    [Required] public string Category { get; set; } = string.Empty;
    [Range(0.5, 99999)] public decimal Price { get; set; }
    public decimal? OriginalPrice { get; set; }
    [Range(0, 10000)] public int StockQuantity { get; set; }
    public string ShortDescription { get; set; } = string.Empty;
    public string FullDescription { get; set; } = string.Empty;
    public string? ImageUrl { get; set; }
    public string? Badge { get; set; }
}

public class OrderStatusUpdateRequest
{
    [Required] public string Status { get; set; } = "Shipped";
}
