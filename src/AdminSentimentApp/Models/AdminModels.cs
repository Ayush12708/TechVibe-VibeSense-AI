using System.ComponentModel.DataAnnotations;
using System.Globalization;

namespace AdminSentimentApp.Models;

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

public class StoreReviewDto
{
    public string Id { get; set; } = string.Empty;
    public string ProductId { get; set; } = string.Empty;
    public string ProductName { get; set; } = string.Empty;
    public string? OrderId { get; set; }
    public string CustomerName { get; set; } = string.Empty;
    public string CustomerEmail { get; set; } = string.Empty;
    public int Rating { get; set; }
    public string Title { get; set; } = string.Empty;
    public string Comment { get; set; } = string.Empty;
    public bool IsVerifiedPurchase { get; set; }
    public string Source { get; set; } = "Storefront";
    public DateTime CreatedAtUtc { get; set; }
    public bool AiProcessed { get; set; }
}

public class StoreProductDto
{
    public string Id { get; set; } = string.Empty;
    public string Sku { get; set; } = string.Empty;
    public string Name { get; set; } = string.Empty;
    public string Brand { get; set; } = string.Empty;
    public string Category { get; set; } = string.Empty;
    public decimal Price { get; set; }
    public decimal? OriginalPrice { get; set; }
    public int StockQuantity { get; set; }
    public string? ImageUrl { get; set; }
    public string? Badge { get; set; }
    public string? ExternalSource { get; set; }
    public int ReviewCount { get; set; }
    public double AverageRating { get; set; }
    public int UnitsSold { get; set; }
    public decimal Revenue { get; set; }
}

public class StoreOrderItemDto
{
    public string ProductId { get; set; } = string.Empty;
    public string ProductName { get; set; } = string.Empty;
    public decimal UnitPrice { get; set; }
    public int Quantity { get; set; }
    public decimal LineTotal { get; set; }
}

public class StoreOrderDto
{
    public string Id { get; set; } = string.Empty;
    public string CustomerName { get; set; } = string.Empty;
    public string CustomerEmail { get; set; } = string.Empty;
    public string PhoneNumber { get; set; } = string.Empty;
    public string ShippingAddress { get; set; } = string.Empty;
    public string City { get; set; } = string.Empty;
    public string State { get; set; } = string.Empty;
    public string PostalCode { get; set; } = string.Empty;
    public string PaymentMethod { get; set; } = string.Empty;
    public List<StoreOrderItemDto> Items { get; set; } = new();
    public decimal TotalAmount { get; set; }
    public string? PromoCode { get; set; }
    public string Status { get; set; } = "Confirmed";
    public DateTime CreatedAtUtc { get; set; }
}

public class StoreStatsDto
{
    public int TotalProducts { get; set; }
    public int LowStockCount { get; set; }
    public int TotalOrders { get; set; }
    public decimal TotalRevenue { get; set; }
    public int TotalReviews { get; set; }
    public int PendingReviews { get; set; }
    public int ProcessedReviews { get; set; }
    public int NotificationsSent { get; set; }
}

public class StoreHealthDto
{
    public string Status { get; set; } = "Unknown";
    public string Service { get; set; } = string.Empty;
    public int ProductCount { get; set; }
    public int OrderCount { get; set; }
    public int ReviewCount { get; set; }
    public int PendingAiReviewCount { get; set; }
}

public class AspectSentiment
{
    public string Aspect { get; set; } = string.Empty;
    public string Sentiment { get; set; } = "Neutral";
    public string Evidence { get; set; } = string.Empty;
}

public class SentimentAnalysisRecord
{
    public string Id { get; set; } = Guid.NewGuid().ToString("N")[..12];
    public string ReviewId { get; set; } = string.Empty;
    public string ProductId { get; set; } = string.Empty;
    public string ProductName { get; set; } = string.Empty;
    public string CustomerName { get; set; } = string.Empty;
    public string CustomerEmail { get; set; } = string.Empty;
    public int Rating { get; set; }
    public string ReviewTitle { get; set; } = string.Empty;
    public string ReviewComment { get; set; } = string.Empty;
    public bool IsVerifiedPurchase { get; set; }
    public string SourceChannel { get; set; } = "Storefront";
    public string? ExternalUrl { get; set; }
    public DateTime ReviewCreatedAtUtc { get; set; }

