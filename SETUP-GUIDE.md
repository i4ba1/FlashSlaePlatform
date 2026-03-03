# Flash Sale Platform — Setup & Run Guide

## Prerequisites

| Tool | Version | Status |
|------|---------|--------|
| .NET 10 SDK | 10.x | Installed |
| Node.js | v20.18.0 | Installed |
| Azurite | 3.35.0 | Installed |
| Azure Functions Core Tools | 4.7.0 | Installed |
| JetBrains Rider | Latest | Installed |
| SQL Server LocalDB | Any | Installed (via EF migration) |

---

## Step 1: Start Azurite (Local Azure Storage Emulator)

Azurite emulates Azure Blob, Queue, and Table storage locally. Our app uses **Queue Storage** for async order processing.

### Option A: Run from Terminal

```bash
# Start all services (blob, queue, table)
azurite --silent --location ./azurite-data --debug ./azurite-debug.log

# Or start only the queue service (minimal)
azurite-queue --silent
```

### Option B: Run from Rider (Before Launch Task)

1. Go to **Run** > **Edit Configurations**
2. Select your Azure Functions run configuration
3. Under **Before Launch**, click **+** > **Run External Tool**
4. Configure:
   - **Name**: `Start Azurite`
   - **Program**: `azurite`
   - **Arguments**: `--silent --location ./azurite-data`
   - **Working directory**: `$ProjectFileDir$`

### Default Ports

| Service | Port |
|---------|------|
| Blob | 10000 |
| Queue | 10001 |
| Table | 10002 |

The connection string `UseDevelopmentStorage=true` in `local.settings.json` automatically connects to these ports.

---

## Step 2: Verify Database

The database was already created via EF Core migration. To verify or re-create:

```bash
# Check migration status
dotnet ef migrations list -p src/FlashSale.Infrastructure -s src/FlashSale.Api

# Apply migrations (if needed)
dotnet ef database update -p src/FlashSale.Infrastructure -s src/FlashSale.Api
```

**Connection string** (in `src/FlashSale.Api/local.settings.json`):
```
Server=(localdb)\MSSQLLocalDB;Database=FlashSaleDb;Trusted_Connection=true;TrustServerCertificate=true
```

---

## Step 3: Run the Function App

### Option A: Terminal (func start)

```bash
cd src/FlashSale.Api
dotnet build
func start
```

You should see output like:
```
Azure Functions Core Tools
...
Functions:
    CreateEvent: [POST] http://localhost:7071/api/events
    GetEvents: [GET] http://localhost:7071/api/events
    GetEventById: [GET] http://localhost:7071/api/events/{id}
    UpdateEvent: [PUT] http://localhost:7071/api/events/{id}
    DeleteEvent: [DELETE] http://localhost:7071/api/events/{id}
    ReserveTicket: [POST] http://localhost:7071/api/tickets/reserve
    GetOrder: [GET] http://localhost:7071/api/orders/{id}
    ProcessOrder: queueTrigger
```

### Option B: JetBrains Rider (Recommended)

#### Install Azure Plugin
1. **Settings** (`Ctrl+Alt+S`) > **Plugins** > **Marketplace**
2. Search **"Azure Toolkit for Rider"**
3. Install and restart Rider

#### Create Run Configuration
1. **Run** > **Edit Configurations** > **+** > **Azure Functions Host**
2. Configure:
   - **Project**: `FlashSale.Api`
   - **Working directory**: point to `src/FlashSale.Api`
   - **Function host path**: auto-detected (or browse to `func` executable)
3. Click **Apply** > **OK**
4. Press **Run** (Shift+F10) or **Debug** (Shift+F9)

#### Debugging in Rider
- Set breakpoints in any Function file (e.g., `TicketFunctions.cs`)
- Use **Debug** mode — Rider attaches the debugger to the Azure Functions host
- Full support for step-through, watches, and locals inspection

---

## Step 4: Test the API

### Create an Event with Ticket Types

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

### List All Events

```bash
curl http://localhost:7071/api/events
```

### Reserve a Ticket (Flash Sale Endpoint)

```bash
curl -X POST http://localhost:7071/api/tickets/reserve \
  -H "Content-Type: application/json" \
  -d '{
    "ticketTypeId": "<TICKET_TYPE_ID_FROM_CREATE_RESPONSE>",
    "customerEmail": "user@example.com",
    "quantity": 2
  }'
```

### Check Order Status

```bash
curl http://localhost:7071/api/orders/<ORDER_ID>
```

The order will transition: `Pending` → `Processing` → `Confirmed` (or `Failed`) via the queue processor.

---

## Architecture Overview

```
┌─────────────────────────────────────────────────────┐
│                  FlashSale.Api                       │
│  (Azure Functions v4 - HTTP & Queue Triggers)        │
│                                                      │
│  POST /api/events          → EventFunctions          │
│  POST /api/tickets/reserve → TicketFunctions         │
│  GET  /api/orders/{id}     → OrderFunctions          │
│  Queue: order-processing   → OrderProcessorFunction  │
└──────────────┬──────────────────────┬────────────────┘
               │                      │
       ┌───────▼───────┐    ┌────────▼────────┐
       │ FlashSale.    │    │  Azure Storage  │
       │ Infrastructure│    │  Queue          │
       │               │    │  (Azurite local)│
       │ EF Core +     │    └─────────────────┘
       │ SQL Server    │
       └───────┬───────┘
               │
       ┌───────▼───────┐
       │ FlashSale.    │
       │ Core          │
       │               │
       │ Entities,     │
       │ Interfaces,   │
       │ DTOs          │
       └───────────────┘
```

## Concurrency Flow (Ticket Reservation)

```
Client POST /api/tickets/reserve
  │
  ├─ Read TicketType (includes RowVersion)
  ├─ Validate: sale window active? enough quantity?
  ├─ Decrement AvailableQuantity
  ├─ Create Order (Pending)
  ├─ SaveChanges ──► SQL checks RowVersion
  │    │
  │    ├─ SUCCESS → Send to Queue → Return 201
  │    │
  │    └─ DbUpdateConcurrencyException
  │         └─ RETRY (up to 3 times with fresh data)
  │              └─ All retries fail → Return 409 Conflict
  │
Queue Trigger: OrderProcessorFunction
  ├─ Simulate payment (90% success)
  ├─ Success → Order.Status = Confirmed
  └─ Failure → Order.Status = Failed + restore AvailableQuantity
```

---

## Troubleshooting

| Issue | Solution |
|-------|----------|
| `ConnectionString not initialized` | Ensure `local.settings.json` exists in `src/FlashSale.Api/` with `SqlConnectionString` |
| `Azurite connection refused` | Start Azurite before running the function app |
| `func: command not found` | Run `npm install -g azure-functions-core-tools@4` |
| `Port 7071 already in use` | Kill existing process or use `func start --port 7072` |
| Queue messages not processing | Verify Azurite is running with queue service on port 10001 |
