using AdminSentimentApp.Data;
using AdminSentimentApp.Models;
using AdminSentimentApp.Services;
using Microsoft.AspNetCore.Mvc;

namespace AdminSentimentApp.Controllers;

public class SellerFeedbackController : Controller
{
    private readonly AdminDataService _db;
    private readonly GeminiSentimentService _gemini;
    private readonly StorefrontClient _storeClient;

    public SellerFeedbackController(
        AdminDataService db,
        GeminiSentimentService gemini,
        StorefrontClient storeClient)
    {
        _db = db;
        _gemini = gemini;
        _storeClient = storeClient;
    }

    public async Task<IActionResult> Index(string? status, string? priority, string? team)
    {
        var items = await _db.GetSellerFeedbackAsync();
        var analyses = await _db.GetAnalysesAsync();
        var report = await _db.GetLatestExecutiveReportAsync();
        var advisor = await _db.GetLatestAdvisorMessageAsync();

        IEnumerable<SellerFeedbackItem> filtered = items;
        if (!string.IsNullOrWhiteSpace(status))
            filtered = filtered.Where(i => i.Status.Equals(status, StringComparison.OrdinalIgnoreCase));
        if (!string.IsNullOrWhiteSpace(priority))
            filtered = filtered.Where(i => i.Priority.Equals(priority, StringComparison.OrdinalIgnoreCase));
        if (!string.IsNullOrWhiteSpace(team))
            filtered = filtered.Where(i => i.AssignedTeam.Equals(team, StringComparison.OrdinalIgnoreCase));

        var ordered = filtered
            .OrderBy(i => i.Status == "Resolved" ? 1 : 0)
            .ThenBy(i => i.Priority switch { "Critical" => 0, "High" => 1, "Medium" => 2, _ => 3 })
            .ThenByDescending(i => i.CreatedAtUtc)
            .ToList();

        return View(new SellerFeedbackViewModel
        {
            Items = ordered,
            ProductHealth = DashboardController.BuildProductHealth(analyses),
            ExecutiveReport = report,
            AdvisorMessage = advisor,
            StatusFilter = status,
            PriorityFilter = priority,
            TeamFilter = team
        });
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> UpdateStatus(string id, string status, string? sellerNotes, string? assignedTeam)
    {
        await _db.UpdateSellerItemStatusAsync(id, status, sellerNotes, assignedTeam);
        TempData["Success"] = $"Seller action item {id} updated to '{status}'.";
        return RedirectToAction(nameof(Index));
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> GenerateExecutiveReport()
    {
        var analyses = await _db.GetAnalysesAsync();
        var settings = await _db.GetSettingsAsync();
        var (ok, report, err) = await _gemini.GenerateExecutiveReportAsync(analyses, settings);
        if (!ok || report is null)
        {
            TempData["Error"] = err ?? "Could not generate Executive Report.";
            return RedirectToAction(nameof(Index));
        }

        await _db.SaveExecutiveReportAsync(report);
        TempData["Success"] = $"Executive seller report generated via {report.EngineUsed}.";
        return RedirectToAction(nameof(Index));
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> AskAdvisor(string question)
    {
        if (string.IsNullOrWhiteSpace(question))
        {
            TempData["Error"] = "Please enter a question for the AI Seller Advisor.";
            return RedirectToAction(nameof(Index));
        }

        var settings = await _db.GetSettingsAsync();
        var analyses = await _db.GetAnalysesAsync();
        var products = await _storeClient.FetchProductsAsync(settings);
        var stats = await _storeClient.FetchStatsAsync(settings);

        var (ok, msg, err) = await _gemini.AskSellerAdvisorAsync(question, analyses, products, stats, settings);
        if (!ok || msg is null)
        {
            TempData["Error"] = err ?? "Could not get Seller Advisor response.";
            return RedirectToAction(nameof(Index));
        }

        await _db.SaveAdvisorMessageAsync(msg);
        TempData["Success"] = $"Seller Advisor answered via {msg.EngineUsed}.";
        return RedirectToAction(nameof(Index));
    }
}
