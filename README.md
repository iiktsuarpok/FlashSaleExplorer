# Flash Sale Explorer

Bilingual (English / French) web platform for collecting, validating, reviewing, and publishing limited-time retailer flash sales — initially focused on Quebec (Montreal & Laval) and Canada.

See [docs/FlashSale.txt](docs/FlashSale.txt) for **Project Specification v1.1**.

## Architecture (Phase 1A-1C)

Lean modular monolith:

- `src/FlashSaleExplorer.Domain` — Pure entities, enums, 10 retail category keys, `LifecycleCalculator` (UTC boundary rules), `PublicationValidator`, `IanaTimeZoneHelper`, URL/slug helpers, `IngestionRecord` + `FlashSaleSource` provenance, `ExtractionResult`, and `ProcessingJob`.
- `src/FlashSaleExplorer.Infrastructure` — EF Core 10 + SQLite, ISO-8601 UTC converters, filtered unique indexes, global soft-delete filters, immutable `AuditLog`/`VerificationHistory`, ASP.NET Core Identity + `AdminBootstrapService`, filesystem raw storage, deterministic file extraction, and SSRF-protected URL retrieval.
- `src/FlashSaleExplorer.Api` — ASP.NET Core 10 Web API, RFC 9457 `ProblemDetails`, OpenAPI (`/openapi/v1.json` in Development), cookie/CSRF auth, CLI `bootstrap-admin`, Retailer/FlashSale/Public Discovery/Dashboard/Audit endpoints, authorized file/URL ingestion and review endpoints, and manual verification.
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

## Storage, Backup & Git Hygiene

- Local SQLite database (`*.db*`) and `./data/raw-ingestion/` are **Git-ignored**. Raw source files have configurable retention metadata (90 days by default); retain the database and raw files together when taking a backup.
- Never commit secrets, passwords, or `.env` files.
- Phase 1A provides manual-entry provenance and the public/admin foundation. Phase 1B adds `.txt`, `.html`, `.csv`, and `.json` import, 5 MB/MIME validation, SHA-256 filesystem raw storage, deterministic English/French extraction, classification, duplicate flags, and the admin review queue. Phase 1C adds on-demand URL submission with SSRF protections, manual verification history, and release documentation.

### Back Up Local Data

Stop the API before copying the raw-ingestion directory. Use SQLite's online backup command for a consistent database copy, then copy the raw files to the same backup location:

```powershell
sqlite3 .\data\flashsaleexplorer.db ".backup '.\backup\flashsaleexplorer.db'"
Copy-Item .\data\raw-ingestion .\backup\raw-ingestion -Recurse
```

Keep the backup directory protected because it contains imported source material. Test recovery by restoring the database and raw files together in a separate local copy, then start the API and confirm `/health` and the admin ingestion history.

### Milestone 1C Release Checks

```powershell
dotnet restore
dotnet tool restore
dotnet ef database update --project .\src\FlashSaleExplorer.Infrastructure --startup-project .\src\FlashSaleExplorer.Api
dotnet run --project .\src\FlashSaleExplorer.Api -- bootstrap-admin --email admin@example.ca
dotnet test .\FlashSaleExplorer.slnx
npm --prefix .\src\frontend run build
npm --prefix .\src\frontend test
```

URL submissions are on-demand and limited to HTTP/HTTPS on standard ports. Private/reserved IPs, unsafe redirects, credential-like query parameters, non-HTML responses, pages larger than 5 MB, and requests that exceed the timeout are rejected. Importing a URL preserves the original content and flags changed content for administrator review. Manual verification outcomes append immutable `VerificationHistory` entries.
