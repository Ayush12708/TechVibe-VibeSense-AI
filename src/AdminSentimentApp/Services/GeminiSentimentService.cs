using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;
using AdminSentimentApp.Models;

namespace AdminSentimentApp.Services;

public class GeminiSentimentService
{
    private readonly HttpClient _http;
    private readonly ILogger<GeminiSentimentService> _logger;
    private readonly JsonSerializerOptions _jsonOptions = new()
    {
        PropertyNameCaseInsensitive = true
    };

    private static readonly string[] FallbackModels =
    {
        "gemini-3.5-flash-lite",
        "gemini-3-flash-preview",
        "gemini-4-hydrogen"
    };

    public GeminiSentimentService(HttpClient http, ILogger<GeminiSentimentService> logger)
    {
        _http = http;
        _http.Timeout = TimeSpan.FromSeconds(45);
        _logger = logger;
    }

    public async Task<List<string>> ListAvailableModelsAsync(string apiKey)
    {
        var defaults = new List<string>
        {
            "gemini-3.5-flash-lite",
            "gemini-3-flash-preview",
            "gemini-4-hydrogen",
            "gemini-3.5-flash",
            "gemini-3.8-flash",
            "gemini-flash-latest"
        };

        if (string.IsNullOrWhiteSpace(apiKey)) return defaults;

        try
        {
            var url = $"https://generativelanguage.googleapis.com/v1beta/models?key={Uri.EscapeDataString(apiKey)}";
            using var res = await _http.GetAsync(url);
            if (!res.IsSuccessStatusCode) return defaults;

            using var doc = JsonDocument.Parse(await res.Content.ReadAsStringAsync());
            if (!doc.RootElement.TryGetProperty("models", out var modelsArr)) return defaults;

            var fetched = new List<string>();
            foreach (var m in modelsArr.EnumerateArray())
            {
                var name = m.TryGetProperty("name", out var nEl) ? nEl.GetString() ?? "" : "";
                if (!name.Contains("gemini", StringComparison.OrdinalIgnoreCase)) continue;
                if (name.Contains("tts", StringComparison.OrdinalIgnoreCase) ||
                    name.Contains("image", StringComparison.OrdinalIgnoreCase) ||
                    name.Contains("transcribe", StringComparison.OrdinalIgnoreCase))
                    continue;

                if (m.TryGetProperty("supportedGenerationMethods", out var methods))
                {
                    bool supportsGen = methods.EnumerateArray().Any(x => x.GetString() == "generateContent");
                    if (!supportsGen) continue;
                }

                var shortName = name.StartsWith("models/", StringComparison.OrdinalIgnoreCase) ? name[7..] : name;
                // Exclude deprecated 2.5/2.0 defaults from top suggestions if newer models exist, keep in list if needed
                if (!string.IsNullOrWhiteSpace(shortName)) fetched.Add(shortName);
            }

            if (fetched.Count == 0) return defaults;

            // Put recommended working models first, followed by remaining fetched models
            var ordered = defaults.Where(d => fetched.Contains(d, StringComparer.OrdinalIgnoreCase)).ToList();
            foreach (var f in fetched)
            {
                if (!ordered.Contains(f, StringComparer.OrdinalIgnoreCase) &&
                    !f.StartsWith("gemini-2.", StringComparison.OrdinalIgnoreCase))
                {
                    ordered.Add(f);
                }
            }
            return ordered.Count > 0 ? ordered : fetched;
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Could not list Gemini models");
            return defaults;
        }
    }

