# Bakery API

An ASP.NET Core (.NET 10) Web API for a small bakery: product catalog, promotional pricing, orders, and cash payments. It integrates with two outside systems:

- a **change-making microservice** ([Coin.Solution](https://github.com/skipmarcel/Coin.Solution)), called over REST
- a **PIM and DAM**, synced into the catalog. A mock that works like Akeneo's REST API is included.

**Live demo:** [bakery-api.wittyhill-30e79673.eastus2.azurecontainerapps.io](https://bakery-api.wittyhill-30e79673.eastus2.azurecontainerapps.io): a small storefront where you can build a cart, see deals applied, place an order and pay cash. The interactive API docs are at [`/scalar`](https://bakery-api.wittyhill-30e79673.eastus2.azurecontainerapps.io/scalar). The demo scales to zero when idle, so the first request can take up to a minute while the containers and database wake up.

> **Background:** This began in 2023 as a test-driven C# console exercise at Epicodus. In 2026 I rebuilt it as a portfolio project to show API design, system integration and clean architecture in .NET. The original tests still pass against the new pricing engine, and the full history is in the commit log.

## What to look at

| If you're interested in… | Look at |
|---|---|
| **PIM/DAM integration**: OAuth, pagination, locale and currency mapping, bad data | [`Pim/ProductSyncService.cs`](src/Bakery.Infrastructure/Pim/ProductSyncService.cs), [`PimProductMapper.cs`](src/Bakery.Infrastructure/Pim/PimProductMapper.cs), [`PimAuthHandler.cs`](src/Bakery.Infrastructure/Pim/PimAuthHandler.cs) |
| **Calling another service reliably**: typed HttpClient, retries, timeouts, circuit breaker | [`Coin/CoinApiClient.cs`](src/Bakery.Infrastructure/Coin/CoinApiClient.cs) |
| **SOLID / Strategy pattern** | [`Pricing/`](src/Bakery.Core/Pricing): new promotions are new classes; the engine never changes |
| **Entity Framework Core**: Fluent configuration, relationships, migrations | [`Data/`](src/Bakery.Infrastructure/Data) |
| **Defensive programming**: guard clauses, validated config, consistent HTTP errors | [`Guard.cs`](src/Bakery.Core/Guard.cs), [`DomainExceptionHandler.cs`](src/Bakery.Api/ErrorHandling/DomainExceptionHandler.cs) |
| **Tests** | [`tests/Bakery.Tests`](tests/Bakery.Tests): 49 MSTest tests, including sync tests against SQLite and API tests that boot the real app with `WebApplicationFactory` |
| **API security** | [`ApiKeyAuthenticationHandler.cs`](src/Bakery.Api/Security/ApiKeyAuthenticationHandler.cs): constant-time key check, fails closed |
| **Storefront**: a thin browser client over the API, no framework | [`wwwroot/index.html`](src/Bakery.Api/wwwroot/index.html): every price, discount and change amount comes from the server |
| **Docker, CI/CD and Azure** | [`Dockerfile`](src/Bakery.Api/Dockerfile), [`compose.yaml`](compose.yaml), [`ci.yml`](.github/workflows/ci.yml), [`infra/main.bicep`](infra/main.bicep) |

## Architecture

```mermaid
flowchart LR
    client([Storefront page / Scalar UI / API client])

    subgraph bakery [Bakery API]
        api[Bakery.Api<br/>controllers, DTOs, error handling]
        core[Bakery.Core<br/>products, pricing, orders]
        infra[Bakery.Infrastructure<br/>EF Core, HTTP clients, sync]
    end

    db[(SQL Server / Azure SQL<br/>SQLite for local dev)]
    coin[Coin API<br/>change-making service]
    pim[PIM<br/>Akeneo-style REST]
    dam[DAM<br/>image assets]

    client --> api
    api --> core
    api --> infra
    infra --> core
    infra --> db
    infra -- "POST /api/change" --> coin
    infra -- "OAuth token + paged products" --> pim
    infra -- "API key + asset lookup" --> dam
```

The layers depend inward. **Core** holds the business rules and doesn't reference EF Core, HTTP, or ASP.NET Core. It defines interfaces (`IProductCatalog`, `IChangeService`), and **Infrastructure** implements them. That keeps the pricing and order rules testable without a database or network.

```
src/
  Bakery.Api/             Controllers, request/response contracts, exception → HTTP mapping
  Bakery.Core/            Domain: Product, Order, PricingEngine, CheckoutService
  Bakery.Infrastructure/  EF Core DbContext + migrations, Coin client, PIM/DAM clients and sync
tests/
  Bakery.Tests/           MSTest unit and integration tests
tools/
  MockPim/                Local PIM + DAM stand-in for development and demos
infra/                    Azure infrastructure as code (Bicep)
```

## Getting started

**Requirements:** [.NET 10 SDK](https://dotnet.microsoft.com/download). Nothing else: the database is a local SQLite file, created on first run.

```bash
git clone https://github.com/skipmarcel/Bakery.Solution.git
cd Bakery.Solution
dotnet run --project src/Bakery.Api          # http://localhost:5158
```

Open **http://localhost:5158** for the storefront (paying needs the Coin service running; see below), **http://localhost:5158/scalar** for interactive API docs, or use [`Bakery.Api.http`](src/Bakery.Api/Bakery.Api.http) in Visual Studio, Rider, or VS Code (REST Client extension).

To try the integrations, start the other services in separate terminals:

```bash
dotnet run --project tools/MockPim           # PIM + DAM on http://localhost:5185
# and, from a clone of Coin.Solution:
dotnet run --project src/Coin.Api            # change service on http://localhost:5253
```

Run the tests with `dotnet test`.

### With Docker

Runs SQL Server, Bakery, Coin and the mock PIM together. It expects [Coin.Solution](https://github.com/skipmarcel/Coin.Solution) to be cloned next to this repository.

```bash
cp .env.example .env          # set a strong MSSQL_SA_PASSWORD
docker compose up --build     # Bakery on http://localhost:5158
```

## Deployment

The live demo runs on **Azure Container Apps**, with an **Azure SQL Database** on the free offer. The infrastructure is defined in [`infra/main.bicep`](infra/main.bicep), and [`infra/README.md`](infra/README.md) has the setup steps.

```mermaid
flowchart LR
    gh[GitHub Actions<br/>build + test] -- images --> ghcr[(GitHub Container<br/>Registry)]
    subgraph azure [Azure Container Apps environment]
        bakery[bakery-api<br/>public HTTPS]
        coin[coin-api<br/>internal]
        pim[mock-pim<br/>internal]
    end
    ghcr --> azure
    bakery --> coin
    bakery --> pim
    bakery --> sql[(Azure SQL<br/>free offer)]
```

- **Pipeline:** every push runs the tests. A merge to `main` builds Docker images, publishes them to GitHub Container Registry, and rolls them out to Azure. GitHub signs in to Azure with OpenID Connect, so no Azure password is stored in GitHub, and only the `main` branch may deploy.
- **Network:** only `bakery-api` is reachable from the internet. `coin-api` and `mock-pim` accept traffic only from inside the environment.
- **Cost:** the apps scale to zero when idle, and the database auto-pauses at its free monthly limit instead of billing.
- **Health checks:** the platform's liveness probe (`/health/live`) never touches the database, so it doesn't keep the serverless database awake. `/health/ready` checks the database on demand.

## API

| Method | Route | Description | Key |
|---|---|---|---|
| `GET` | `/api/products` | List the catalog | |
| `GET` | `/api/products/{sku}` | Get one product | |
| `POST` | `/api/products` | Create a product (`409` if the SKU exists) | 🔑 |
| `PUT` | `/api/products/{sku}` | Update a product | 🔑 |
| `DELETE` | `/api/products/{sku}` | Delete a product | 🔑 |
| `POST` | `/api/orders/quote` | Price a cart without saving it | |
| `POST` | `/api/orders` | Place an order | |
| `GET` | `/api/orders/{id}` | Get an order with its lines | |
| `POST` | `/api/orders/{id}/payments` | Pay cash; returns change from the Coin service | |
| `POST` | `/api/admin/pim-sync?full=true` | Sync products from the PIM (`full=false` for changes only) | 🔑 |
| `GET` | `/api/admin/pim-sync/runs` | Recent sync runs and their issues | 🔑 |

🔑 = requires the admin API key in an `X-Api-Key` header. Browsing, quoting, ordering and paying are open, so anyone can try the live demo; changing the catalog and running syncs are not. Locally the key is `local-admin-key` (see `appsettings.Development.json`).

Errors use the standard [ProblemDetails](https://www.rfc-editor.org/rfc/rfc9457) JSON format:

- `400` for invalid input
- `401` when an admin endpoint is called without a valid API key
- `404` when something isn't found
- `409` for conflicts: duplicate SKU, order already paid, or a sync already running
- `503` when a downstream service is unavailable

Unexpected errors return a generic `500` without internal details.

### Example: promotional pricing

Promotions are set in `appsettings.json` and checked at startup: Buy 2 loaves get 1 free, Buy 3 pastries get 1 free.

```http
POST /api/orders/quote
{ "lines": [ { "sku": "BREAD-LOAF", "quantity": 7 } ] }
```
```json
{ "lines": [ { "sku": "BREAD-LOAF", "quantity": 7, "subtotal": 35.0,
               "discounts": [ { "description": "Buy 2 get 1 free", "amount": 10.0 } ],
               "total": 25.0 } ],
  "subtotal": 35.0, "discountTotal": 10.0, "total": 25.0 }
```

## PIM / DAM product sync

The sync pulls product content from a PIM, resolves image URLs from a DAM, and updates the Bakery catalog.

1. **Authenticate.** `PimAuthHandler` gets an OAuth 2.0 client-credentials token, caches it until shortly before it expires, and refreshes it automatically if the PIM returns `401`.
2. **Fetch.** `PimClient` follows the `_links.next` pagination links and streams products with `IAsyncEnumerable`, so large catalogs are never loaded into memory at once. Incremental runs ask only for products updated since the last *successful* sync, minus a 5-minute overlap for clock differences.
3. **Map.** `PimProductMapper` reads Akeneo-style attribute values: per-locale names (configurable, e.g. `en_US` or `es_MX`), per-channel descriptions, and prices in several currencies.
4. **Upsert by SKU.** The sync works in batches of 50, with one database query per batch. Products are created, updated, or left unchanged. The sync is idempotent: re-running it is always safe.
5. **Report.** Each run is saved as a `SyncRun` with counts and per-product issues.

The mock PIM includes the kinds of bad data a real catalog has, and the sync handles each one without stopping:

| Case | Behavior |
|---|---|
| New product with no price, or no price in the store's currency | Not imported; reported as an issue |
| Existing product with no price in the PIM | Keeps its current price (pricing often belongs to an ERP, not the PIM) |
| Product disabled in the PIM | Deactivated, not deleted, so order history stays intact; checkout rejects it |
| Image code missing from the DAM | Imported without an image; reported as a warning |
| PIM unavailable mid-sync | Run marked `Failed`; batches already saved are kept, and the next sync catches up |

A background worker can run the incremental sync on a schedule (`Pim:SyncIntervalMinutes`; `0` = off).

## Design notes

- **Money** is `decimal` everywhere, with `decimal(10,2)` columns. Order lines store a snapshot of price and discount at checkout, so later price changes never alter past orders.
- **Configuration is validated at startup** with the Options pattern. A bad promotion or a missing PIM secret stops the app with a clear message instead of failing on the first request.
- **Secrets:** `appsettings.json` holds no secrets. The development values in `appsettings.Development.json` are only for the local mock PIM. In Azure, the database connection string is a Container Apps secret, supplied at deploy time and never committed.
- **Admin API key:** checked by a custom ASP.NET Core authentication handler and applied per endpoint with `[Authorize]`. Keys are compared in constant time, and if no key is configured the protected endpoints reject everyone (fail closed). In Azure the key is a Container Apps secret.
- **Controllers vs. minimal APIs:** this project uses MVC controllers; the Coin service uses minimal APIs, so both styles are shown.

## Limitations and roadmap

- [x] SQL Server in Docker and Azure, with per-provider migration projects (SQLite stays the zero-setup local default).
- [x] Docker Compose for all services, CI/CD with GitHub Actions, deployment to Azure Container Apps.
- [ ] Passwordless database access with a managed identity, and secrets in Azure Key Vault.
- [x] Admin API key on catalog changes and PIM sync.
- [ ] User accounts and roles (e.g. Microsoft Entra ID) in place of a single shared admin key.
- [ ] Promotions stored in the database instead of configuration, so they can be edited without a deploy.

## Tech

C# 14 · .NET 10 · ASP.NET Core (MVC controllers) · Entity Framework Core 10 · SQL Server / Azure SQL · SQLite · Microsoft.Extensions.Http.Resilience (Polly) · OpenAPI + Scalar · MSTest 4 · Docker · GitHub Actions · Azure Container Apps · Bicep

## Author

Tyler Adams · [github.com/skipmarcel](https://github.com/skipmarcel)

Copyright (c) 2023–2026 Tyler Adams
