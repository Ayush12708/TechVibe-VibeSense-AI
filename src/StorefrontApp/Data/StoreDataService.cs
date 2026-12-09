using System.Text.Json;
using StorefrontApp.Models;
using StorefrontApp.Services;

namespace StorefrontApp.Data;

public class StoreDataService
{
    private readonly string _filePath;
    private readonly PostgresJsonStore _pg;
    private readonly SemaphoreSlim _lock = new(1, 1);
    private readonly JsonSerializerOptions _jsonOptions = new()
    {
        WriteIndented = true,
        PropertyNameCaseInsensitive = true
    };

    private StoreDatabase _db = new();

    public StoreDataService(IWebHostEnvironment env, IConfiguration config)
    {
        var configured = config["StoreSettings:DataFilePath"];
        _filePath = string.IsNullOrWhiteSpace(configured)
            ? Path.Combine(env.ContentRootPath, "Data", "storefront-db.json")
            : configured;

        var dbUrl = Environment.GetEnvironmentVariable("DATABASE_URL")
            ?? config["ConnectionStrings:DefaultConnection"];
        _pg = new PostgresJsonStore(dbUrl, "techvibe_storefront");

        var dir = Path.GetDirectoryName(_filePath);
        if (!string.IsNullOrWhiteSpace(dir))
        {
            Directory.CreateDirectory(dir);
        }

        LoadOrInit();
    }

    private void LoadOrInit()
    {
        var pgJson = _pg.LoadJson();
        if (!string.IsNullOrWhiteSpace(pgJson))
        {
            var loadedPg = JsonSerializer.Deserialize<StoreDatabase>(pgJson, _jsonOptions);
            if (loadedPg is not null)
            {
                _db = loadedPg;
                WriteLocalAtomic(pgJson);
                return;
            }
        }

        if (File.Exists(_filePath))
        {
            var json = File.ReadAllText(_filePath);
            var loaded = JsonSerializer.Deserialize<StoreDatabase>(json, _jsonOptions);
            if (loaded is not null)
            {
                _db = loaded;
                if (_pg.IsEnabled) _pg.SaveJson(json);
                return;
            }
        }

        _db = new StoreDatabase();
        PersistSync();
    }

    private void WriteLocalAtomic(string json)
    {
        var tmp = _filePath + ".tmp";
        File.WriteAllText(tmp, json);
        File.Move(tmp, _filePath, overwrite: true);
    }

    private void PersistSync()
    {
        var json = JsonSerializer.Serialize(_db, _jsonOptions);
        WriteLocalAtomic(json);
        _pg.SaveJson(json);
    }

    public async Task<(DateTime? LastSyncUtc, string? Source)> GetSyncMetadataAsync()
    {
        await _lock.WaitAsync();
        try
        {
            return (_db.LastLiveCatalogSyncUtc, _db.LastLiveCatalogSource);
        }
        finally
        {
            _lock.Release();
        }
    }

    public async Task<List<Product>> GetProductsAsync()
    {
        await _lock.WaitAsync();
        try
        {
            return _db.Products.Select(CloneProduct).ToList();
        }
        finally
        {
            _lock.Release();
        }
    }

    public async Task<Product?> GetProductByIdAsync(string id)
    {
        await _lock.WaitAsync();
        try
        {
            var p = _db.Products.FirstOrDefault(x => x.Id.Equals(id, StringComparison.OrdinalIgnoreCase));
            return p is null ? null : CloneProduct(p);
        }
        finally
        {
            _lock.Release();
        }
    }