    public async Task<(bool Ok, SentimentAnalysisRecord? Record, string? Error)> AnalyzeReviewAsync(
        StoreReviewDto review,
        AnalyzerSettings settings,
        string sourceChannel = "Storefront",
        string? externalUrl = null)
    {
        if (string.IsNullOrWhiteSpace(settings.GeminiApiKey))
        {
            return (false, null, "Gemini API Key is not configured. Add your key in Settings to analyze reviews.");
        }

        try
        {
            var (ai, modelUsed) = await CallGeminiForReviewAsync(review, settings, sourceChannel);
            if (ai is null)
            {
                return (false, null, "Gemini returned an empty structured response.");
            }

            var record = BuildRecordFromAi(
                review,
                ai,
                $"Gemini API ({modelUsed})",
                modelUsed,
                settings.AutoOfferCouponOnNegative,
                sourceChannel,
                externalUrl);
            return (true, record, null);
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Gemini API call failed for review {ReviewId}", review.Id);
            return (false, null, ShortError(ex.Message));
        }
    }

    public async Task<(bool Ok, string Message)> TestGeminiConnectionAsync(AnalyzerSettings settings)
    {
        if (string.IsNullOrWhiteSpace(settings.GeminiApiKey))
        {
            return (false, "No Gemini API key configured. Enter your key above or set GEMINI_API_KEY.");
        }

        try
        {
            var payload = new
            {
                contents = new[]
                {
                    new
                    {
                        parts = new[]
                        {
                            new { text = "Reply with JSON {\"status\":\"ok\",\"model\":\"ready\"} only." }
                        }
                    }
                },
                generationConfig = new
                {
                    responseMimeType = "application/json",
                    temperature = 0.0
                }
            };

            var (ok, _, modelUsed, err) = await PostGenerateContentWithFallbackAsync(payload, settings);
            if (!ok)
            {
                return (false, err ?? "Gemini connection failed.");
            }

            return modelUsed == settings.GeminiModel
                ? (true, $"Connected to Gemini ({modelUsed}) successfully!")
                : (true, $"Connected via {modelUsed} (selected {settings.GeminiModel} was unavailable for this key; consider switching model in Settings).");
        }
        catch (Exception ex)
        {
            return (false, $"Connection error: {ex.Message}");
        }
    }

    public async Task<(bool Ok, ExecutiveReport? Report, string? Error)> GenerateExecutiveReportAsync(
        List<SentimentAnalysisRecord> analyses,
        AnalyzerSettings settings)
    {
        if (analyses.Count == 0)
        {
            return (false, null, "No analyzed reviews available yet. Sync and analyze reviews first.");
        }

        if (string.IsNullOrWhiteSpace(settings.GeminiApiKey))
        {
            return (false, null, "Gemini API Key is required to generate an Executive Report. Configure it in Settings.");
        }

        try
        {
            var summaryPayload = analyses.Take(40).Select(a => new
            {
                a.ProductName,
                a.SourceChannel,
                a.Rating,
                a.SentimentLabel,
                a.SentimentScore,
                a.SellerCategory,
                a.SellerSummary,
                a.SellerRootCause
            });

            var prompt =
                "You are a senior e-commerce customer experience strategist. Analyze these real product review and social sentiment records and produce a concise executive report for the seller.\n" +
                "Return JSON with fields: headline (string), strengths (array of 3 concise bullets), risksAndComplaints (array of 3 concise bullets), strategicRecommendations (array of 4 concrete action steps).\n\n" +
                "Reviews Data:\n" + JsonSerializer.Serialize(summaryPayload);

            var reqBody = new
            {
                contents = new[] { new { parts = new[] { new { text = prompt } } } },
                generationConfig = new
                {
                    temperature = 0.25,
                    responseMimeType = "application/json",
                    responseSchema = new
                    {
                        type = "OBJECT",
                        properties = new
                        {
                            headline = new { type = "STRING" },
                            strengths = new { type = "ARRAY", items = new { type = "STRING" } },
                            risksAndComplaints = new { type = "ARRAY", items = new { type = "STRING" } },
                            strategicRecommendations = new { type = "ARRAY", items = new { type = "STRING" } }
                        },
                        required = new[] { "headline", "strengths", "risksAndComplaints", "strategicRecommendations" }
                    }
                }
            };

            var (ok, text, modelUsed, err) = await PostGenerateContentWithFallbackAsync(reqBody, settings);
            if (!ok || string.IsNullOrWhiteSpace(text))
            {
                return (false, null, err ?? "Gemini returned an empty executive report.");
            }

            var dto = JsonSerializer.Deserialize<ExecutiveReportDto>(text, _jsonOptions);
            if (dto is null)
            {
                return (false, null, "Could not parse Gemini executive report JSON.");
            }

            return (true, new ExecutiveReport
            {
                GeneratedAtUtc = DateTime.UtcNow,
                EngineUsed = $"Gemini API ({modelUsed})",
                Headline = dto.Headline,
                Strengths = dto.Strengths ?? new(),
                RisksAndComplaints = dto.RisksAndComplaints ?? new(),
                StrategicRecommendations = dto.StrategicRecommendations ?? new()
            }, null);
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Gemini executive report failed");
            return (false, null, ShortError(ex.Message));
        }
    }

