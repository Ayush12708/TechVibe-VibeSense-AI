using Microsoft.AspNetCore.Mvc;
using StorefrontApp.Data;
using StorefrontApp.Models;

namespace StorefrontApp.Controllers;

public class OrdersController : Controller
{
    private readonly StoreDataService _store;

    public OrdersController(StoreDataService store)
    {
        _store = store;
    }

    public async Task<IActionResult> Index(string? email)
    {
        var orders = await _store.GetOrdersAsync(email);
        var notifications = await _store.GetNotificationsAsync(email);
        var reviews = await _store.GetReviewsAsync();
        if (!string.IsNullOrWhiteSpace(email))
        {
            reviews = reviews.Where(r => r.CustomerEmail.Equals(email.Trim(), StringComparison.OrdinalIgnoreCase)).ToList();
        }

        var vm = new OrdersInboxViewModel
        {
            FilterEmail = email,
            Orders = orders,
            Notifications = notifications,
            Reviews = reviews,
            CartCount = HttpContext.Session.GetCart().Sum(c => c.Quantity)
        };
        return View(vm);
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> MarkRead(string id, string? email)
    {
        await _store.MarkNotificationReadAsync(id);
        return RedirectToAction(nameof(Index), new { email });
    }
}