    public async Task<Product> UpsertProductAsync(ProductUpsertRequest req)
    {
        await _lock.WaitAsync();
        try
        {
            Product? existing = string.IsNullOrWhiteSpace(req.Id)
                ? null
                : _db.Products.FirstOrDefault(p => p.Id.Equals(req.Id, StringComparison.OrdinalIgnoreCase));

            if (existing is null)
            {
                var newProd = new Product
                {
                    Id = string.IsNullOrWhiteSpace(req.Id)
                        ? $"prod-{Guid.NewGuid().ToString("N")[..8]}"
                        : req.Id.Trim(),
                    Sku = string.IsNullOrWhiteSpace(req.Sku) ? $"SKU-{Guid.NewGuid().ToString("N")[..6].ToUpperInvariant()}" : req.Sku.Trim(),
                    Name = req.Name.Trim(),
                    Brand = string.IsNullOrWhiteSpace(req.Brand) ? "Store" : req.Brand.Trim(),
                    Category = req.Category.Trim(),
                    Price = req.Price,
                    OriginalPrice = req.OriginalPrice,
                    StockQuantity = req.StockQuantity,
                    ShortDescription = req.ShortDescription.Trim(),
                    FullDescription = string.IsNullOrWhiteSpace(req.FullDescription) ? req.ShortDescription.Trim() : req.FullDescription.Trim(),
                    ImageUrl = string.IsNullOrWhiteSpace(req.ImageUrl) ? null : req.ImageUrl.Trim(),
                    Badge = req.Badge?.Trim() ?? string.Empty,
                    IconGlyph = GuessGlyph(req.Category),
                    AccentHex = "#334155",
                    ExternalSource = "Seller Console"
                };
                if (!string.IsNullOrWhiteSpace(newProd.ImageUrl))
                {
                    newProd.GalleryImages = new List<string> { newProd.ImageUrl };
                }
                _db.Products.Insert(0, newProd);
                PersistSync();
                return CloneProduct(newProd);
            }

            existing.Name = req.Name.Trim();
            if (!string.IsNullOrWhiteSpace(req.Sku)) existing.Sku = req.Sku.Trim();
            if (!string.IsNullOrWhiteSpace(req.Brand)) existing.Brand = req.Brand.Trim();
            existing.Category = req.Category.Trim();
            existing.Price = req.Price;
            existing.OriginalPrice = req.OriginalPrice;
            existing.StockQuantity = req.StockQuantity;
            if (!string.IsNullOrWhiteSpace(req.ShortDescription)) existing.ShortDescription = req.ShortDescription.Trim();
            if (!string.IsNullOrWhiteSpace(req.FullDescription)) existing.FullDescription = req.FullDescription.Trim();
            if (!string.IsNullOrWhiteSpace(req.ImageUrl))
            {
                existing.ImageUrl = req.ImageUrl.Trim();
                if (!existing.GalleryImages.Contains(existing.ImageUrl))
                {
                    existing.GalleryImages.Insert(0, existing.ImageUrl);
                }
            }
            if (req.Badge is not null) existing.Badge = req.Badge.Trim();

            PersistSync();
            return CloneProduct(existing);
        }
        finally
        {
            _lock.Release();
        }
    }

    public async Task<(int ProductsAdded, int ReviewsAdded)> MergeRealCatalogAsync(
        List<Product> fetchedProducts,
        List<Review> fetchedReviews,
        string sourceName)
    {
        await _lock.WaitAsync();
        try
        {
            int prodAdded = 0;
            int revAdded = 0;

            foreach (var fp in fetchedProducts)
            {
                var existing = _db.Products.FirstOrDefault(p => p.Id.Equals(fp.Id, StringComparison.OrdinalIgnoreCase));
                if (existing is null)
                {
                    _db.Products.Add(fp);
                    prodAdded++;
                }
                else
                {
                    existing.ImageUrl = fp.ImageUrl ?? existing.ImageUrl;
                    if (fp.GalleryImages.Count > 0) existing.GalleryImages = fp.GalleryImages;
                    existing.Brand = fp.Brand;
                    existing.Price = fp.Price;
                    existing.OriginalPrice = fp.OriginalPrice;
                    existing.WarrantyInfo = fp.WarrantyInfo;
                    existing.ReturnPolicy = fp.ReturnPolicy;
                    existing.ExternalSource = fp.ExternalSource;
                }
            }

            foreach (var fr in fetchedReviews)
            {
                if (!_db.Reviews.Any(r => r.Id.Equals(fr.Id, StringComparison.OrdinalIgnoreCase)))
                {
                    _db.Reviews.Add(fr);
                    revAdded++;
                }
            }

            _db.LastLiveCatalogSyncUtc = DateTime.UtcNow;
            _db.LastLiveCatalogSource = sourceName;
            PersistSync();
            return (prodAdded, revAdded);
        }
        finally
        {
            _lock.Release();
        }
    }