    public string SentimentLabel { get; set; } = "Neutral";
    public double SentimentScore { get; set; }
    public double Confidence { get; set; }
    public string PrimaryEmotion { get; set; } = "Neutral";
    public string Urgency { get; set; } = "Low";
    public List<string> KeyTopics { get; set; } = new();
    public List<AspectSentiment> Aspects { get; set; } = new();

    public string CustomerFeedbackTitle { get; set; } = string.Empty;
    public string CustomerFeedbackMessage { get; set; } = string.Empty;
    public string? CouponOffered { get; set; }
    public bool CustomerFeedbackPublished { get; set; }
    public DateTime? CustomerFeedbackPublishedAtUtc { get; set; }

    public string SellerCategory { get; set; } = "General";
    public string SellerSummary { get; set; } = string.Empty;
    public string SellerRootCause { get; set; } = string.Empty;
    public List<string> SellerActionItems { get; set; } = new();

    public string AnalysisSource { get; set; } = string.Empty;
    public string ModelUsed { get; set; } = string.Empty;
    public DateTime AnalyzedAtUtc { get; set; } = DateTime.UtcNow;
}

public class SellerFeedbackItem
{
    public string Id { get; set; } = $"SEL-{Guid.NewGuid().ToString("N")[..6].ToUpperInvariant()}";
    public string AnalysisId { get; set; } = string.Empty;
    public string ReviewId { get; set; } = string.Empty;
    public string ProductId { get; set; } = string.Empty;
    public string ProductName { get; set; } = string.Empty;
    public string Priority { get; set; } = "Medium";
    public string Category { get; set; } = "General";
    public string AssignedTeam { get; set; } = "General";
    public string Title { get; set; } = string.Empty;
    public string Summary { get; set; } = string.Empty;
    public string RootCause { get; set; } = string.Empty;
    public List<string> RecommendedActions { get; set; } = new();
    public string Status { get; set; } = "Open"; // Open | In Progress | Resolved
    public string SellerNotes { get; set; } = string.Empty;
    public DateTime CreatedAtUtc { get; set; } = DateTime.UtcNow;
    public DateTime UpdatedAtUtc { get; set; } = DateTime.UtcNow;
}

public class CustomerDispatchLog
{
    public string Id { get; set; } = $"OUT-{Guid.NewGuid().ToString("N")[..6].ToUpperInvariant()}";
    public string ReviewId { get; set; } = string.Empty;
    public string ProductId { get; set; } = string.Empty;
    public string ProductName { get; set; } = string.Empty;
    public string CustomerName { get; set; } = string.Empty;
    public string CustomerEmail { get; set; } = string.Empty;
    public string Subject { get; set; } = string.Empty;
    public string Message { get; set; } = string.Empty;
    public string? CouponCode { get; set; }
    public string SentimentLabel { get; set; } = "Neutral";
    public bool PublishedToStorefront { get; set; }
    public string DeliveryChannel { get; set; } = "Storefront Reply + Customer Inbox";
    public DateTime DispatchedAtUtc { get; set; } = DateTime.UtcNow;
}

public class SyncActivityLog
{
    public string Id { get; set; } = Guid.NewGuid().ToString("N")[..10];
    public DateTime TimestampUtc { get; set; } = DateTime.UtcNow;
    public string Trigger { get; set; } = "AutoPoll";
    public int FetchedCount { get; set; }
    public int AnalyzedCount { get; set; }
    public int ErrorsCount { get; set; }
    public string EngineUsed { get; set; } = string.Empty;
    public string SummaryMessage { get; set; } = string.Empty;
}