    public async Task<(bool Ok, SellerAdvisorMessage? Message, string? Error)> AskSellerAdvisorAsync(
        string question,
        List<SentimentAnalysisRecord> analyses,
        List<StoreProductDto> products,
        StoreStatsDto? stats,
        AnalyzerSettings settings)
    {
        if (string.IsNullOrWhiteSpace(settings.GeminiApiKey))
        {
            return (false, null, "Gemini API Key is required for the AI Seller Advisor. Configure it in Settings.");
        }

        question = question.Trim();
        try
        {
            var contextObj = new
            {
                storeStats = stats,
                products = products.Take(25).Select(p => new { p.Name, p.Category, p.Price, p.StockQuantity, p.ReviewCount, p.AverageRating, p.UnitsSold, p.Revenue }),
                recentReviews = analyses.Take(30).Select(a => new { a.ProductName, a.SourceChannel, a.Rating, a.SentimentLabel, a.SentimentScore, a.Urgency, a.SellerCategory, a.SellerRootCause, a.ReviewTitle, a.ReviewComment })
            };

            var prompt =
                "You are an AI E-Commerce Seller Strategy Advisor for an Indian online store (prices in INR ₹, pan-India PIN-code shipping, UPI & COD payments). Answer the seller's question directly and concisely (3-6 bullet points or short paragraphs) using ONLY the real catalog, revenue (in ₹), and sentiment data provided below.\n\n" +
                $"Seller Question: {question}\n\n" +
                "Live Store & Sentiment Context:\n" + JsonSerializer.Serialize(contextObj);

            var payload = new
            {
                contents = new[] { new { parts = new[] { new { text = prompt } } } },
                generationConfig = new { temperature = 0.3 }
            };

            var (ok, text, modelUsed, err) = await PostGenerateContentWithFallbackAsync(payload, settings);
            if (!ok || string.IsNullOrWhiteSpace(text))
            {
                return (false, null, err ?? "Gemini returned an empty advisor response.");
            }

            return (true, new SellerAdvisorMessage
            {
                Question = question,
                Answer = text.Trim(),
                EngineUsed = $"Gemini API ({modelUsed})",
                AskedAtUtc = DateTime.UtcNow
            }, null);
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Gemini Seller Advisor call failed");
            return (false, null, ShortError(ex.Message));
        }
    }

    public async Task<(bool Ok, string RewrittenText, string? Error)> RewriteCustomerReplyAsync(
        string originalMessage,
        string tone,
        string productName,
        string customerName,
        AnalyzerSettings settings)
    {
        if (string.IsNullOrWhiteSpace(settings.GeminiApiKey))
        {
            return (false, originalMessage, "Gemini API Key is required to rewrite replies.");
        }

        try
        {
            var prompt =
                $"Rewrite this customer support reply for {customerName} about {productName} in a '{tone}' tone. Keep it under 90 words, clear, helpful, and preserve any coupon code mentioned.\n\nOriginal Reply:\n{originalMessage}";
            var payload = new
            {
                contents = new[] { new { parts = new[] { new { text = prompt } } } },
                generationConfig = new { temperature = 0.4 }
            };

            var (ok, txt, _, err) = await PostGenerateContentWithFallbackAsync(payload, settings);
            if (ok && !string.IsNullOrWhiteSpace(txt)) return (true, txt.Trim(), null);
            return (false, originalMessage, err ?? "Empty response from Gemini.");
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Rewrite reply failed");
            return (false, originalMessage, ShortError(ex.Message));
        }
    }

