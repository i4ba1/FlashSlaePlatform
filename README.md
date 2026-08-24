# Flash Sale Platform

A serverless, high-concurrency flash sale ticketing backend built with **.NET 10** and **Azure Functions v4 (isolated worker)**. Designed to handle high-demand ticket sales safely using **optimistic concurrency control**, **asynchronous order processing via Azure Queue Storage**, and a clean, layered architecture.

## Table of Contents

- [Overview](#overview)
- [Key Features](#key-features)
- [Architecture](#architecture)
- [Tech Stack](#tech-stack)
- [Domain Model](#domain-model)
- [API Reference](#api-reference)
- [Concurrency & Order Lifecycle](#concurrency--order-lifecycle)
- [Seed Data](#seed-data)
- [Getting Started](#getting-started)
  - [Prerequisites](#prerequisites)
  - [1. Start Azurite (Storage Emulator)](#1-start-azurite-storage-emulator)
  - [2. Apply Database Migrations](#2-apply-database-migrations)
  - [3. Run the Function App](#3-run-the-function-app)
- [Usage Examples](#usage-examples)
- [Testing with Postman](#testing-with-postman)
- [Configuration](#configuration)
- [Deployment to Azure](#deployment-to-azure)
- [Troubleshooting](#troubleshooting)
- [Project Structure](#project-structure)
- [Roadmap](#roadmap)
- [License](#license)

## Overview

Flash Sale Platform is a backend API for selling event tickets under extreme demand (e.g., concert ticket drops, limited-time flash sales). It exposes REST endpoints to manage events and ticket types, reserve tickets, and track orders — while a background queue processor handles payment simulation and finalizes orders.

The core challenge it solves: **preventing overselling when thousands of users try to buy the last few tickets at the same time**. This is achieved with SQL Server `rowversion` optimistic concurrency tokens and an automatic retry strategy, combined with queue-based decoupling of the payment step.

## Key Features

- **Event management** — full CRUD for events with nested ticket types (General Admission, VIP, etc.)
- **Ticket reservation** — atomic inventory decrement with sale-window validation and availability checks
- **Optimistic concurrency control** — `rowversion` token on ticket inventory + up to 3 automatic retries; returns `409 Conflict` under extreme contention instead of overselling
- **Asynchronous order processing** — orders are queued to Azure Queue Storage and processed by a queue-triggered function (simulated payment with a 90% success rate)
- **Automatic inventory restoration** — failed payments return tickets back to the available pool
- **Order tracking** — poll order status through its lifecycle: `Pending → Processing → Confirmed/Failed`
- **OpenAPI/Swagger support** — annotated functions generate API documentation
- **Clean Architecture** — clear separation between domain, infrastructure, and API layers
- **Postman collection included** — ready-to-run API tests with automatic variable chaining

## Architecture

```
┌─────────────────────────────────────────────────────────────┐
│                      FlashSale.Api                          │
│         (Azure Functions v4 — Isolated Worker)              │
│                                                             │
│  GET/POST/PUT/DELETE /api/events       → EventFunctions     │
│  POST                /api/tickets/reserve → TicketFunctions │
│  GET                 /api/orders/{id}  → OrderFunctions     │
│  Queue Trigger: order-processing       → OrderProcessor     │
└──────────────────┬──────────────────────────┬───────────────┘
                   │                          │
         ┌─────────▼──────────┐     ┌─────────▼─────────┐
         │ FlashSale.         │     │ Azure Queue       │
         │ Infrastructure     │     │ Storage           │
         │                    │     │ (Azurite locally) │
         │ EF Core 10         │     │ order-processing  │
         │ Repositories + UoW │     └───────────────────┘
         │ SQL Server         │
         └─────────┬──────────┘
                   │
         ┌─────────▼──────────┐
         │ FlashSale.Core     │
         │                    │
         │ Entities, Enums,   │
         │ DTOs, Interfaces   │
         └────────────────────┘
```

**Dependency flow:** `Api → Infrastructure → Core`. The Core layer has no dependencies on outer layers (classic Clean Architecture / Onion style).

| Layer | Project | Responsibility |
|---|---|---|
| Domain | `FlashSale.Core` | Entities (`Event`, `TicketType`, `Order`), enums, DTOs, repository/service interfaces |
| Infrastructure | `FlashSale.Infrastructure` | EF Core `DbContext`, entity configurations, migrations, repositories, Unit of Work, Azure Queue service |
| API | `FlashSale.Api` | Azure Functions (HTTP + Queue triggers), DI composition root, OpenAPI metadata |

**Patterns used:** Repository, Unit of Work, Dependency Injection, DTO mapping, Optimistic Concurrency.

## Tech Stack

| Technology | Version | Purpose |
|---|---|---|
| .NET | 10.0 | Runtime / language platform |
| Azure Functions | v4 (`dotnet-isolated`) | Serverless compute (HTTP + Queue triggers) |
| EF Core | 10.0.3 | ORM + migrations |
| SQL Server LocalDB | any | Local development database |
| Azure Queue Storage / Azurite | 12.25.0 / 3.35.0 | Async order processing queue / local emulator |
| Azure Functions OpenAPI ext. | 1.5.1 | Swagger/OpenAPI document generation |
| Azure Functions Core Tools | 4.x | Local function host (`func start`) |

## Domain Model

```
Event (1) ─────< TicketType (1) ─────< Order
```

**Event** — a sellable event (concert, conference, festival).

| Field | Type | Notes |
|---|---|---|
| Id | Guid | PK, `NEWSEQUENTIALID()` |
| Name | string (200) | required |
| Description | string (2000) | |
| Venue | string (500) | required |
| EventDate | DateTime | |
| Status | enum (string) | `Draft`, `Published`, `Cancelled`, `Completed` |
| CreatedAt / UpdatedAt | DateTime | |
| TicketTypes | collection | cascade delete |

**TicketType** — a ticket category with its own price, stock, and sale window.

| Field | Type | Notes |
|---|---|---|
| Id | Guid | PK, `NEWSEQUENTIALID()` |
| EventId | Guid | FK → Event (cascade) |
| Name | string (100) | e.g. "General Admission", "VIP" |
| Price | decimal(18,2) | |
| TotalQuantity | int | initial stock |
| AvailableQuantity | int | decremented on reservation |
| SaleStartsAt / SaleEndsAt | DateTime | sale window (UTC) |
| RowVersion | byte[] | **optimistic concurrency token** |

**Order** — a reservation/purchase record.

| Field | Type | Notes |
|---|---|---|
| Id | Guid | PK, `NEWSEQUENTIALID()` |
| TicketTypeId | Guid | FK → TicketType (restrict delete) |
| CustomerEmail | string (256) | indexed |
| Quantity | int | |
| TotalPrice | decimal(18,2) | computed: price × quantity |
| Status | enum (string) | `Pending`, `Processing`, `Confirmed`, `Failed`, `Cancelled` |
| CreatedAt / ProcessedAt | DateTime | |

## API Reference

Base URL (local): `http://localhost:7071/api`

| Method | Endpoint | Description | Success |
|---|---|---|---|
| GET | `/events` | List all events (with ticket types) | 200 |
| GET | `/events/{id}` | Get a single event | 200 |
| POST | `/events` | Create an event with ticket types | 201 |
| PUT | `/events/{id}` | Update event details/status | 200 |
| DELETE | `/events/{id}` | Delete an event (cascades ticket types) | 204 |
| POST | `/tickets/reserve` | Reserve tickets (flash sale endpoint) | 201 |
| GET | `/orders/{id}` | Get order status/details | 200 |

Background function (not HTTP-callable):

| Trigger | Name | Purpose |
|---|---|---|
| Queue `order-processing` | `ProcessOrder` | Simulates payment, confirms/fails order, restores stock on failure |

All endpoints are `AuthorizationLevel.Anonymous` for local development.

## Concurrency & Order Lifecycle

### Ticket reservation (the hot path)

```
Client POST /api/tickets/reserve
  │
  ├─ Read TicketType (includes RowVersion)
  ├─ Validate: request valid? sale window active? enough quantity?
  ├─ Decrement AvailableQuantity
  ├─ Create Order (status: Pending)
  ├─ SaveChanges ──► SQL Server checks RowVersion
  │    │
  │    ├─ SUCCESS → enqueue order-processing message → 201 Created
  │    │
  │    └─ DbUpdateConcurrencyException
  │         └─ RETRY with fresh data (up to 3 attempts)
  │              └─ All attempts failed → 409 Conflict "High demand. Please try again."
```

Two users racing for the last ticket cannot both succeed: one update wins the `rowversion` check, the other gets a concurrency exception, retries with fresh data, and then sees the stock is gone (`400 Not enough tickets available`) instead of overselling.

### Order lifecycle

```
Pending ──► Processing ──► Confirmed   (payment success, ~90%)
                  │
                  └───────► Failed      (payment failure → stock restored)
```

1. `POST /tickets/reserve` creates the order as `Pending` and enqueues a message.
2. The `ProcessOrder` queue function picks it up and marks it `Processing`.
3. Payment is simulated (90% success rate — see `OrderProcessorFunction.SimulatePayment`).
4. On success the order becomes `Confirmed`; on failure it becomes `Failed` **and** the reserved quantity is added back to `AvailableQuantity`.

## Seed Data

On first startup the app applies migrations and, if the `Events` table is empty, inserts default data **once** (idempotent — re-runs are skipped):

| Event | Ticket Type | TicketTypeId | Price | Stock |
|---|---|---|---|---|
| Summer Music Festival 2026 | General Admission | `22222222-2222-2222-2222-222222222222` | 49.99 | 500 |
| Summer Music Festival 2026 | VIP Pass | `33333333-3333-3333-3333-333333333333` | 149.99 | 100 |
| Tech Conference 2026 | Standard Pass | `55555555-5555-5555-5555-555555555555` | 99.99 | 250 |

Seed ticket types use a sale window of `now - 1 day → now + 1 year`, so they are reservable immediately. Full request/response documentation is in [API-DOCUMENTATION.md](API-DOCUMENTATION.md).

## Getting Started

> A more detailed walkthrough (including JetBrains Rider setup) is available in [SETUP-GUIDE.md](SETUP-GUIDE.md).

### Prerequisites

| Tool | Version |
|---|---|
| [.NET 10 SDK](https://dotnet.microsoft.com/download) | 10.x |
| [Azure Functions Core Tools](https://learn.microsoft.com/azure/azure-functions/functions-run-local) | 4.x |
| [Azurite](https://learn.microsoft.com/azure/storage/common/storage-use-azurite) | 3.x |
| SQL Server LocalDB | any (ships with Visual Studio) |

Install the tools via npm if needed:

```bash
npm install -g azure-functions-core-tools@4 --unsafe-perms true
npm install -g azurite
```

### 1. Start Azurite (Storage Emulator)

Azurite emulates Azure Queue Storage locally (the app uses the `order-processing` queue).

```bash
# All services (blob 10000, queue 10001, table 10002)
azurite --silent --location ./azurite-data

# Or just the queue service
azurite-queue --silent
```

The connection string `UseDevelopmentStorage=true` (in `local.settings.json`) targets these default ports automatically.

### 2. Apply Database Migrations

```bash
dotnet ef database update -p src/FlashSale.Infrastructure -s src/FlashSale.Api
```

This creates `FlashSaleDb` on `(localdb)\MSSQLLocalDB`. If `dotnet ef` is missing:

```bash
dotnet tool install --global dotnet-ef
```

### 3. Run the Function App

```bash
cd src/FlashSale.Api
dotnet build
func start
```

Expected output:

```
Functions:
    CreateEvent:     [POST]   http://localhost:7071/api/events
    GetEvents:       [GET]    http://localhost:7071/api/events
    GetEventById:    [GET]    http://localhost:7071/api/events/{id}
    UpdateEvent:     [PUT]    http://localhost:7071/api/events/{id}
    DeleteEvent:     [DELETE] http://localhost:7071/api/events/{id}
    ReserveTicket:   [POST]   http://localhost:7071/api/tickets/reserve
    GetOrder:        [GET]    http://localhost:7071/api/orders/{id}
    ProcessOrder:    queueTrigger
```

## Usage Examples

**1. Create an event with ticket types**

```bash
curl -X POST http://localhost:7071/api/events \
  -H "Content-Type: application/json" \
  -d '{
    "name": "Tech Conference 2026",
    "description": "Annual tech conference",
    "venue": "Convention Center",
    "eventDate": "2026-06-15T09:00:00Z",
    "ticketTypes": [
      {
        "name": "General Admission",
        "price": 99.99,
        "totalQuantity": 500,
        "saleStartsAt": "2026-03-01T00:00:00Z",
        "saleEndsAt": "2026-06-14T23:59:59Z"
      },
      {
        "name": "VIP",
        "price": 299.99,
        "totalQuantity": 50,
        "saleStartsAt": "2026-03-01T00:00:00Z",
        "saleEndsAt": "2026-06-14T23:59:59Z"
      }
    ]
  }'
```

**2. List events**

```bash
curl http://localhost:7071/api/events
```

**3. Reserve tickets** — use a `ticketTypeId` from the create/list response. Note the sale window must include the current UTC time.

```bash
curl -X POST http://localhost:7071/api/tickets/reserve \
  -H "Content-Type: application/json" \
  -d '{
    "ticketTypeId": "<TICKET_TYPE_ID>",
    "customerEmail": "user@example.com",
    "quantity": 2
  }'
```

Possible responses: `201 Created` · `400` (sale not active / sold out) · `404` (unknown ticket type) · `409` (high demand — retry).

**4. Poll the order** until the queue processor finalizes it:

```bash
curl http://localhost:7071/api/orders/<ORDER_ID>
```

```json
{
  "id": "3fa85f64-5717-4562-b3fc-2c963f66afa6",
  "ticketTypeId": "...",
  "customerEmail": "user@example.com",
  "quantity": 2,
  "totalPrice": 199.98,
  "status": "Confirmed",
  "createdAt": "2026-08-13T10:00:00Z",
  "processedAt": "2026-08-13T10:00:02Z"
}
```

## Testing with Postman

Import [`FlashSalePlatform.postman_collection.json`](FlashSalePlatform.postman_collection.json). The collection uses variables (`baseUrl`, `eventId`, `ticketTypeId`, `orderId`) and test scripts that automatically capture IDs from the *Create Event* response and chain them into the reservation/order requests — run the requests in order:

1. **Events → Create Event** (captures `eventId` + `ticketTypeId`)
2. **Tickets → Reserve Ticket** (captures `orderId`)
3. **Orders → Get Order** (check status transition)

## Configuration

All local settings live in `src/FlashSale.Api/local.settings.json`:

| Key | Value (local) | Purpose |
|---|---|---|
| `AzureWebJobsStorage` | `UseDevelopmentStorage=true` | Queue Storage connection (Azurite) |
| `SqlConnectionString` | `Server=(localdb)\MSSQLLocalDB;Database=FlashSaleDb;...` | EF Core SQL Server connection |
| `FUNCTIONS_WORKER_RUNTIME` | `dotnet-isolated` | Functions worker model |

Queue behavior is tuned in `src/FlashSale.Api/host.json` (polling interval 2s, batch size 16, max dequeue count 5, visibility timeout 30s).

## Deployment to Azure

The app runs as-is on Azure with three services: **Azure Functions** (Premium plan recommended), **Azure Storage** (host storage + `order-processing` queue), and **Azure SQL Database** (replacing LocalDB). Application Insights is recommended for monitoring.

| Local | Azure service | Notes |
|---|---|---|
| `func start` (Functions host) | Azure Functions (Premium EP1) | Always-warm — no cold starts during flash-sale drops |
| Azurite | Azure Storage Account | Serves both `AzureWebJobsStorage` and the `order-processing` queue |
| `(localdb)\MSSQLLocalDB` | Azure SQL Database | Same `rowversion` optimistic concurrency + retry behavior |
| `host.json` sampling config | Application Insights | Request/dependency/queue telemetry |

**Quick start** (full walkthrough in [AZURE-DEPLOYMENT.md](AZURE-DEPLOYMENT.md)):

1. Create a resource group, Storage Account, SQL Database, and a Premium Function App.
2. Set the Function App's application settings `AzureWebJobsStorage` (storage connection string) and `SqlConnectionString` (Azure SQL connection string).
3. Apply the EF Core migration to Azure SQL via an idempotent script:
   ```bash
   dotnet ef migrations script --idempotent \
     -p src/FlashSale.Infrastructure -s src/FlashSale.Api -o migration.sql
   ```
4. Publish:
   ```bash
   cd src/FlashSale.Api
   func azure functionapp publish <FUNCTION_APP_NAME> --dotnet
   ```

The `order-processing` queue is created automatically by `AzureQueueService` (`CreateIfNotExistsAsync`), so no manual queue provisioning is required.

> **Why Premium over Consumption:** a flash sale can't tolerate Consumption's scale-from-zero cold starts when thousands of buyers hit `/tickets/reserve` simultaneously. Premium keeps at least one instance warm and supports VNet integration. Consumption is fine for low-traffic demos.

## Troubleshooting

| Issue | Solution |
|---|---|
| `ConnectionString not initialized` | Ensure `local.settings.json` exists in `src/FlashSale.Api/` and is copied to output |
| Azurite connection refused | Start Azurite **before** `func start` |
| `func: command not found` | `npm install -g azure-functions-core-tools@4` |
| Port 7071 already in use | Kill the existing host or `func start --port 7072` |
| Queue messages not processed | Verify Azurite's queue service is listening on port 10001 |
| Reservation always fails with "Sale is not currently active" | `SaleStartsAt`/`SaleEndsAt` are compared against **UTC** — adjust the window |
| EF tools not found | `dotnet tool install --global dotnet-ef` |

## Project Structure

```
FlashSalePlatform/
├── FlashSalePlatform.slnx                 # Solution file (XML format)
├── FlashSalePlatform.postman_collection.json
├── SETUP-GUIDE.md                         # Detailed setup & Rider guide
├── AZURE-DEPLOYMENT.md                    # Azure deployment guide (CLI, migrations, CI/CD)
├── API-DOCUMENTATION.md                   # Full API reference with sample request/response JSON
├── ticket_flash_sale_db.txt               # Original DB design reference (SQL draft)
├── LICENSE                                # MIT
└── src/
    ├── FlashSale.Core/                    # Domain layer (no external deps)
    │   ├── Entities/                      # Event, TicketType, Order
    │   ├── Enums/                         # EventStatus, OrderStatus
    │   ├── DTOs/                          # Request/response records
    │   └── Interfaces/                    # IEventRepository, IOrderRepository,
    │                                      # ITicketTypeRepository, IUnitOfWork, IQueueService
    ├── FlashSale.Infrastructure/          # Data & external services
    │   ├── Data/
    │   │   ├── FlashSaleDbContext.cs
    │   │   ├── DesignTimeDbContextFactory.cs
    │   │   └── Configurations/            # Fluent API entity configurations
    │   ├── Migrations/                    # EF Core migrations (InitialCreate)
    │   ├── Repositories/                  # Repository + UnitOfWork implementations
    │   └── Services/                      # AzureQueueService (order-processing queue)
    └── FlashSale.Api/                     # Azure Functions app
        ├── Program.cs                     # DI composition root
        ├── host.json                      # Functions host + queue tuning
        ├── local.settings.json            # Local secrets/config
        └── Functions/
            ├── EventFunctions.cs          # Event CRUD (5 endpoints)
            ├── TicketFunctions.cs         # ReserveTicket (concurrency + retry)
            ├── OrderFunctions.cs          # GetOrder
            └── OrderProcessorFunction.cs  # Queue-triggered payment processor
```

## Roadmap

Ideas for future enhancements:

- [ ] Real payment provider integration (Stripe/Midtrans/Xendit) replacing the simulated payment
- [ ] Authentication & authorization (JWT / Azure AD) — endpoints are currently anonymous
- [ ] Reservation expiry (release stock if payment isn't completed within N minutes)
- [ ] Rate limiting / throttling per client for the reserve endpoint
- [ ] Redis cache for hot ticket-type reads during sale peaks
- [ ] Unit & integration test suite
- [x] Deployment to Azure (see [AZURE-DEPLOYMENT.md](AZURE-DEPLOYMENT.md))
- [ ] CI/CD pipeline (GitHub Actions) — reference workflow included in the deployment guide
- [ ] Application Insights dashboards & alerts

## License

This project is licensed under the [MIT License](LICENSE).

---

**Author:** Muhamad Nizar Iqbal — [github.com/i4ba1](https://github.com/i4ba1/FlashSlaePlatform)
