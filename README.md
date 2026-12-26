# Flash Sale Explorer

Bilingual (English / French) web platform for collecting, validating, reviewing, and publishing limited-time retailer flash sales — initially focused on Quebec (Montreal & Laval) and Canada.

See [docs/FlashSale.txt](docs/FlashSale.txt) for **Project Specification v1.1**.

## Architecture (Phase 1A-1B)

Lean modular monolith:

- `src/FlashSaleExplorer.Domain` — Pure entities, enums, 10 retail category keys, `LifecycleCalculator` (UTC boundary rules), `PublicationValidator`, `IanaTimeZoneHelper`, URL/slug helpers, `IngestionRecord` + `FlashSaleSource` provenance, `ExtractionResult`, and `ProcessingJob`.
- `src/FlashSaleExplorer.Infrastructure` — EF Core 10 + SQLite, ISO-8601 UTC converters, filtered unique indexes, global soft-delete filters, immutable `AuditLog`/`VerificationHistory`, ASP.NET Core Identity + `AdminBootstrapService`, filesystem raw storage and deterministic file extraction.
- `src/FlashSaleExplorer.Api` — ASP.NET Core 10 Web API, RFC 9457 `ProblemDetails`, OpenAPI (`/openapi/v1.json` in Development), cookie/CSRF auth, CLI `bootstrap-admin`, Retailer/FlashSale/Public Discovery/Dashboard/Audit endpoints, and authorized file-import/review endpoints.
- `src/frontend` — React + TypeScript + Vite (`en`/`fr` i18n, mobile-first UI, public portal + admin portal).
- `tests/` — xUnit unit tests (`Domain.Tests`), `WebApplicationFactory` integration tests (`Integration.Tests`), and Vitest + React Testing Library tests (`src/frontend/src/**/*.test.tsx`).

## Prerequisites

- **.NET 10 SDK (LTS)**
- **Node.js 26 (Active LTS)** and npm
- **Git**

Local tool manifest (`dotnet-tools.json`) pins `dotnet-ef` (`10.0.*`).

## First-Time Setup

```powershell
# 1. Restore .NET packages & local tools
dotnet restore
dotnet tool restore

# 2. Apply EF Core migrations (creates ./data/flashsaleexplorer.db, Git-ignored)
dotnet ef database update --project src/FlashSaleExplorer.Infrastructure --startup-project src/FlashSaleExplorer.Api

# 3. Bootstrap the first administrator account (interactive masked prompt; never pass --password)
dotnet run --project src/FlashSaleExplorer.Api -- bootstrap-admin --email admin@example.ca

# 4. Install frontend dependencies
cd src/frontend
npm install
```

> **Dev HTTPS note:** If your browser warns about the local ASP.NET Core dev certificate (required for `Secure` cookies via the Vite proxy), run:
> `dotnet dev-certs https --trust`

## Running Locally

Start both processes in separate terminals:

```powershell
# Terminal 1 — Backend API (https://localhost:7142, OpenAPI at /openapi/v1.json)
dotnet run --project src/FlashSaleExplorer.Api --launch-profile https

# Terminal 2 — Frontend Dev Server (http://localhost:5173, proxies /api & /health)
cd src/frontend
npm run dev
```

## Running Tests & Builds

```powershell
# Backend build & tests
dotnet build --no-restore
dotnet test --no-build

# Frontend type-check, build, lint & tests
cd src/frontend
npm run build
npm run lint
npm test
```

## Storage & Git Hygiene

- Local SQLite database (`*.db*`) and `./data/raw-ingestion/` (reserved for Phase 1B filesystem raw storage) are **Git-ignored**.
- Never commit secrets, passwords, or `.env` files.
- Phase 1A provides manual-entry provenance and the public/admin foundation. Phase 1B adds `.txt`, `.html`, `.csv`, and `.json` import, 5 MB/ MIME validation, SHA-256 filesystem raw storage, deterministic English/French extraction, classification, deduplication flags, and the admin review queue. Manual URL ingestion with SSRF defenses arrives in **Phase 1C**.