    public async Task<List<Review>> GetReviewsAsync(string? productId = null, bool onlyPending = false)
    {
        await _lock.WaitAsync();
        try
        {
            IEnumerable<Review> query = _db.Reviews;
            if (!string.IsNullOrWhiteSpace(productId))
            {
                query = query.Where(r => r.ProductId.Equals(productId, StringComparison.OrdinalIgnoreCase));
            }
            if (onlyPending)
            {
                query = query.Where(r => !r.AiProcessed);
            }
            return query.OrderByDescending(r => r.CreatedAtUtc).ToList();
        }
        finally
        {
            _lock.Release();
        }
    }

    public async Task<Review?> GetReviewByIdAsync(string id)
    {
        await _lock.WaitAsync();
        try
        {
            return _db.Reviews.FirstOrDefault(r => r.Id.Equals(id, StringComparison.OrdinalIgnoreCase));
        }
        finally
        {
            _lock.Release();
        }
    }

    public async Task<int> IncrementHelpfulAsync(string reviewId)
    {
        await _lock.WaitAsync();
        try
        {
            var r = _db.Reviews.FirstOrDefault(x => x.Id.Equals(reviewId, StringComparison.OrdinalIgnoreCase));
            if (r is null) return 0;
            r.HelpfulCount++;
            PersistSync();
            return r.HelpfulCount;
        }
        finally
        {
            _lock.Release();
        }
    }

    public async Task<List<Order>> GetOrdersAsync(string? email = null)
    {
        await _lock.WaitAsync();
        try
        {
            IEnumerable<Order> query = _db.Orders;
            if (!string.IsNullOrWhiteSpace(email))
            {
                query = query.Where(o => o.CustomerEmail.Equals(email.Trim(), StringComparison.OrdinalIgnoreCase));
            }
            return query.OrderByDescending(o => o.CreatedAtUtc).ToList();
        }
        finally
        {
            _lock.Release();
        }
    }

    public async Task<Order?> GetOrderByIdAsync(string id)
    {
        await _lock.WaitAsync();
        try
        {
            return _db.Orders.FirstOrDefault(o => o.Id.Equals(id, StringComparison.OrdinalIgnoreCase));
        }
        finally
        {
            _lock.Release();
        }
    }

    public async Task<Order?> UpdateOrderStatusAsync(string orderId, string status)
    {
        await _lock.WaitAsync();
        try
        {
            var order = _db.Orders.FirstOrDefault(o => o.Id.Equals(orderId, StringComparison.OrdinalIgnoreCase));
            if (order is null) return null;
            order.Status = status.Trim();
            PersistSync();
            return order;
        }
        finally
        {
            _lock.Release();
        }
    }

    public async Task<List<CustomerNotification>> GetNotificationsAsync(string? email = null)
    {
        await _lock.WaitAsync();
        try
        {
            IEnumerable<CustomerNotification> query = _db.Notifications;
            if (!string.IsNullOrWhiteSpace(email))
            {
                query = query.Where(n => n.CustomerEmail.Equals(email.Trim(), StringComparison.OrdinalIgnoreCase));
            }
            return query.OrderByDescending(n => n.CreatedAtUtc).ToList();
        }
        finally
        {
            _lock.Release();
        }
    }

