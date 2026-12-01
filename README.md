# TechVibe & VibeSense AI — Separate Buyer Storefront & Admin Sentiment Analyzer (ASP.NET Core 10 MVC)

Two completely separate **ASP.NET Core 10 MVC** websites with Indian localization (INR `₹` with Indian lakh/crore grouping, IST timestamps, 6-digit PIN codes, Indian States, UPI / COD / Cards):

1. **Buyer Website — `StorefrontApp` (`TechVibe`, port `5101`)**
   - Clean, standalone buyer-facing website with **no admin links**.
   - Real product catalog with INR (`₹`) pricing, GST notice, Pan-India PIN code delivery check, UPI / COD / Card checkout, order tracking, and real customer review submission with Seller Care replies.

2. **Seller / Admin Website — `AdminSentimentApp` (`VibeSense AI`, port `5102`)**
   - Standalone seller & admin sentiment intelligence website that fetches real reviews, orders, and product stats from the Buyer Website REST API (`/api/store/*`).
   - Analyzes reviews with the **Google Gemini API** (`gemini-3.5-flash-lite` + automatic model fallback), sends personalized responses back to the Buyer Website, and generates seller root causes, action tickets, executive reports, and **Ask Gemini Seller Advisor** Q&A.
   - Includes **Social Listening Hub** (Reddit & Hacker News live fetch + CSV import), **Catalog & Orders Console**, **Customer Outbox**, and **Settings**.

## Quick Start

```bash
export GEMINI_API_KEY="your-google-gemini-api-key"
chmod +x start-local.sh
./start-local.sh
```

- **Buyer Website**: `http://localhost:5101`
- **Seller / Admin Website**: `http://localhost:5102`
