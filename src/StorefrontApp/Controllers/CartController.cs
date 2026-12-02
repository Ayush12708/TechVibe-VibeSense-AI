using Microsoft.AspNetCore.Mvc;
using StorefrontApp.Data;
using StorefrontApp.Models;

namespace StorefrontApp.Controllers;

public class CartController : Controller
{
    private readonly StoreDataService _store;

    public CartController(StoreDataService store)
    {
        _store = store;
    }

    public async Task<IActionResult> Index()
    {
        var cart = HttpContext.Session.GetCart();
        var promo = HttpContext.Session.GetPromo();
        var customer = await HttpContext.ResolveCustomerProfileAsync(_store);
        var checkout = new CheckoutInput
        {
            CustomerName = customer.Name,
            CustomerEmail = customer.Email,
            PhoneNumber = customer.PhoneNumber,
            State = customer.State,
            PostalCode = customer.Pincode
        };
        var vm = BuildCartViewModel(cart, promo, checkout);
        return View(vm);
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Add(string productId, int quantity = 1, bool buyNow = false)
    {
        var product = await _store.GetProductByIdAsync(productId);
        if (product is null) return NotFound();

        quantity = Math.Clamp(quantity, 1, Math.Max(1, product.StockQuantity));
        var cart = HttpContext.Session.GetCart();
        var existing = cart.FirstOrDefault(c => c.ProductId == product.Id);

        if (existing is not null)
        {
            existing.Quantity = Math.Min(product.StockQuantity, existing.Quantity + quantity);
        }
        else
        {
            cart.Add(new CartItem
            {
                ProductId = product.Id,
                ProductName = product.Name,
                Category = product.Category,
                UnitPrice = product.Price,
                Quantity = quantity,
                AccentHex = product.AccentHex,
                ImageUrl = product.ImageUrl
            });
        }

        HttpContext.Session.SaveCart(cart);
        TempData["Success"] = $"{product.Name} added to your cart.";

        if (buyNow) return RedirectToAction(nameof(Index));
        return RedirectToAction("Product", "Home", new { id = productId });
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> UpdateQuantity(string productId, int quantity)
    {
        var cart = HttpContext.Session.GetCart();
        var item = cart.FirstOrDefault(c => c.ProductId == productId);
        if (item is not null)
        {
            if (quantity <= 0)
            {
                cart.Remove(item);
            }
            else
            {
                var product = await _store.GetProductByIdAsync(productId);
                var maxQty = product?.StockQuantity ?? 10;
                item.Quantity = Math.Min(maxQty, quantity);
            }
            HttpContext.Session.SaveCart(cart);
        }
        return RedirectToAction(nameof(Index));
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public IActionResult Remove(string productId)
    {
        var cart = HttpContext.Session.GetCart();
        cart.RemoveAll(c => c.ProductId == productId);
        HttpContext.Session.SaveCart(cart);
        return RedirectToAction(nameof(Index));
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public IActionResult ApplyPromo(string? promoCode)
    {
        var rate = StoreDataService.GetDiscountRate(promoCode);
        if (rate > 0)
        {
            HttpContext.Session.SetPromo(promoCode);
            TempData["Success"] = $"Promo code {promoCode!.Trim().ToUpperInvariant()} applied ({rate * 100:0}% off)!";
        }
        else
        {
            HttpContext.Session.SetPromo(null);
            TempData["Error"] = "Invalid or expired voucher code.";
        }
        return RedirectToAction(nameof(Index));
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Checkout(CheckoutInput input)
    {
        var cart = HttpContext.Session.GetCart();
        var promo = string.IsNullOrWhiteSpace(input.PromoCode) ? HttpContext.Session.GetPromo() : input.PromoCode;

        if (!ModelState.IsValid)
        {
            TempData["Error"] = "Please fill in all required shipping and contact fields.";
            return View("Index", BuildCartViewModel(cart, promo, input));
        }

        var (success, error, order) = await _store.CreateOrderAsync(input, cart, promo);
        if (!success || order is null)
        {
            TempData["Error"] = error ?? "Checkout failed.";
            return View("Index", BuildCartViewModel(cart, promo, input));
        }

        HttpContext.Session.SaveCart(new List<CartItem>());
        HttpContext.Session.SetPromo(null);
        HttpContext.Session.SaveCustomerProfile(new CustomerSessionProfile
        {
            Name = input.CustomerName.Trim(),
            Email = input.CustomerEmail.Trim(),
            PhoneNumber = input.PhoneNumber?.Trim() ?? string.Empty,
            State = input.State?.Trim() ?? string.Empty,
            Pincode = input.PostalCode.Trim()
        });

        return RedirectToAction(nameof(OrderSuccess), new { orderId = order.Id });
    }

    public async Task<IActionResult> OrderSuccess(string orderId)
    {
        var order = await _store.GetOrderByIdAsync(orderId);
        if (order is null) return RedirectToAction("Index", "Home");
        return View(order);
    }

    private static CartViewModel BuildCartViewModel(List<CartItem> cart, string? promo, CheckoutInput input)
    {
        var subtotal = cart.Sum(i => i.LineTotal);
        var discountRate = StoreDataService.GetDiscountRate(promo);
        var discount = Math.Round(subtotal * discountRate, 2);
        var afterDiscount = subtotal - discount;
        var shipping = cart.Count == 0 ? 0m : (afterDiscount >= 999m ? 0m : 79m);
        var total = afterDiscount + shipping;

        return new CartViewModel
        {
            Items = cart,
            Subtotal = subtotal,
            DiscountAmount = discount,
            ShippingCost = shipping,
            TotalAmount = total,
            AppliedPromoCode = discountRate > 0 ? promo?.Trim().ToUpperInvariant() : null,
            Checkout = input
        };
    }
}