    public async Task<(bool Success, string? Error, Order? Order)> CreateOrderAsync(
        CheckoutInput input,
        List<CartItem> cartItems,
        string? promoCode)
    {
        if (cartItems.Count == 0)
        {
            return (false, "Your cart is empty.", null);
        }

        await _lock.WaitAsync();
        try
        {
            var orderItems = new List<OrderItem>();
            foreach (var item in cartItems)
            {
                var product = _db.Products.FirstOrDefault(p => p.Id == item.ProductId);
                if (product is null)
                {
                    return (false, $"Product {item.ProductName} no longer exists.", null);
                }
                if (product.StockQuantity < item.Quantity)
                {
                    return (false, $"Only {product.StockQuantity} unit(s) left for {product.Name}.", null);
                }

                orderItems.Add(new OrderItem
                {
                    ProductId = product.Id,
                    ProductName = product.Name,
                    UnitPrice = product.Price,
                    Quantity = item.Quantity,
                    ImageUrl = product.ImageUrl
                });
            }

            foreach (var item in orderItems)
            {
                var product = _db.Products.First(p => p.Id == item.ProductId);
                product.StockQuantity -= item.Quantity;
            }

            var subtotal = orderItems.Sum(i => i.LineTotal);
            var discountRate = GetDiscountRate(promoCode);
            var discountAmount = Math.Round(subtotal * discountRate, 2);
            var afterDiscount = subtotal - discountAmount;
            var shipping = afterDiscount >= 999m ? 0m : 79m;
            var total = afterDiscount + shipping;

            var orderNumber = 1001 + _db.Orders.Count;
            var order = new Order
            {
                Id = $"ORD-{DateTime.UtcNow:yyyy}-{orderNumber}",
                CustomerName = input.CustomerName.Trim(),
                CustomerEmail = input.CustomerEmail.Trim(),
                PhoneNumber = input.PhoneNumber?.Trim() ?? string.Empty,
                ShippingAddress = input.ShippingAddress.Trim(),
                City = input.City.Trim(),
                State = input.State?.Trim() ?? string.Empty,
                PostalCode = input.PostalCode.Trim(),
                PaymentMethod = string.IsNullOrWhiteSpace(input.PaymentMethod) ? "UPI" : input.PaymentMethod.Trim(),
                Items = orderItems,
                Subtotal = subtotal,
                DiscountAmount = discountAmount,
                ShippingCost = shipping,
                TotalAmount = total,
                PromoCode = discountRate > 0 ? promoCode?.Trim().ToUpperInvariant() : null,
                Status = "Confirmed",
                CreatedAtUtc = DateTime.UtcNow
            };

            _db.Orders.Add(order);
            PersistSync();
            return (true, null, order);
        }
        finally
        {
            _lock.Release();
        }
    }

    public static decimal GetDiscountRate(string? promoCode)
    {
        if (string.IsNullOrWhiteSpace(promoCode)) return 0m;
        return promoCode.Trim().ToUpperInvariant() switch
        {
            "CARE15" => 0.15m,
            _ => 0m
        };
    }

    public async Task<Review?> AddReviewAsync(SubmitReviewInput input)
    {
        await _lock.WaitAsync();
        try
        {
            var product = _db.Products.FirstOrDefault(p => p.Id == input.ProductId);
            if (product is null) return null;

            var matchingOrder = _db.Orders.FirstOrDefault(o =>
                o.CustomerEmail.Equals(input.CustomerEmail.Trim(), StringComparison.OrdinalIgnoreCase) &&
                o.Items.Any(i => i.ProductId == product.Id) &&
                (string.IsNullOrWhiteSpace(input.OrderId) || o.Id.Equals(input.OrderId.Trim(), StringComparison.OrdinalIgnoreCase)));

            var review = new Review
            {
                Id = $"REV-{Guid.NewGuid().ToString("N")[..8].ToUpperInvariant()}",
                ProductId = product.Id,
                ProductName = product.Name,
                OrderId = matchingOrder?.Id ?? (string.IsNullOrWhiteSpace(input.OrderId) ? null : input.OrderId.Trim()),
                CustomerName = input.CustomerName.Trim(),
                CustomerEmail = input.CustomerEmail.Trim(),
                Rating = Math.Clamp(input.Rating, 1, 5),
                Title = input.Title.Trim(),
                Comment = input.Comment.Trim(),
                IsVerifiedPurchase = matchingOrder is not null,
                HelpfulCount = 0,
                Source = "Storefront",
                CreatedAtUtc = DateTime.UtcNow,
                AiProcessed = false
            };

            _db.Reviews.Add(review);
            PersistSync();
            return review;
        }
        finally
        {
            _lock.Release();
        }
    }

