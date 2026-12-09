using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using AdminSentimentApp.Models;
using AdminSentimentApp.Services;

namespace AdminSentimentApp.Data;

public class AdminDataService
{
    private readonly string _filePath;
    private readonly IConfiguration _config;
    private readonly PostgresJsonStore _pg;
    private readonly SemaphoreSlim _lock = new(1, 1);
    private readonly JsonSerializerOptions _jsonOptions = new()
    {
        WriteIndented = true,
        PropertyNameCaseInsensitive = true
    };

    private AdminDatabase _db = new();

    public AdminDataService(IWebHostEnvironment env, IConfiguration config)
    {
        _config = config;
        var configured = config["AdminSettings:DataFilePath"];
        _filePath = string.IsNullOrWhiteSpace(configured)
            ? Path.Combine(env.ContentRootPath, "Data", "sentiment-db.json")
            : configured;

        var dbUrl = Environment.GetEnvironmentVariable("DATABASE_URL")
            ?? config["ConnectionStrings:DefaultConnection"];
        _pg = new PostgresJsonStore(dbUrl, "vibesense_admin");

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
            var loadedPg = JsonSerializer.Deserialize<AdminDatabase>(pgJson, _jsonOptions);
            if (loadedPg is not null)
            {
                _db = loadedPg;
            }
        }
        else if (File.Exists(_filePath))
        {
            var json = File.ReadAllText(_filePath);
            var loaded = JsonSerializer.Deserialize<AdminDatabase>(json, _jsonOptions);
            if (loaded is not null)
            {
                _db = loaded;
            }
        }

        _db.SavedSettings ??= BuildDefaultSettingsFromConfig();
        EnsureSingleAdminUser();
        var envGemini = Environment.GetEnvironmentVariable("GEMINI_API_KEY");
        if (!string.IsNullOrWhiteSpace(envGemini) && string.IsNullOrWhiteSpace(_db.SavedSettings.GeminiApiKey))
        {
            _db.SavedSettings.GeminiApiKey = envGemini.Trim();
        }
        var envStoreUrl = Environment.GetEnvironmentVariable("STOREFRONT_BASE_URL");
        if (!string.IsNullOrWhiteSpace(envStoreUrl))
        {
            _db.SavedSettings.StorefrontBaseUrl = NormalizeUrl(envStoreUrl);
        }
        var envStorePublic = Environment.GetEnvironmentVariable("STOREFRONT_PUBLIC_URL");
        if (!string.IsNullOrWhiteSpace(envStorePublic))
        {
            _db.SavedSettings.StorefrontPublicUrl = NormalizeUrl(envStorePublic);
        }
        if (string.IsNullOrWhiteSpace(_db.SavedSettings.GeminiModel) ||
            _db.SavedSettings.GeminiModel is "gemini-2.5-flash" or "gemini-2.0-flash" or "gemini-2.5-pro")
        {
            _db.SavedSettings.GeminiModel = "gemini-3.5-flash-lite";
        }

