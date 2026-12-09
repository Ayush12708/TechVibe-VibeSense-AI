using AdminSentimentApp.Data;
using AdminSentimentApp.Services;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Authorization;

var builder = WebApplication.CreateBuilder(args);

var authSecret = Environment.GetEnvironmentVariable("AUTH_COOKIE_SECRET")
    ?? builder.Configuration["StoreIntegration:SharedApiKey"]
    ?? "techvibe-vibesense-shared-2026";

builder.Services.AddControllersWithViews();
builder.Services.AddAuthentication(CookieAuthenticationDefaults.AuthenticationScheme)
    .AddCookie(options =>
    {
        options.Cookie.Name = ".VibeSense.Auth";
        options.Cookie.HttpOnly = true;
        options.Cookie.SameSite = SameSiteMode.Lax;
        options.Cookie.MaxAge = TimeSpan.FromDays(30);
        options.LoginPath = "/Account/Login";
        options.AccessDeniedPath = "/Account/Login";
        options.ExpireTimeSpan = TimeSpan.FromDays(30);
        options.SlidingExpiration = true;
        options.TicketDataFormat = new StableCookieTicketDataFormat(authSecret, "AdminAuthCookie");
    });
builder.Services.AddAuthorization(options =>
{
    options.FallbackPolicy = new AuthorizationPolicyBuilder()
        .RequireAuthenticatedUser()
        .Build();
});
builder.Services.AddSingleton<AdminDataService>();
builder.Services.AddHttpClient<StorefrontClient>();
builder.Services.AddHttpClient<GeminiSentimentService>();
builder.Services.AddHttpClient<SocialDataFetcherService>();
builder.Services.AddSingleton<ReviewSyncPipeline>();
builder.Services.AddHostedService<AutoSyncBackgroundService>();

var app = builder.Build();

if (!app.Environment.IsDevelopment())
{
    app.UseExceptionHandler("/Dashboard/Error");
}

app.UseStaticFiles();
app.UseRouting();
app.UseAuthentication();
app.UseAuthorization();

app.MapGet("/health", () => Results.Ok(new { status = "Healthy", service = "VibeSense AI" })).AllowAnonymous();

app.MapControllerRoute(
    name: "default",
    pattern: "{controller=Dashboard}/{action=Index}/{id?}");

app.Run();