public class AnalyzerSettings
{
    public string StorefrontBaseUrl { get; set; } = "http://localhost:5101";
    public string StorefrontPublicUrl { get; set; } = "http://localhost:5101";
    public string SharedApiKey { get; set; } = "novagear-shared-secret-2026";
    public string GeminiApiKey { get; set; } = string.Empty;
    public string GeminiModel { get; set; } = "gemini-3.5-flash-lite";
    public bool AutoSyncEnabled { get; set; } = true;
    public int PollingIntervalSeconds { get; set; } = 15;
    public bool AutoPublishCustomerReply { get; set; } = true;
    public bool AutoOfferCouponOnNegative { get; set; } = true;
    public string BrandVoice { get; set; } = "Warm, empathetic, transparent, and solution-oriented";
}

public class ExecutiveReport
{
    public DateTime GeneratedAtUtc { get; set; } = DateTime.UtcNow;
    public string EngineUsed { get; set; } = string.Empty;
    public string Headline { get; set; } = string.Empty;
    public List<string> Strengths { get; set; } = new();
    public List<string> RisksAndComplaints { get; set; } = new();
    public List<string> StrategicRecommendations { get; set; } = new();
}

public class SellerAdvisorMessage
{
    public string Question { get; set; } = string.Empty;
    public string Answer { get; set; } = string.Empty;
    public string EngineUsed { get; set; } = string.Empty;
    public DateTime AskedAtUtc { get; set; } = DateTime.UtcNow;
}

public class AdminUser
{
    public string Id { get; set; } = $"ADM-{Guid.NewGuid().ToString("N")[..8].ToUpperInvariant()}";
    public string FullName { get; set; } = string.Empty;
    public string Email { get; set; } = string.Empty;
    public string StoreName { get; set; } = "TechVibe India";
    public string Role { get; set; } = "Seller Admin";
    public string PasswordHash { get; set; } = string.Empty;
    public DateTime CreatedAtUtc { get; set; } = DateTime.UtcNow;
    public DateTime? LastLoginAtUtc { get; set; }
}

public class AdminLoginInput
{
    [Required, EmailAddress, StringLength(120)]
    public string Email { get; set; } = string.Empty;

    [Required, DataType(DataType.Password), StringLength(100, MinimumLength = 6)]
    public string Password { get; set; } = string.Empty;

    public bool RememberMe { get; set; } = true;
    public string? ReturnUrl { get; set; }
}

public class AdminRegisterInput
{
    [Required, StringLength(80, MinimumLength = 2)]
    public string FullName { get; set; } = string.Empty;

    [Required, StringLength(80, MinimumLength = 2)]
    public string StoreName { get; set; } = "TechVibe India";

    [Required, EmailAddress, StringLength(120)]
    public string Email { get; set; } = string.Empty;

    [Required, DataType(DataType.Password), StringLength(100, MinimumLength = 6)]
    public string Password { get; set; } = string.Empty;

    [Required, DataType(DataType.Password), Compare(nameof(Password), ErrorMessage = "Passwords do not match.")]
    public string ConfirmPassword { get; set; } = string.Empty;

    public string? ReturnUrl { get; set; }
}

public class AdminDatabase
{
    public List<SentimentAnalysisRecord> Analyses { get; set; } = new();
    public List<SellerFeedbackItem> SellerFeedbackItems { get; set; } = new();
    public List<CustomerDispatchLog> CustomerOutbox { get; set; } = new();
    public List<SyncActivityLog> SyncLogs { get; set; } = new();
    public List<AdminUser> Users { get; set; } = new();
    public ExecutiveReport? LatestExecutiveReport { get; set; }
    public SellerAdvisorMessage? LatestAdvisorMessage { get; set; }
    public AnalyzerSettings? SavedSettings { get; set; }
}

public class DashboardViewModel
{
    public int TotalAnalyzed { get; set; }
    public int PositiveCount { get; set; }
    public int NeutralCount { get; set; }
    public int NegativeCount { get; set; }
    public double NetSentimentIndex { get; set; }
    public double AverageSentimentScore { get; set; }
    public double AverageRating { get; set; }
    public double VerifiedBuyerPercent { get; set; }
    public int OpenSellerAlerts { get; set; }
    public int CriticalAlerts { get; set; }
    public int CustomerRepliesSent { get; set; }
    public int CouponsIssuedCount { get; set; }
    public int StorefrontPendingCount { get; set; }
    public bool StorefrontConnected { get; set; }
    public bool GeminiConfigured { get; set; }

