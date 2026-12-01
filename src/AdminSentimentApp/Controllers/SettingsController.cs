using AdminSentimentApp.Data;
using AdminSentimentApp.Models;
using AdminSentimentApp.Services;
using Microsoft.AspNetCore.Mvc;

namespace AdminSentimentApp.Controllers;

public class SettingsController : Controller
{
    private readonly AdminDataService _db;
    private readonly StorefrontClient _storeClient;
    private readonly GeminiSentimentService _gemini;

    public SettingsController(
        AdminDataService db,
        StorefrontClient storeClient,
        GeminiSentimentService gemini)
    {
        _db = db;
        _storeClient = storeClient;
        _gemini = gemini;
    }

    public async Task<IActionResult> Index()
    {
        var settings = await _db.GetSettingsAsync();
        ViewBag.AvailableModels = await _gemini.ListAvailableModelsAsync(settings.GeminiApiKey);
        return View(settings);
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Save(AnalyzerSettings input, string? newGeminiApiKey)
    {
        var current = await _db.GetSettingsAsync();
        if (!string.IsNullOrWhiteSpace(newGeminiApiKey))
        {
            input.GeminiApiKey = newGeminiApiKey.Trim();
        }
        else
        {
            input.GeminiApiKey = current.GeminiApiKey;
        }

        await _db.SaveSettingsAsync(input);
        TempData["Success"] = "Settings saved successfully.";
        return RedirectToAction(nameof(Index));
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> ClearGeminiKey()
    {
        var current = await _db.GetSettingsAsync();
        current.GeminiApiKey = string.Empty;
        await _db.SaveSettingsAsync(current);
        TempData["Success"] = "Gemini API key cleared.";
        return RedirectToAction(nameof(Index));
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> TestStorefront()
    {
        var settings = await _db.GetSettingsAsync();
        var (connected, health, err) = await _storeClient.CheckHealthAsync(settings);
        TempData[connected ? "Success" : "Error"] = connected
            ? $"Connected to {health?.Service}: {health?.ProductCount} products, {health?.ReviewCount} reviews ({health?.PendingAiReviewCount} pending)."
            : $"Storefront connection failed: {err}";
        return RedirectToAction(nameof(Index));
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> TestGemini()
    {
        var settings = await _db.GetSettingsAsync();
        var (ok, msg) = await _gemini.TestGeminiConnectionAsync(settings);
        TempData[ok ? "Success" : "Error"] = msg;
        return RedirectToAction(nameof(Index));
    }
}