    private async Task<(GeminiReviewResult? Result, string ModelUsed)> CallGeminiForReviewAsync(
        StoreReviewDto review,
        AnalyzerSettings settings,
        string sourceChannel)
    {
        var ratingText = review.Rating > 0 ? $"{review.Rating}/5" : "N/A (Social Post)";
        var prompt =
            $"Analyze the following {sourceChannel} product feedback/review for an Indian e-commerce seller (TechVibe, currency INR ₹).\n" +
            $"Brand Voice for customer reply: {settings.BrandVoice}.\n" +
            $"Policy: Only offer a goodwill coupon code 'CARE15' if the review is Negative and mentions a product defect or delivery/packaging issue. Otherwise leave couponOffered empty.\n" +
            $"Generate BOTH:\n" +
            $"1) A personalized, empathetic Customer Feedback reply addressed directly to {review.CustomerName}.\n" +
            $"2) Actionable Seller Feedback (root cause, category, urgency, concrete checklist of 2-4 seller actions).\n\n" +
            $"Source Channel: {sourceChannel}\n" +
            $"Product/Topic: {review.ProductName}\n" +
            $"Verified Buyer: {review.IsVerifiedPurchase}\n" +
            $"Star Rating: {ratingText}\n" +
            $"Review Title: {review.Title}\n" +
            $"Review Text: {review.Comment}";

        var payload = new
        {
            contents = new[]
            {
                new
                {
                    parts = new[] { new { text = prompt } }
                }
            },
            generationConfig = new
            {
                temperature = 0.2,
                responseMimeType = "application/json",
                responseSchema = new
                {
                    type = "OBJECT",
                    properties = new
                    {
                        sentimentLabel = new { type = "STRING", @enum = new[] { "Positive", "Neutral", "Negative" } },
                        sentimentScore = new { type = "NUMBER" },
                        confidence = new { type = "NUMBER" },
                        primaryEmotion = new { type = "STRING" },
                        urgency = new { type = "STRING", @enum = new[] { "Critical", "High", "Medium", "Low" } },
                        keyTopics = new { type = "ARRAY", items = new { type = "STRING" } },
                        aspects = new
                        {
                            type = "ARRAY",
                            items = new
                            {
                                type = "OBJECT",
                                properties = new
                                {
                                    aspect = new { type = "STRING" },
                                    sentiment = new { type = "STRING", @enum = new[] { "Positive", "Neutral", "Negative" } },
                                    evidence = new { type = "STRING" }
                                },
                                required = new[] { "aspect", "sentiment", "evidence" }
                            }
                        },
                        customerFeedbackTitle = new { type = "STRING" },
                        customerFeedbackMessage = new { type = "STRING" },
                        couponOffered = new { type = "STRING" },
                        sellerCategory = new { type = "STRING" },
                        sellerSummary = new { type = "STRING" },
                        sellerRootCause = new { type = "STRING" },
                        sellerActionItems = new { type = "ARRAY", items = new { type = "STRING" } }
                    },
                    required = new[]
                    {
                        "sentimentLabel", "sentimentScore", "confidence", "primaryEmotion", "urgency",
                        "keyTopics", "aspects", "customerFeedbackTitle", "customerFeedbackMessage",
                        "sellerCategory", "sellerSummary", "sellerRootCause", "sellerActionItems"
                    }
                }
            }
        };

        var (ok, rawJson, modelUsed, err) = await PostGenerateContentWithFallbackAsync(payload, settings);
        if (!ok || string.IsNullOrWhiteSpace(rawJson))
        {
            throw new HttpRequestException(err ?? "Gemini returned an empty response.");
        }

        return (JsonSerializer.Deserialize<GeminiReviewResult>(rawJson, _jsonOptions), modelUsed);
    }