    // Live Storefront telemetry
    public decimal StorefrontRevenue { get; set; }
    public int StorefrontOrdersCount { get; set; }
    public int StorefrontProductsCount { get; set; }
    public int LowStockProductsCount { get; set; }

    public AnalyzerSettings Settings { get; set; } = new();
    public List<SentimentAnalysisRecord> RecentAnalyses { get; set; } = new();
    public List<SellerFeedbackItem> TopUrgentSellerItems { get; set; } = new();
    public List<SyncActivityLog> RecentSyncLogs { get; set; } = new();
    public Dictionary<string, int> TopTopics { get; set; } = new();
    public Dictionary<string, int> ChannelCounts { get; set; } = new();
    public List<ProductHealthSummary> ProductHealth { get; set; } = new();

    // Chart datasets
    public List<string> TrendLabels { get; set; } = new();
    public List<int> TrendPositive { get; set; } = new();
    public List<int> TrendNeutral { get; set; } = new();
    public List<int> TrendNegative { get; set; } = new();
    public List<int> RatingDistribution { get; set; } = new(); // 1★ to 5★
    public List<string> AspectLabels { get; set; } = new();
    public List<int> AspectPositive { get; set; } = new();
    public List<int> AspectNegative { get; set; } = new();
}

public class ProductHealthSummary
{
    public string ProductId { get; set; } = string.Empty;
    public string ProductName { get; set; } = string.Empty;
    public int ReviewCount { get; set; }
    public double AverageRating { get; set; }
    public double AverageSentimentScore { get; set; }
    public int PositiveCount { get; set; }
    public int NegativeCount { get; set; }
    public string DominantTopic { get; set; } = "None";
    public string ChurnRisk => AverageSentimentScore <= -0.15 ? "High" : (AverageSentimentScore < 0.3 ? "Moderate" : "Low");
}

public class ReviewsListViewModel
{
    public List<SentimentAnalysisRecord> Analyses { get; set; } = new();
    public string? SentimentFilter { get; set; }
    public string? UrgencyFilter { get; set; }
    public string? SourceFilter { get; set; }
    public string? SearchQuery { get; set; }
    public List<string> AvailableSources { get; set; } = new();
    public bool GeminiConfigured { get; set; }
}

public class SellerFeedbackViewModel
{
    public List<SellerFeedbackItem> Items { get; set; } = new();
    public List<ProductHealthSummary> ProductHealth { get; set; } = new();
    public ExecutiveReport? ExecutiveReport { get; set; }
    public SellerAdvisorMessage? AdvisorMessage { get; set; }
    public string? StatusFilter { get; set; }
    public string? PriorityFilter { get; set; }
    public string? TeamFilter { get; set; }
}

public class SocialMentionItem
{
    public string ExternalId { get; set; } = string.Empty;
    public string Channel { get; set; } = string.Empty; // Reddit | HackerNews | DummyJSON
    public string ProductHint { get; set; } = string.Empty;
    public string Author { get; set; } = string.Empty;
    public string Title { get; set; } = string.Empty;
    public string Body { get; set; } = string.Empty;
    public int EstimatedRating { get; set; } = 3;
    public string? ExternalUrl { get; set; }
    public DateTime CreatedAtUtc { get; set; } = DateTime.UtcNow;
    public bool AlreadyAnalyzed { get; set; }
}

public class SocialFeedViewModel
{
    public string Query { get; set; } = "wireless headphones";
    public string Source { get; set; } = "all"; // all | reddit | hackernews | dummyjson
    public List<SocialMentionItem> FetchedItems { get; set; } = new();
    public string? FetchStatusMessage { get; set; }
    public bool FetchSucceeded { get; set; }
}

public class CatalogManagementViewModel
{
    public bool StorefrontConnected { get; set; }
    public List<StoreProductDto> Products { get; set; } = new();
    public List<StoreOrderDto> Orders { get; set; } = new();
    public StoreStatsDto? Stats { get; set; }
}