        PersistSync();
    }

    private AnalyzerSettings BuildDefaultSettingsFromConfig()
    {
        return new AnalyzerSettings
        {
            StorefrontBaseUrl = (_config["StoreIntegration:StorefrontBaseUrl"] ?? "http://localhost:5101").TrimEnd('/'),
            StorefrontPublicUrl = (_config["StoreIntegration:StorefrontPublicUrl"] ?? _config["StoreIntegration:StorefrontBaseUrl"] ?? "http://localhost:5101").TrimEnd('/'),
            SharedApiKey = _config["StoreIntegration:SharedApiKey"] ?? "novagear-shared-secret-2026",
            GeminiApiKey = Environment.GetEnvironmentVariable("GEMINI_API_KEY") ?? _config["Gemini:ApiKey"] ?? string.Empty,
            GeminiModel = _config["Gemini:Model"] ?? "gemini-3.5-flash-lite",
            AutoSyncEnabled = bool.TryParse(_config["Sync:AutoSyncEnabled"], out var autoSync) ? autoSync : true,
            PollingIntervalSeconds = int.TryParse(_config["Sync:PollingIntervalSeconds"], out var interval) ? Math.Clamp(interval, 5, 300) : 15,
            AutoPublishCustomerReply = true,
            AutoOfferCouponOnNegative = true,
            BrandVoice = "Warm, empathetic, transparent, and solution-oriented"
        };
    }

    private static string NormalizeUrl(string raw)
    {
        var trimmed = raw.Trim().TrimEnd('/');
        if (trimmed.StartsWith("http://", StringComparison.OrdinalIgnoreCase) ||
            trimmed.StartsWith("https://", StringComparison.OrdinalIgnoreCase))
        {
            return trimmed;
        }

        // Bare hostnames (e.g. from Render host/RENDER_EXTERNAL_HOSTNAME) use HTTPS externally;
        // internal service:port values without dots fall back to HTTP.
        var scheme = trimmed.Contains(':') && !trimmed.Contains('.') ? "http://" : "https://";
        return $"{scheme}{trimmed}";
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

    public async Task<AnalyzerSettings> GetSettingsAsync()
    {
        await _lock.WaitAsync();
        try
        {
            var s = _db.SavedSettings ?? BuildDefaultSettingsFromConfig();
            return new AnalyzerSettings
            {
                StorefrontBaseUrl = s.StorefrontBaseUrl,
                StorefrontPublicUrl = string.IsNullOrWhiteSpace(s.StorefrontPublicUrl) ? s.StorefrontBaseUrl : s.StorefrontPublicUrl,
                SharedApiKey = s.SharedApiKey,
                GeminiApiKey = s.GeminiApiKey,
                GeminiModel = s.GeminiModel,
                AutoSyncEnabled = s.AutoSyncEnabled,
                PollingIntervalSeconds = s.PollingIntervalSeconds,
                AutoPublishCustomerReply = s.AutoPublishCustomerReply,
                AutoOfferCouponOnNegative = s.AutoOfferCouponOnNegative,
                BrandVoice = s.BrandVoice
            };
        }
        finally
        {
            _lock.Release();
        }
    }

    public async Task SaveSettingsAsync(AnalyzerSettings updated)
    {
        await _lock.WaitAsync();
        try
        {
            updated.StorefrontBaseUrl = updated.StorefrontBaseUrl.Trim().TrimEnd('/');
            updated.StorefrontPublicUrl = string.IsNullOrWhiteSpace(updated.StorefrontPublicUrl)
                ? updated.StorefrontBaseUrl
                : updated.StorefrontPublicUrl.Trim().TrimEnd('/');
            updated.PollingIntervalSeconds = Math.Clamp(updated.PollingIntervalSeconds, 5, 300);
            _db.SavedSettings = updated;
            PersistSync();
        }
        finally
        {
            _lock.Release();
        }
    }

    public async Task<List<SentimentAnalysisRecord>> GetAnalysesAsync()
    {
        await _lock.WaitAsync();
        try
        {
            return _db.Analyses.OrderByDescending(a => a.AnalyzedAtUtc).ToList();
        }
        finally
        {
            _lock.Release();
        }
    }

    public async Task<SentimentAnalysisRecord?> GetAnalysisByIdAsync(string id)
    {
        await _lock.WaitAsync();
        try
        {
            return _db.Analyses.FirstOrDefault(a => a.Id == id || a.ReviewId == id);
        }
        finally
        {
            _lock.Release();
        }
    }

    public async Task<bool> HasAnalysisForReviewAsync(string reviewId)
    {
        await _lock.WaitAsync();
        try
        {
            return _db.Analyses.Any(a => a.ReviewId.Equals(reviewId, StringComparison.OrdinalIgnoreCase));
        }
        finally
        {
            _lock.Release();
        }
    }

    public async Task UpsertAnalysisBundleAsync(
        SentimentAnalysisRecord record,
        SellerFeedbackItem sellerItem,
        CustomerDispatchLog? dispatchLog)
    {
        await _lock.WaitAsync();
        try
        {
            var existingIdx = _db.Analyses.FindIndex(a => a.ReviewId.Equals(record.ReviewId, StringComparison.OrdinalIgnoreCase));
            if (existingIdx >= 0)
            {
                record.Id = _db.Analyses[existingIdx].Id;
                _db.Analyses[existingIdx] = record;
            }
            else
            {
                _db.Analyses.Add(record);
            }

            var existingSellerIdx = _db.SellerFeedbackItems.FindIndex(s => s.ReviewId.Equals(record.ReviewId, StringComparison.OrdinalIgnoreCase));
            if (existingSellerIdx >= 0)
            {
                sellerItem.Id = _db.SellerFeedbackItems[existingSellerIdx].Id;
                sellerItem.Status = _db.SellerFeedbackItems[existingSellerIdx].Status;
                sellerItem.SellerNotes = _db.SellerFeedbackItems[existingSellerIdx].SellerNotes;
                sellerItem.AssignedTeam = _db.SellerFeedbackItems[existingSellerIdx].AssignedTeam;
                sellerItem.AnalysisId = record.Id;
                _db.SellerFeedbackItems[existingSellerIdx] = sellerItem;
            }
            else
            {
                sellerItem.AnalysisId = record.Id;
                _db.SellerFeedbackItems.Add(sellerItem);
            }

            if (dispatchLog is not null)
            {
                var existingDispatch = _db.CustomerOutbox.FindIndex(d => d.ReviewId.Equals(record.ReviewId, StringComparison.OrdinalIgnoreCase));
                if (existingDispatch >= 0)
                    _db.CustomerOutbox[existingDispatch] = dispatchLog;
                else
                    _db.CustomerOutbox.Add(dispatchLog);
            }

            PersistSync();
        }
        finally
        {
            _lock.Release();
        }
    }

    public async Task UpdateCustomerReplyStatusAsync(string analysisId, string title, string message, string? coupon, bool published)
    {
        await _lock.WaitAsync();
        try
        {
            var record = _db.Analyses.FirstOrDefault(a => a.Id == analysisId);
            if (record is null) return;

            record.CustomerFeedbackTitle = title;
            record.CustomerFeedbackMessage = message;
            record.CouponOffered = coupon;
            record.CustomerFeedbackPublished = published;
            if (published) record.CustomerFeedbackPublishedAtUtc = DateTime.UtcNow;

            var dispatch = _db.CustomerOutbox.FirstOrDefault(d => d.ReviewId == record.ReviewId);
            if (dispatch is null)
            {
                _db.CustomerOutbox.Add(new CustomerDispatchLog
                {
                    ReviewId = record.ReviewId,
                    ProductId = record.ProductId,
                    ProductName = record.ProductName,
                    CustomerName = record.CustomerName,
                    CustomerEmail = record.CustomerEmail,
                    Subject = title,
                    Message = message,
                    CouponCode = coupon,
                    SentimentLabel = record.SentimentLabel,
                    PublishedToStorefront = published,
                    DispatchedAtUtc = DateTime.UtcNow
                });
            }
            else
            {
                dispatch.Subject = title;
                dispatch.Message = message;
                dispatch.CouponCode = coupon;
                dispatch.PublishedToStorefront = published;
                dispatch.DispatchedAtUtc = DateTime.UtcNow;
            }

            PersistSync();
        }
        finally
        {
            _lock.Release();
        }
    }

    public async Task<List<SellerFeedbackItem>> GetSellerFeedbackAsync()
    {
        await _lock.WaitAsync();
        try
        {
            return _db.SellerFeedbackItems.OrderByDescending(s => s.CreatedAtUtc).ToList();
        }
        finally
        {
            _lock.Release();
        }
    }

    public async Task UpdateSellerItemStatusAsync(string id, string status, string? notes, string? assignedTeam = null)
    {
        await _lock.WaitAsync();
        try
        {
            var item = _db.SellerFeedbackItems.FirstOrDefault(s => s.Id == id);
            if (item is not null)
            {
                item.Status = status;
                if (notes is not null) item.SellerNotes = notes;
                if (!string.IsNullOrWhiteSpace(assignedTeam)) item.AssignedTeam = assignedTeam;
                item.UpdatedAtUtc = DateTime.UtcNow;
                PersistSync();
            }
        }
        finally
        {
            _lock.Release();
        }
    }

    public async Task<List<CustomerDispatchLog>> GetOutboxAsync()
    {
        await _lock.WaitAsync();
        try
        {
            return _db.CustomerOutbox.OrderByDescending(d => d.DispatchedAtUtc).ToList();
        }
        finally
        {
            _lock.Release();
        }
    }

    public async Task AddSyncLogAsync(SyncActivityLog log)
    {
        await _lock.WaitAsync();
        try
        {
            _db.SyncLogs.Add(log);
            if (_db.SyncLogs.Count > 50)
            {
                _db.SyncLogs = _db.SyncLogs.OrderByDescending(l => l.TimestampUtc).Take(50).ToList();
            }
            PersistSync();
        }
        finally
        {
            _lock.Release();
        }
    }

    public async Task<List<SyncActivityLog>> GetSyncLogsAsync()
    {
        await _lock.WaitAsync();
        try
        {
            return _db.SyncLogs.OrderByDescending(l => l.TimestampUtc).ToList();
        }
        finally
        {
            _lock.Release();
        }
    }

    public async Task<ExecutiveReport?> GetLatestExecutiveReportAsync()
    {
        await _lock.WaitAsync();
        try
        {
            return _db.LatestExecutiveReport;
        }
        finally
        {
            _lock.Release();
        }
    }

    public async Task SaveExecutiveReportAsync(ExecutiveReport report)
    {
        await _lock.WaitAsync();
        try
        {
            _db.LatestExecutiveReport = report;
            PersistSync();
        }
        finally
        {
            _lock.Release();
        }
    }

    public async Task<SellerAdvisorMessage?> GetLatestAdvisorMessageAsync()
    {
        await _lock.WaitAsync();
        try
        {
            return _db.LatestAdvisorMessage;
        }
        finally
        {
            _lock.Release();
        }
    }

    public async Task SaveAdvisorMessageAsync(SellerAdvisorMessage message)
    {
        await _lock.WaitAsync();
        try
        {
            _db.LatestAdvisorMessage = message;
            PersistSync();
        }
        finally
        {
            _lock.Release();
        }
    }

    private const string DefaultAdminPasswordHash = "100000.ECw6Xjc4KTAmhOu681BFYw==.z6fpFpg1CHEnodZdUkqByQwKwOtQMHSpM2FbZgaFsqM=";

    private (string Email, string Name, string StoreName, string PasswordHash, string? PlainOverride) GetConfiguredAdminSpec()
    {
        var email = (Environment.GetEnvironmentVariable("ADMIN_EMAIL")
            ?? _config["AdminAuth:Email"]
            ?? "kumarayush12708@gmail.com").Trim().ToLowerInvariant();
        var name = (Environment.GetEnvironmentVariable("ADMIN_NAME")
            ?? _config["AdminAuth:Name"]
            ?? "Ayush Kumar").Trim();
        var storeName = (Environment.GetEnvironmentVariable("ADMIN_STORE_NAME")
            ?? _config["AdminAuth:StoreName"]
            ?? "TechVibe India").Trim();
        var plainOverride = Environment.GetEnvironmentVariable("ADMIN_PASSWORD");
        var hash = _config["AdminAuth:PasswordHash"];
        if (string.IsNullOrWhiteSpace(hash)) hash = DefaultAdminPasswordHash;
        return (email, name, storeName, hash, string.IsNullOrWhiteSpace(plainOverride) ? null : plainOverride.Trim());
    }

    private void EnsureSingleAdminUser()
    {
        var spec = GetConfiguredAdminSpec();
        var existing = _db.Users?.FirstOrDefault(u => u.Email.Equals(spec.Email, StringComparison.OrdinalIgnoreCase));
        var admin = new AdminUser
        {
            Id = existing?.Id ?? "ADM-OWNER",
            FullName = spec.Name,
            Email = spec.Email,
            StoreName = spec.StoreName,
            Role = "Seller Admin",
            PasswordHash = string.IsNullOrWhiteSpace(spec.PlainOverride) ? spec.PasswordHash : PasswordHasher.Hash(spec.PlainOverride),
            CreatedAtUtc = existing?.CreatedAtUtc ?? DateTime.UtcNow,
            LastLoginAtUtc = existing?.LastLoginAtUtc
        };
        _db.Users = new List<AdminUser> { admin };
    }

    public async Task<(bool Ok, AdminUser? User)> AuthenticateAdminAsync(string email, string password)
    {
        var normalized = email.Trim().ToLowerInvariant();
        var spec = GetConfiguredAdminSpec();
        if (!normalized.Equals(spec.Email, StringComparison.OrdinalIgnoreCase))
        {
            return (false, null);
        }

        bool passwordOk;
        if (!string.IsNullOrEmpty(spec.PlainOverride))
        {
            var a = Encoding.UTF8.GetBytes(password);
            var b = Encoding.UTF8.GetBytes(spec.PlainOverride);
            passwordOk = a.Length == b.Length && CryptographicOperations.FixedTimeEquals(a, b);
        }
        else
        {
            passwordOk = PasswordHasher.Verify(password, spec.PasswordHash);
        }

        if (!passwordOk)
        {
            return (false, null);
        }

        await _lock.WaitAsync();
        try
        {
            EnsureSingleAdminUser();
            var user = _db.Users[0];
            user.LastLoginAtUtc = DateTime.UtcNow;
            PersistSync();
            return (true, CloneAdmin(user));
        }
        finally
        {
            _lock.Release();
        }
    }

    private static AdminUser CloneAdmin(AdminUser u) => new()
    {
        Id = u.Id,
        FullName = u.FullName,
        Email = u.Email,
        StoreName = u.StoreName,
        Role = u.Role,
        PasswordHash = string.Empty,
        CreatedAtUtc = u.CreatedAtUtc,
        LastLoginAtUtc = u.LastLoginAtUtc
    };
}