    private async Task<(bool Ok, string? Text, string ModelUsed, string? Error)> PostGenerateContentWithFallbackAsync(
        object payload,
        AnalyzerSettings settings)
    {
        var candidates = new List<string>();
        if (!string.IsNullOrWhiteSpace(settings.GeminiModel))
        {
            candidates.Add(settings.GeminiModel.Trim());
        }
        foreach (var fb in FallbackModels)
        {
            if (!candidates.Contains(fb, StringComparer.OrdinalIgnoreCase))
            {
                candidates.Add(fb);
            }
        }

        string? lastError = null;
        foreach (var model in candidates)
        {
            var endpoint = $"https://generativelanguage.googleapis.com/v1beta/models/{Uri.EscapeDataString(model)}:generateContent?key={Uri.EscapeDataString(settings.GeminiApiKey)}";
            try
            {
                using var res = await _http.PostAsJsonAsync(endpoint, payload);
                if (res.IsSuccessStatusCode)
                {
                    var text = await ExtractGeminiTextAsync(res);
                    if (!string.IsNullOrWhiteSpace(text))
                    {
                        return (true, text, model, null);
                    }
                    lastError = $"Gemini ({model}) returned an empty candidate.";
                    continue;
                }

                var errBody = await res.Content.ReadAsStringAsync();
                lastError = $"Gemini ({model}) HTTP {(int)res.StatusCode}: {ShortError(errBody)}";

                // Only try fallback models on 404 (model unavailable for key) or 503/429 (transient capacity)
                if (res.StatusCode is not (HttpStatusCode.NotFound or HttpStatusCode.ServiceUnavailable or HttpStatusCode.TooManyRequests))
                {
                    return (false, null, model, lastError);
                }
            }
            catch (Exception ex)
            {
                lastError = $"Gemini ({model}) error: {ShortError(ex.Message)}";
            }
        }

        return (false, null, candidates.FirstOrDefault() ?? settings.GeminiModel, lastError);
    }

    private static async Task<string?> ExtractGeminiTextAsync(HttpResponseMessage res)
    {
        using var doc = JsonDocument.Parse(await res.Content.ReadAsStringAsync());
        if (!doc.RootElement.TryGetProperty("candidates", out var candidates) || candidates.GetArrayLength() == 0)
            return null;

        var first = candidates[0];
        if (!first.TryGetProperty("content", out var content) ||
            !content.TryGetProperty("parts", out var parts) ||
            parts.GetArrayLength() == 0)
            return null;

        return parts[0].GetProperty("text").GetString();
    }

