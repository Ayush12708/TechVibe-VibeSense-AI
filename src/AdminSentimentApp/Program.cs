using AdminSentimentApp.Data;
using AdminSentimentApp.Services;

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddControllersWithViews();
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
app.UseAuthorization();

app.MapControllerRoute(
    name: "default",
    pattern: "{controller=Dashboard}/{action=Index}/{id?}");

app.Run();