    public async Task<Review?> ApplyCustomerFeedbackAsync(string reviewId, CustomerFeedbackRequest feedback)
    {
        await _lock.WaitAsync();
        try
        {
            var review = _db.Reviews.FirstOrDefault(r => r.Id.Equals(reviewId, StringComparison.OrdinalIgnoreCase));
            if (review is null) return null;

            review.AiProcessed = true;
            review.AiProcessedAtUtc = DateTime.UtcNow;
            review.SentimentLabel = feedback.SentimentLabel;
            review.SentimentScore = feedback.SentimentScore;
            review.CustomerFeedbackTitle = feedback.CustomerFeedbackTitle;
            review.CustomerFeedbackMessage = feedback.CustomerFeedbackMessage;
            review.CouponOffered = string.IsNullOrWhiteSpace(feedback.CouponOffered) ? null : feedback.CouponOffered.Trim();
            if (feedback.KeyTopics is { Count: > 0 })
            {
                review.KeyTopics = feedback.KeyTopics;
            }
            if (feedback.Aspects is { Count: > 0 })
            {
                review.Aspects = feedback.Aspects;
            }

            if (feedback.NotifyCustomer)
            {
                var existing = _db.Notifications.FirstOrDefault(n => n.ReviewId == review.Id);
                if (existing is null)
                {
                    _db.Notifications.Add(new CustomerNotification
                    {
                        CustomerEmail = review.CustomerEmail,
                        CustomerName = review.CustomerName,
                        ReviewId = review.Id,
                        ProductId = review.ProductId,
                        ProductName = review.ProductName,
                        Subject = string.IsNullOrWhiteSpace(feedback.CustomerFeedbackTitle)
                            ? $"Regarding your review of {review.ProductName}"
                            : feedback.CustomerFeedbackTitle,
                        Message = feedback.CustomerFeedbackMessage,
                        CouponCode = review.CouponOffered,
                        SentimentLabel = feedback.SentimentLabel,
                        CreatedAtUtc = DateTime.UtcNow,
                        IsRead = false
                    });
                }
                else
                {
                    existing.Subject = string.IsNullOrWhiteSpace(feedback.CustomerFeedbackTitle)
                        ? existing.Subject
                        : feedback.CustomerFeedbackTitle;
                    existing.Message = feedback.CustomerFeedbackMessage;
                    existing.CouponCode = review.CouponOffered;
                    existing.SentimentLabel = feedback.SentimentLabel;
                    existing.CreatedAtUtc = DateTime.UtcNow;
                }
            }

            PersistSync();
            return review;
        }
        finally
        {
            _lock.Release();
        }
    }

    public async Task MarkNotificationReadAsync(string notificationId)
    {
        await _lock.WaitAsync();
        try
        {
            var n = _db.Notifications.FirstOrDefault(x => x.Id == notificationId);
            if (n is not null)
            {
                n.IsRead = true;
                PersistSync();
            }
        }
        finally
        {
            _lock.Release();
        }
    }

    public async Task<(bool Ok, string? Error, BuyerUser? User)> RegisterUserAsync(BuyerRegisterInput input)
    {
        var email = input.Email.Trim().ToLowerInvariant();
        await _lock.WaitAsync();
        try
        {
            _db.Users ??= new List<BuyerUser>();
            if (_db.Users.Any(u => u.Email.Equals(email, StringComparison.OrdinalIgnoreCase)))
            {
                return (false, "An account with this email already exists. Please sign in instead.", null);
            }

            var user = new BuyerUser
            {
                FullName = input.FullName.Trim(),
                Email = email,
                PasswordHash = PasswordHasher.Hash(input.Password),
                PhoneNumber = input.PhoneNumber?.Trim() ?? string.Empty,
                State = input.State?.Trim() ?? string.Empty,
                Pincode = input.Pincode?.Trim() ?? string.Empty,
                CreatedAtUtc = DateTime.UtcNow,
                LastLoginAtUtc = DateTime.UtcNow
            };

            _db.Users.Add(user);
            PersistSync();
            return (true, null, CloneUser(user));
        }
        finally
        {
            _lock.Release();
        }
    }

