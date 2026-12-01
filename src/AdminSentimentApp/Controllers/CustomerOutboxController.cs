using AdminSentimentApp.Data;
using Microsoft.AspNetCore.Mvc;

namespace AdminSentimentApp.Controllers;

public class CustomerOutboxController : Controller
{
    private readonly AdminDataService _db;

    public CustomerOutboxController(AdminDataService db)
    {
        _db = db;
    }

    public async Task<IActionResult> Index()
    {
        var outbox = await _db.GetOutboxAsync();
        return View(outbox);
    }
}
