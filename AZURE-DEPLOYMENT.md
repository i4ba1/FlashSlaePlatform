# Flash Sale Platform — Azure Deployment Guide

This guide walks through deploying the Flash Sale Platform to Azure. The app is an Azure Functions v4 (isolated worker, .NET 10) application that needs three Azure resources: a **Function App**, a **Storage Account**, and an **Azure SQL Database**. Application Insights is recommended for monitoring.

## Recommended Architecture

| Azure Service | Tier / SKU | Purpose | What it maps to locally |
|---|---|---|---|
| **Azure Functions** | **Premium (EP1)** | Hosts HTTP triggers + `ProcessOrder` queue trigger | `func start` + `Func host` |
| **Azure Storage Account** | StorageV2, Standard | Functions host storage (`AzureWebJobsStorage`) **and** the `order-processing` queue | Azurite |
| **Azure SQL Database** | S0 / S1 (or vCore General Purpose) | Events, ticket types, orders; `rowversion` concurrency | `(localdb)\MSSQLLocalDB` |
| **Application Insights** | (Log Analytics) | Request/queue telemetry, dependency tracing | `host.json` sampling config |

> **Why Premium over Consumption for a flash sale:** Consumption scales from zero and pays a cold-start penalty on every scale-out — unacceptable when thousands of buyers hit `/tickets/reserve` at once. Premium keeps at least one always-warm instance, supports pre-warmed instances, VNet integration, and higher per-instance resource limits. If you're only demoing at low traffic, Consumption is cheaper and works fine.

---

## 0. Prerequisites