    private static SentimentAnalysisRecord BuildRecordFromAi(
        StoreReviewDto review,
        GeminiReviewResult ai,
        string source,
        string model,
        bool autoOfferCoupon,
        string sourceChannel,
        string? externalUrl)
    {
        var coupon = string.IsNullOrWhiteSpace(ai.CouponOffered) ? null : ai.CouponOffered.Trim();
        if (!autoOfferCoupon && string.Equals(coupon, "CARE15", StringComparison.OrdinalIgnoreCase))
        {
            coupon = null;
        }

        return new SentimentAnalysisRecord
        {
            ReviewId = review.Id,
            ProductId = review.ProductId,
            ProductName = review.ProductName,
            CustomerName = review.CustomerName,
            CustomerEmail = review.CustomerEmail,
            Rating = review.Rating,
            ReviewTitle = review.Title,
            ReviewComment = review.Comment,
            IsVerifiedPurchase = review.IsVerifiedPurchase,
            SourceChannel = sourceChannel,
            ExternalUrl = externalUrl,
            ReviewCreatedAtUtc = review.CreatedAtUtc,
            SentimentLabel = NormalizeLabel(ai.SentimentLabel),
            SentimentScore = Math.Clamp(ai.SentimentScore, -1.0, 1.0),
            Confidence = Math.Clamp(ai.Confidence, 0.0, 1.0),
            PrimaryEmotion = string.IsNullOrWhiteSpace(ai.PrimaryEmotion) ? "Neutral" : ai.PrimaryEmotion,
            Urgency = NormalizeUrgency(ai.Urgency),
            KeyTopics = ai.KeyTopics?.Take(6).ToList() ?? new(),
            Aspects = ai.Aspects?.Select(a => new AspectSentiment
            {
                Aspect = a.Aspect,
                Sentiment = NormalizeLabel(a.Sentiment),
                Evidence = a.Evidence
            }).ToList() ?? new(),
            CustomerFeedbackTitle = ai.CustomerFeedbackTitle,
            CustomerFeedbackMessage = ai.CustomerFeedbackMessage,
            CouponOffered = coupon,
            SellerCategory = string.IsNullOrWhiteSpace(ai.SellerCategory) ? "General" : ai.SellerCategory,
            SellerSummary = ai.SellerSummary,
            SellerRootCause = ai.SellerRootCause,
            SellerActionItems = ai.SellerActionItems ?? new(),
            AnalysisSource = source,
            ModelUsed = model,
            AnalyzedAtUtc = DateTime.UtcNow
        };
    }

    private static string NormalizeLabel(string? s) => s?.Trim().ToLowerInvariant() switch
    {
        "positive" => "Positive",
        "negative" => "Negative",
        _ => "Neutral"
    };

    private static string NormalizeUrgency(string? s) => s?.Trim().ToLowerInvariant() switch
    {
        "critical" => "Critical",
        "high" => "High",
        "medium" => "Medium",
        _ => "Low"
    };

    private static string ShortError(string msg) =>
        msg.Length <= 160 ? msg : msg[..160] + "...";

    private sealed class GeminiReviewResult
    {
        [JsonPropertyName("sentimentLabel")] public string SentimentLabel { get; set; } = "Neutral";
        [JsonPropertyName("sentimentScore")] public double SentimentScore { get; set; }
        [JsonPropertyName("confidence")] public double Confidence { get; set; }
        [JsonPropertyName("primaryEmotion")] public string PrimaryEmotion { get; set; } = string.Empty;
        [JsonPropertyName("urgency")] public string Urgency { get; set; } = "Low";
        [JsonPropertyName("keyTopics")] public List<string>? KeyTopics { get; set; }
        [JsonPropertyName("aspects")] public List<AspectSentiment>? Aspects { get; set; }
        [JsonPropertyName("customerFeedbackTitle")] public string CustomerFeedbackTitle { get; set; } = string.Empty;
        [JsonPropertyName("customerFeedbackMessage")] public string CustomerFeedbackMessage { get; set; } = string.Empty;
        [JsonPropertyName("couponOffered")] public string? CouponOffered { get; set; }
        [JsonPropertyName("sellerCategory")] public string SellerCategory { get; set; } = string.Empty;
        [JsonPropertyName("sellerSummary")] public string SellerSummary { get; set; } = string.Empty;
        [JsonPropertyName("sellerRootCause")] public string SellerRootCause { get; set; } = string.Empty;
        [JsonPropertyName("sellerActionItems")] public List<string>? SellerActionItems { get; set; }
    }

    private sealed class ExecutiveReportDto
    {
        [JsonPropertyName("headline")] public string Headline { get; set; } = string.Empty;
        [JsonPropertyName("strengths")] public List<string>? Strengths { get; set; }
        [JsonPropertyName("risksAndComplaints")] public List<string>? RisksAndComplaints { get; set; }
        [JsonPropertyName("strategicRecommendations")] public List<string>? StrategicRecommendations { get; set; }
    }
}
