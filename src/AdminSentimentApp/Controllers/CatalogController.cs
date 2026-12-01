using AdminSentimentApp.Data;
using AdminSentimentApp.Models;
using AdminSentimentApp.Services;
using Microsoft.AspNetCore.Mvc;

namespace AdminSentimentApp.Controllers;

public class CatalogController : Controller
{
    private readonly AdminDataService _db;
    private readonly StorefrontClient _storeClient;
    private readonly ReviewSyncPipeline _pipeline;

    public CatalogController(
        AdminDataService db,
        StorefrontClient storeClient,
        ReviewSyncPipeline pipeline)
    {
        _db = db;
        _storeClient = storeClient;
        _pipeline = pipeline;
    }

    public async Task<IActionResult> Index()
    {
        var settings = await _db.GetSettingsAsync();
        var (connected, _, _) = await _storeClient.CheckHealthAsync(settings);
        var products = connected ? await _storeClient.FetchProductsAsync(settings) : new List<StoreProductDto>();
        var orders = connected ? await _storeClient.FetchOrdersAsync(settings) : new List<StoreOrderDto>();
        var stats = connected ? await _storeClient.FetchStatsAsync(settings) : null;

        return View(new CatalogManagementViewModel
        {
            StorefrontConnected = connected,
            Products = products,
            Orders = orders,
            Stats = stats
        });
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> UpsertProduct(
        string? id,
        string name,
        string? sku,
        string? brand,
        string category,
        decimal price,
        decimal? originalPrice,
        int stockQuantity,
        string shortDescription,
        string? imageUrl,
        string? badge)
    {
        var settings = await _db.GetSettingsAsync();
        var (ok, msg) = await _storeClient.UpsertProductAsync(settings, new
        {
            id,
            name,
            sku = sku ?? "",
            brand = brand ?? "NovaGear",
            category,
            price,
            originalPrice,
            stockQuantity,
            shortDescription = string.IsNullOrWhiteSpace(shortDescription) ? name : shortDescription,
            imageUrl,
            badge
        });

        TempData[ok ? "Success" : "Error"] = msg;
        return RedirectToAction(nameof(Index));
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> UpdateOrderStatus(string orderId, string status)
    {
        var settings = await _db.GetSettingsAsync();
        var (ok, msg) = await _storeClient.UpdateOrderStatusAsync(settings, orderId, status);
        TempData[ok ? "Success" : "Error"] = msg;
        return RedirectToAction(nameof(Index));
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> SyncRealCatalog()
    {
        var settings = await _db.GetSettingsAsync();
        var (ok, msg) = await _storeClient.TriggerRealCatalogSyncAsync(settings);
        if (ok)
        {
            var log = await _pipeline.RunSyncAsync("CatalogSync");
            TempData["Success"] = $"{msg} | {log.SummaryMessage}";
        }
        else
        {
            TempData["Error"] = msg;
        }
        return RedirectToAction(nameof(Index));
    }
}
