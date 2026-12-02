# TechVibe & VibeSense AI — E-Commerce Storefront & Gemini Sentiment Analyzer (ASP.NET Core 10 MVC)

> **Live Buyer Website (TechVibe):** https://simpsons-replica-thehun-gain.trycloudflare.com  
> **Deploy 24/7 on Render:** [![Deploy to Render](https://render.com/images/deploy-to-render-button.svg)](https://render.com/deploy?repo=https://github.com/Ayush12708/TechVibe-VibeSense-AI)

A full-fledged, two-website **ASP.NET Core 10 MVC** solution where:
1. **Buyers** browse products, place orders, and submit product reviews on **TechVibe** (`StorefrontApp`, completely separated from admin UI).
2. **Sellers / Admins** manage catalog/orders and review AI-generated customer & seller insights on **VibeSense AI** (`AdminSentimentApp`), which fetches real storefront and social data and analyzes it via the **Google Gemini REST API**.

---

## Architecture & .NET MVC Solution Structure

The solution ([SentimentSuite.slnx](SentimentSuite.slnx)) separates the Buyer-facing web application and the Admin/Seller web application into two independent ASP.NET Core 10 MVC projects communicating over a key-authenticated REST API (`/api/store/*`):

```text
az_visualizer/
├── SentimentSuite.slnx
├── Dockerfile.storefront
├── Dockerfile.admin
├── docker-compose.yml
├── start-local.sh                    # Runs both MVC apps locally (ports 5101 & 5102)
├── deploy-live-24h.sh                # Release build + Cloudflare Quick Tunnels (HTTP/2)
├── stop-live-24h.sh
└── src/
    ├── StorefrontApp/                # Website 1: TechVibe Buyer Storefront (Port 5101)
    │   ├── Program.cs                # MVC routing, DistributedMemoryCache, Session, StaticFiles
    │   ├── Models/
    │   │   └── StoreModels.cs        # Domain models, ViewModels, IndianFormat (en-IN ₹ & IST)
    │   ├── Data/
    │   │   └── StoreDataService.cs   # Thread-safe SemaphoreSlim JSON store + atomic persistence
    │   ├── Services/
    │   │   ├── RealCatalogFetcherService.cs  # Live catalog sync + USD-to-INR conversion
    │   │   └── CatalogWarmupService.cs       # BackgroundService populating initial products
    │   ├── Controllers/
    │   │   ├── HomeController.cs     # Catalog, Filters, PDP, Wishlist, Review submit, Autocomplete
    │   │   ├── CartController.cs     # Session cart, voucher codes, Indian checkout flow
    │   │   ├── OrdersController.cs   # Order tracking & Buyer Seller-Care Inbox
    │   │   └── Api/StoreApiController.cs # REST API consumed by AdminSentimentApp
    │   └── Views/
    │       ├── Shared/               # _Layout.cshtml, _ProductMedia.cshtml, _ProductSvg.cshtml
    │       ├── Home/                 # Index.cshtml, Product.cshtml, Wishlist.cshtml
    │       ├── Cart/                 # Index.cshtml, OrderSuccess.cshtml
    │       └── Orders/               # Index.cshtml
    │
    └── AdminSentimentApp/            # Website 2: VibeSense AI Admin Portal (Port 5102)
        ├── Program.cs                # Typed HttpClients, Singleton pipeline, HostedService
        ├── Models/
        │   └── AdminModels.cs        # Analysis records, Seller tickets, Outbox, Dashboard VMs
        ├── Data/
        │   └── AdminDataService.cs   # Thread-safe persistence + env/runtime settings management
        ├── Services/
        │   ├── GeminiSentimentService.cs     # Gemini generateContent + responseSchema + fallback
        │   ├── StorefrontClient.cs           # Typed HttpClient for StorefrontApp /api/store/*
        │   ├── ReviewSyncPipeline.cs         # Batched orchestrator (fetch -> Gemini -> publish)
        │   ├── AutoSyncBackgroundService.cs  # Periodic BackgroundService polling (default 15s)
        │   └── SocialDataFetcherService.cs   # Live Reddit & Hacker News (Algolia) feed fetcher
        ├── Controllers/
        │   ├── DashboardController.cs        # Analytics KPIs, Chart.js datasets, manual sync
        │   ├── ReviewsController.cs          # Multi-channel filter, Details, Tone Rewrite, CSV export
        │   ├── SocialFeedController.cs       # Live Reddit/HN search + bulk CSV review importer
        │   ├── SellerFeedbackController.cs   # Ticket workflow, Executive Report, Ask Gemini Advisor
        │   ├── CatalogController.cs          # Live inventory management & order status updates
        │   ├── CustomerOutboxController.cs   # Dispatched buyer reply audit log
        │   └── SettingsController.cs         # Dynamic Gemini model discovery, diagnostics, config
        └── Views/                            # Razor views + Chart.js visualizations
```

---

## How ASP.NET Core MVC Patterns Are Used

### 1. Model-View-Controller (MVC) Separation
- **Domain Models & Strongly-Typed ViewModels** ([StoreModels.cs](src/StorefrontApp/Models/StoreModels.cs), [AdminModels.cs](src/AdminSentimentApp/Models/AdminModels.cs)):
  - Separate input DTOs (`SubmitReviewInput`, `CheckoutInput`, `ProductUpsertRequest`) with DataAnnotations validation (`[Required]`, `[EmailAddress]`, `[Range]`, `[StringLength]`) from display ViewModels (`CatalogViewModel`, `ProductDetailViewModel`, `DashboardViewModel`, `SellerFeedbackViewModel`).
- **Controllers & Action Routing**:
  - Standard MVC convention routing (`{controller=Home}/{action=Index}/{id?}` on `StorefrontApp`, `{controller=Dashboard}/{action=Index}/{id?}` on `AdminSentimentApp`) plus attribute-routed API controller (`[ApiController]`, `[Route("api/store")]` in [StoreApiController.cs](src/StorefrontApp/Controllers/Api/StoreApiController.cs)).
  - CSRF protection via `[ValidateAntiForgeryToken]` on state-changing `POST` actions, `TempData` PRG (Post-Redirect-Get) flash notifications, and JSON endpoints for live client-side polling (`/Home/ReviewStatus/{id}`, `/Home/SearchSuggestions`, `/Home/MarkHelpful/{id}`, `/Reviews/RewriteReply`).
- **Razor Views, Partials & Tag Helpers**:
  - Reusable partial views ([_ProductMedia.cshtml](src/StorefrontApp/Views/Shared/_ProductMedia.cshtml) with SVG fallback [_ProductSvg.cshtml](src/StorefrontApp/Views/Shared/_ProductSvg.cshtml)), layout injection (`@inject StoreDataService`, `@inject AdminDataService`), and `asp-controller` / `asp-action` / `asp-route-*` Tag Helpers.

### 2. Dependency Injection, Typed `HttpClient` & Background Services
- **Typed `HttpClient` Services** registered via `AddHttpClient<T>()` in [AdminSentimentApp/Program.cs](src/AdminSentimentApp/Program.cs):
  - `StorefrontClient`: Authenticated cross-app REST communication (`X-Store-Api-Key` header).
  - `GeminiSentimentService`: Direct integration with Google's `generativelanguage.googleapis.com/v1beta` REST API.
  - `SocialDataFetcherService`: Fetches live external discussions from Hacker News (`hn.algolia.com`) and Reddit (`reddit.com/search.json`).
- **Hosted `BackgroundService` Workers**:
  - `CatalogWarmupService` in `StorefrontApp` populates real products on startup if the catalog is empty.
  - `AutoSyncBackgroundService` in `AdminSentimentApp` polls `StorefrontApp` on a configurable interval (`PollingIntervalSeconds`, default `15s`) and runs `ReviewSyncPipeline` in batches (`batchLimit = 12`) guarded by `SemaphoreSlim`.
- **Thread-Safe Persistence**:
  - `StoreDataService` and `AdminDataService` are registered as Singletons using `SemaphoreSlim(1, 1)` synchronization and atomic `.tmp` write-and-move file persistence.

---

## End-to-End Request & AI Pipeline Flow

```text
[Buyer on TechVibe (:5101)]
   │  1. Browses catalog (₹ INR), places order (UPI/COD/Cards, 6-digit PIN), submits Review
   ▼
[StoreDataService] ──▶ persists Review (AiProcessed = false, VerifiedPurchase auto-matched)
   ▲
   │  2. AutoSyncBackgroundService (every 15s) or Manual "Sync & Analyze Now"
   │     GET /api/store/reviews?onlyPending=true  (Header: X-Store-Api-Key)
   │
[ReviewSyncPipeline in VibeSense AI (:5102)]
   │  3. Sends review to Google Gemini API (generateContent + structured responseSchema)
   ▼
[GeminiSentimentService]
   ├──▶ Extracts: SentimentLabel, SentimentScore (-1..+1), Confidence, Emotion, Urgency,
   │              KeyTopics, AspectSentiments, CustomerFeedback, SellerRootCause, ActionItems
   │
   ├──▶ 4a. POST /api/store/reviews/{id}/feedback ──▶ Appears live on Buyer Product Page & Inbox
   └──▶ 4b. Creates SellerFeedbackItem ticket in Seller Action Center + updates Dashboard charts
```

---

## Google Gemini API Integration

Implemented in [GeminiSentimentService.cs](src/AdminSentimentApp/Services/GeminiSentimentService.cs):
- **Structured JSON Output**: Uses `generationConfig.responseMimeType = "application/json"` with an explicit `responseSchema` so Gemini reliably returns typed JSON matching `GeminiReviewResult` and `ExecutiveReportDto`.
- **Dynamic Model Discovery & Resilience**:
  - `SettingsController` queries `GET /v1beta/models?key=...` so the **Gemini Model** dropdown lists live `generateContent`-capable models available to your API key.
  - Default model is `gemini-3.5-flash-lite` with automatic fallback to `gemini-3-flash-preview` and `gemini-4-hydrogen` if a model returns `404` or `503`/`429`.
- **AI Capabilities**:
  1. **Per-Review Dual Feedback**: Generates both a customer-facing reply (with optional `CARE15` voucher on negative defect/delivery reviews) and seller root-cause actions.
  2. **Executive Seller Digest**: Summarizes strengths, risks, and strategic recommendations across analyzed reviews.
  3. **Ask Gemini Seller Advisor**: Natural-language Q&A grounded in live storefront revenue, inventory, orders, and sentiment records.
  4. **Customer Reply Tone Rewriter**: Rewrites draft replies in `Empathetic`, `Formal`, or `Concise` tone from `/Reviews/Details/{id}`.

---

## Key Features

### Buyer Website — TechVibe (`StorefrontApp`, Port `5101`)
- Completely separated from Admin UI (no admin navigation links).
- **Indian Localization**: `en-IN` Rupee formatting (`₹1,69,999`), `IST (+05:30)` timestamps, 6-digit Indian PIN code delivery checker, Indian State selector, `+91` mobile field, GST notice, and **UPI (GPay / PhonePe / Paytm) / Cash on Delivery (COD) / Cards** checkout.
- Live search autocomplete (`/Home/SearchSuggestions`), multi-faceted filters (Category, INR Price range, Rating, Brand), sorting, Wishlist (`localStorage`), Session-backed Cart, Order Tracking, and live-polling Seller Care responses.

### Admin / Seller Website — VibeSense AI (`AdminSentimentApp`, Port `5102`)
- **Overview Dashboard (`/`)**: 6 live KPIs (Store Revenue in `₹`, Reviews Analyzed, Net Sentiment Index, Avg Rating, Customer Care Replies, Seller Alerts) and 4 **Chart.js** charts (Sentiment Velocity Trend, Sentiment Share Donut, Aspect-Level Stacked Bar, Star Rating Distribution).
- **Analyzed Reviews (`/Reviews`)**: Filter by Sentiment, Urgency, Source Channel, or Keyword; inspect aspect breakdowns; rewrite & re-publish customer replies; export CSV (`/Reviews/ExportCsv`).
- **Social Listening Hub (`/SocialFeed`)**: Fetch live discussions from **Hacker News** and **Reddit** or bulk-import CSV reviews for Gemini analysis.
- **Seller Action Center (`/SellerFeedback`)**: Product Churn Risk Scorecard, team-assigned action tickets (`QA Engineering`, `Logistics & Packaging`, `Software / Firmware`, `Customer Success`, `Merchandising`), Executive Reports, and **Ask Gemini Seller Advisor**.
- **Catalog & Orders Console (`/Catalog`)**: View live storefront products, restock or publish new SKUs, sync catalog data, and update customer order fulfillment status (`Confirmed` → `Packed` → `Shipped` → `Delivered`).
- **Settings (`/Settings`)**: Configure Gemini API key, model, brand voice, polling interval, and run Storefront/Gemini diagnostics.

---

## Getting Started

### Prerequisites
- [.NET 10 SDK](https://dotnet.microsoft.com/download)
- A Google Gemini API key from [Google AI Studio](https://aistudio.google.com/apikey)

### Run Locally
```bash
git clone https://github.com/Ayush12708/TechVibe-VibeSense-AI.git
cd TechVibe-VibeSense-AI

export GEMINI_API_KEY="your-google-gemini-api-key"
chmod +x start-local.sh
./start-local.sh
```
- **Buyer Website (TechVibe):** `http://localhost:5101`
- **Admin Website (VibeSense AI):** `http://localhost:5102`

*(You can also omit `GEMINI_API_KEY` at startup and enter it anytime via `http://localhost:5102/Settings`.)*

### Run with Docker Compose
```bash
GEMINI_API_KEY="your-google-gemini-api-key" docker compose up --build
```
- Buyer Website: `http://localhost:5001`
- Admin Website: `http://localhost:5002`

### Deploy Live on Render (24/7 Free Cloud Hosting via Blueprint)
This repository includes a [render.yaml](render.yaml) Blueprint and production Dockerfiles ([Dockerfile.storefront](Dockerfile.storefront), [Dockerfile.admin](Dockerfile.admin)) that deploy **both** websites (`techvibe-storefront` and `vibesense-admin`) together and wire them automatically:

1. Click **[Deploy to Render](https://render.com/deploy?repo=https://github.com/Ayush12708/TechVibe-VibeSense-AI)** (or go to Render Dashboard → **New +** → **Blueprint** → connect `Ayush12708/TechVibe-VibeSense-AI`).
2. Enter your **`GEMINI_API_KEY`** when prompted.
3. Click **Apply** — Render builds both .NET 10 Docker containers and gives you permanent `https://*.onrender.com` URLs for both the Buyer website and Admin website.

### Deploy Temporary Local Public URLs (Cloudflare Quick Tunnel)
```bash
./deploy-live-24h.sh
# Stop tunnels & servers:
./stop-live-24h.sh
```