- [Azure CLI](https://learn.microsoft.com/cli/azure/install-azure-cli) (`az`), logged in with `az login`
- [.NET 10 SDK](https://dotnet.microsoft.com/download)
- [Azure Functions Core Tools](https://learn.microsoft.com/azure/azure-functions/functions-run-local) 4.x (`func`)
- [`dotnet-ef`](https://learn.microsoft.com/ef/core/cli/dotnet) for migrations: `dotnet tool install --global dotnet-ef`

Choose your own values for the placeholders below (marked `<...>`). Resource names must be globally unique where noted.

```bash
RESOURCE_GROUP="rg-flashsale-prod"
LOCATION="eastus"
STORAGE_NAME="<globally-unique-storage-name>"   # e.g. flashsalestorage01
SQL_SERVER="<globally-unique-sql-server>"       # e.g. flashsale-sql
SQL_ADMIN="flashsaleadmin"
SQL_PASSWORD="<strong-password>"                # 8+ chars, mixed case + digits
FUNCTION_APP="<globally-unique-function-app>"   # e.g. flashsale-api-prod
PLAN_NAME="plan-flashsale-premium"
```

---

## 1. Create the Resource Group

```bash
az group create --name $RESOURCE_GROUP --location $LOCATION
```

---

## 2. Create the Storage Account

One account covers both the Functions host storage and the queue.

```bash
az storage account create \
  --name $STORAGE_NAME \
  --resource-group $RESOURCE_GROUP \
  --location $LOCATION \
  --sku Standard_LRS \
  --kind StorageV2
```

Capture the connection string — it becomes the `AzureWebJobsStorage` app setting:

```bash
az storage account show-connection-string \
  --name $STORAGE_NAME \
  --resource-group $RESOURCE_GROUP \
  --query connectionString \
  --output tsv
```

> The `order-processing` queue is **created automatically** by `AzureQueueService.SendOrderMessageAsync` (`CreateIfNotExistsAsync`), so there is no manual queue provisioning step.

---

## 3. Create the Azure SQL Database

```bash
az sql server create \
  --name $SQL_SERVER \
  --resource-group $RESOURCE_GROUP \
  --location $LOCATION \
  --admin-user $SQL_ADMIN \
  --admin-password $SQL_PASSWORD

az sql db create \
  --resource-group $RESOURCE_GROUP \
  --server $SQL_SERVER \
  --name FlashSaleDb \
  --service-objective S0
```

Allow the Function App to reach the database. For a quick start, open the firewall to Azure services:

```bash
az sql server firewall-rule create \
  --resource-group $RESOURCE_GROUP \
  --server $SQL_SERVER \
  --name AllowAzureServices \
  --start-ip-address 0.0.0.0 \
  --end-ip-address 0.0.0.0
```

> For production, prefer a **Private Endpoint + VNet integration** on the Function App instead of the broad firewall rule. The Premium plan supports VNet integration; see [Azure SQL private connectivity](https://learn.microsoft.com/azure/azure-sql/database/private-endpoint-overview).

The SQL connection string to use as the `SqlConnectionString` app setting:

```
Server=tcp:$SQL_SERVER.database.windows.net,1433;Initial Catalog=FlashSaleDb;Persist Security Info=False;User ID=$SQL_ADMIN;Password=$SQL_PASSWORD;MultipleActiveResultSets=False;Encrypt=True;TrustServerCertificate=False;Connection Timeout=30;
```

---

## 4. Create the Function App

### Option A — Premium plan (recommended for flash sales)

```bash
az functionapp plan create \
  --name $PLAN_NAME \
  --resource-group $RESOURCE_GROUP \
  --location $LOCATION \
  --sku EP1 \
  --is-linux

az functionapp create \
  --name $FUNCTION_APP \
  --resource-group $RESOURCE_GROUP \
  --storage-account $STORAGE_NAME \
  --plan $PLAN_NAME \
  --runtime dotnet-isolated \
  --functions-version 4 \
  --os-type Linux
```

### Option B — Consumption plan (cheaper, for low-traffic/demo)

```bash
az functionapp create \
  --name $FUNCTION_APP \
  --resource-group $RESOURCE_GROUP \
  --storage-account $STORAGE_NAME \
  --consumption-plan-location $LOCATION \
  --runtime dotnet-isolated \
  --functions-version 4
```

---

## 5. Configure Application Settings

Map the `local.settings.json` values to the Function App's application settings (stored securely in Azure, not committed to source).

```bash
STORAGE_CONN="$(az storage account show-connection-string \
  --name $STORAGE_NAME --resource-group $RESOURCE_GROUP \
  --query connectionString --output tsv)"

SQL_CONN="Server=tcp:$SQL_SERVER.database.windows.net,1433;Initial Catalog=FlashSaleDb;Persist Security Info=False;User ID=$SQL_ADMIN;Password=$SQL_PASSWORD;MultipleActiveResultSets=False;Encrypt=True;TrustServerCertificate=False;Connection Timeout=30;"

az functionapp config appsettings set \
  --name $FUNCTION_APP \
  --resource-group $RESOURCE_GROUP \
  --settings \
    "AzureWebJobsStorage=$STORAGE_CONN" \
    "SqlConnectionString=$SQL_CONN"
```

| Setting | Value | Notes |
|---|---|---|
| `AzureWebJobsStorage` | Storage account connection string | Host storage + queue trigger connection |
| `SqlConnectionString` | Azure SQL connection string | EF Core connection |
| `FUNCTIONS_WORKER_RUNTIME` | `dotnet-isolated` | Set automatically by `az functionapp create` |

---

## 6. Apply Database Migrations

The `DesignTimeDbContextFactory` hardcodes LocalDB for design-time tooling, so the cleanest way to migrate Azure SQL is to **generate an idempotent SQL script locally** and run it against the database. The connection string only matters at execution time, not at script generation.

Generate the script (run from the repo root):

```bash
dotnet ef migrations script \
  --idempotent \
  --project src/FlashSale.Infrastructure \
  --startup-project src/FlashSale.Api \
  --output ./migration.sql
```

Run it against Azure SQL — either via the Azure Portal (Query editor on `FlashSaleDb`) or with `sqlcmd`:

```bash
sqlcmd \
  -S tcp:$SQL_SERVER.database.windows.net,1433 \
  -d FlashSaleDb \
  -U $SQL_ADMIN \
  -P "$SQL_PASSWORD" \
  -C \
  -i ./migration.sql
```

> The `-C` flag trusts the server certificate (handy for one-off script runs from your machine); in automation prefer a proper CA trust or run from a VNet-integrated environment.

---

## 7. Publish the Function App

From the API project directory:

```bash
cd src/FlashSale.Api
dotnet build --configuration Release
func azure functionapp publish $FUNCTION_APP --dotnet
```

> `func azure functionapp publish` performs a zip-deploy and is the simplest path. For repeatable deployments, use CI/CD (next section) instead of publishing from a workstation.

---

## 8. Verify the Deployment

The function app's default URL is `https://$FUNCTION_APP.azurewebsites.net`. List the functions:

```bash
curl "https://$FUNCTION_APP.azurewebsites.net/api/events"
```

Full end-to-end check:

```bash
BASE="https://$FUNCTION_APP.azurewebsites.net"

# 1. Create an event (adjust sale window to include current UTC time)
curl -X POST "$BASE/api/events" \
  -H "Content-Type: application/json" \
  -d '{
    "name": "Cloud Summit 2026",
    "venue": "Online",
    "eventDate": "2026-09-15T09:00:00Z",
    "ticketTypes": [{
      "name": "General Admission",
      "price": 99.99,
      "totalQuantity": 10,
      "saleStartsAt": "2026-01-01T00:00:00Z",
      "saleEndsAt": "2027-01-01T00:00:00Z"
    }]
  }'

# 2. Reserve a ticket (grab ticketTypeId from the create response)
curl -X POST "$BASE/api/tickets/reserve" \
  -H "Content-Type: application/json" \
  -d '{"ticketTypeId":"<TICKET_TYPE_ID>","customerEmail":"buyer@example.com","quantity":1}'

# 3. Poll order status (grab orderId from the reserve response)
curl "$BASE/api/orders/<ORDER_ID>"
```

Expected: reservation returns `201`, then the order transitions `Pending → Processing → Confirmed` (or `Failed`) as the queue function processes it. Confirm the queue is working by watching Application Insights / function logs.

---

## 9. Enable Application Insights (Recommended)

`host.json` already configures sampling, so you only need to create and link the resource.

```bash
APP_INSIGHTS="<app-insights-name>"   # e.g. flashsale-ai

az monitor app-insights component create \
  --app $APP_INSIGHTS \
  --location $LOCATION \
  --resource-group $RESOURCE_GROUP

# Link it to the function app
az functionapp config appsettings set \
  --name $FUNCTION_APP \
  --resource-group $RESOURCE_GROUP \
  --settings "APPLICATIONINSIGHTS_CONNECTION_STRING=$(az monitor app-insights component show \
    --app $APP_INSIGHTS --resource-group $RESOURCE_GROUP \
    --query connectionString --output tsv)"
```

You'll then see request, dependency, and queue-trigger telemetry in the Application Insights portal. For flash sales, set alerts on `Server Response Time` and the `409 Conflict` rate to catch contention.

---

## 10. (Optional) GitHub Actions CI/CD

Publishing from a workstation is fine for a first deploy; for repeatable builds use a pipeline. Add `.github/workflows/deploy.yml`:

```yaml
name: Deploy to Azure

on:
  push:
    branches: [main]
  workflow_dispatch:

env:
  AZURE_FUNCTIONAPP_NAME: ${{ vars.AZURE_FUNCTIONAPP_NAME }}
  DOTNET_VERSION: '10.0.x'

jobs:
  build-and-deploy:
    runs-on: ubuntu-latest
    steps:
      - uses: actions/checkout@v4

      - uses: actions/setup-dotnet@v4
        with:
          dotnet-version: ${{ env.DOTNET_VERSION }}

      - name: Restore
        run: dotnet restore src/FlashSale.Api/FlashSale.Api.csproj

      - name: Build
        run: dotnet build src/FlashSale.Api/FlashSale.Api.csproj --configuration Release --no-restore

      - name: Publish
        run: dotnet publish src/FlashSale.Api/FlashSale.Api.csproj --configuration Release --output ./publish

      - name: Deploy to Azure Functions
        uses: azure/functions-action@v1
        with:
          app-name: ${{ env.AZURE_FUNCTIONAPP_NAME }}
          package: ./publish
          publish-profile: ${{ secrets.AZURE_FUNCTIONAPP_PUBLISH_PROFILE }}
```

Configure the repo secrets/variables:
- `AZURE_FUNCTIONAPP_PUBLISH_PROFILE` — download from the Function App **Overview → Get publish profile** (store as a GitHub secret).
- `AZURE_FUNCTIONAPP_NAME` — the Function App name (store as a GitHub Actions variable).

> For a more secure setup, replace the publish profile with an Azure service principal + `azure/login`, and run migrations (`dotnet ef migrations script` + `sqlcmd`) as a separate step against a key-vault-backed connection string.

---

## 11. Production Hardening Checklist

- **SQL sizing & connection pooling** — SQL Azure enforces a connection limit per tier; under flash-sale bursts a too-small DTU/vCore tier becomes the bottleneck. Start at S1/vCore General Purpose and scale up; watch for `DbUpdateConcurrencyException` volume vs. `409` responses.
- **Always-warm instances** — on Premium, set `WEBSITE_WARMUP` / scale-out rules so the reserve endpoint never pays a cold start during a drop.
- **Secrets in Key Vault** — move `SqlConnectionString` and `AzureWebJobsStorage` to Azure Key Vault and reference them via Key Vault references instead of plaintext app settings.
- **VNet + Private Endpoint** — put SQL behind a private endpoint and integrate the Function App into a VNet; remove the `AllowAzureServices` firewall rule.
- **Authentication** — all endpoints are currently `Anonymous`. Add Azure AD (Easy Auth) or an API key before exposing publicly (see the README Roadmap).
- **Retention & cost** — configure the Storage Account lifecycle policy and Application Insights data retention to control cost.

---

## Troubleshooting (Azure)

| Symptom | Likely cause / fix |
|---|---|
| `502` / cold-start slowness on first request | Consumption plan scale-from-zero; switch to Premium with always-warm |
| `ConnectionString not initialized` at runtime | `SqlConnectionString` app setting missing or mistyped in the Function App |
| `Cannot open server ... login failed` | Wrong SQL admin/password in the connection string, or firewall blocks the request |
| Orders stuck in `Pending` | Queue trigger not firing — verify `AzureWebJobsStorage` points to the Storage Account and the `order-processing` queue exists |
| `409`/`400` spikes under load | Expected under contention; check the retry strategy and SQL tier |
| Migration script fails | Confirm the idempotent script is run against `FlashSaleDb`, not master |