    public async Task<(bool Ok, BuyerUser? User)> AuthenticateUserAsync(string email, string password)
    {
        var normalized = email.Trim().ToLowerInvariant();
        await _lock.WaitAsync();
        try
        {
            _db.Users ??= new List<BuyerUser>();
            var user = _db.Users.FirstOrDefault(u => u.Email.Equals(normalized, StringComparison.OrdinalIgnoreCase));
            if (user is null || !PasswordHasher.Verify(password, user.PasswordHash))
            {
                return (false, null);
            }

            user.LastLoginAtUtc = DateTime.UtcNow;
            PersistSync();
            return (true, CloneUser(user));
        }
        finally
        {
            _lock.Release();
        }
    }

    public async Task<BuyerUser?> GetUserByEmailAsync(string email)
    {
        if (string.IsNullOrWhiteSpace(email)) return null;
        await _lock.WaitAsync();
        try
        {
            _db.Users ??= new List<BuyerUser>();
            var user = _db.Users.FirstOrDefault(u => u.Email.Equals(email.Trim(), StringComparison.OrdinalIgnoreCase));
            return user is null ? null : CloneUser(user);
        }
        finally
        {
            _lock.Release();
        }
    }

    public async Task<BuyerUser?> UpdateUserProfileAsync(string email, string fullName, string? phoneNumber, string? state, string? pincode)
    {
        await _lock.WaitAsync();
        try
        {
            _db.Users ??= new List<BuyerUser>();
            var user = _db.Users.FirstOrDefault(u => u.Email.Equals(email.Trim(), StringComparison.OrdinalIgnoreCase));
            if (user is null) return null;

            if (!string.IsNullOrWhiteSpace(fullName))
                user.FullName = fullName.Trim();
            user.PhoneNumber = phoneNumber?.Trim() ?? string.Empty;
            user.State = state?.Trim() ?? string.Empty;
            user.Pincode = pincode?.Trim() ?? string.Empty;
            PersistSync();
            return CloneUser(user);
        }
        finally
        {
            _lock.Release();
        }
    }

    private static BuyerUser CloneUser(BuyerUser u) => new()
    {
        Id = u.Id,
        FullName = u.FullName,
        Email = u.Email,
        PasswordHash = string.Empty,
        PhoneNumber = u.PhoneNumber,
        State = u.State,
        Pincode = u.Pincode,
        CreatedAtUtc = u.CreatedAtUtc,
        LastLoginAtUtc = u.LastLoginAtUtc
    };

    private static string GuessGlyph(string category)
    {
        var c = category.ToLowerInvariant();
        if (c.Contains("audio") || c.Contains("headphone")) return "headphones";
        if (c.Contains("kitchen") || c.Contains("coffee") || c.Contains("home")) return "coffee";
        if (c.Contains("watch") || c.Contains("wearable")) return "watch";
        if (c.Contains("laptop") || c.Contains("workspace") || c.Contains("keyboard")) return "keyboard";
        return "lamp";
    }

    private static Product CloneProduct(Product p) => new()
    {
        Id = p.Id,
        Sku = p.Sku,
        Name = p.Name,
        Brand = p.Brand,
        Category = p.Category,
        Price = p.Price,
        OriginalPrice = p.OriginalPrice,
        StockQuantity = p.StockQuantity,
        ShortDescription = p.ShortDescription,
        FullDescription = p.FullDescription,
        Highlights = new List<string>(p.Highlights),
        Badge = p.Badge,
        IconGlyph = p.IconGlyph,
        AccentHex = p.AccentHex,
        ImageUrl = p.ImageUrl,
        GalleryImages = new List<string>(p.GalleryImages),
        SellerName = p.SellerName,
        WarrantyInfo = p.WarrantyInfo,
        ReturnPolicy = p.ReturnPolicy,
        ExternalSource = p.ExternalSource
    };
}
