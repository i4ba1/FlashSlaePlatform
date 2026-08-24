# Flash Sale Platform — API Documentation

REST API for the Flash Sale Platform backend. All endpoints are Azure Functions HTTP triggers (`AuthorizationLevel.Anonymous`) and return JSON with **camelCase** property names.

- **Local base URL:** `http://localhost:7071/api`
- **Azure base URL:** `https://<FUNCTION_APP>.azurewebsites.net/api`
- **Interactive docs:** the app also exposes OpenAPI — `GET /swagger.json` and the Swagger UI at `GET /swagger/ui`.

> **Seeded data** — on first run the app inserts default events and ticket types (see [Seed Data](#seed-data)). You can reserve against these IDs immediately without creating anything.

---

## Endpoint Summary

| Method | Endpoint | Description | Success |
|---|---|---|---|
| GET | `/events` | List all events (with ticket types) | 200 |
| GET | `/events/{id}` | Get a single event | 200 |
| POST | `/events` | Create an event with ticket types | 201 |
| PUT | `/events/{id}` | Update event details/status | 200 |
| DELETE | `/events/{id}` | Delete an event (cascades ticket types) | 204 |
| POST | `/tickets/reserve` | Reserve tickets (flash-sale hot path) | 201 |
| GET | `/orders/{id}` | Get order status/details | 200 |

**Background function** (not HTTP-callable): the `ProcessOrder` queue trigger simulates payment and finalizes orders.

---

## Enums

### EventStatus

Serialized as an integer in responses.

| Value | Name |
|---|---|
| 0 | `Draft` |
| 1 | `Published` |
| 2 | `Cancelled` |
| 3 | `Completed` |

### OrderStatus

| Value | Name |
|---|---|
| 0 | `Pending` |
| 1 | `Processing` |
| 2 | `Confirmed` |
| 3 | `Failed` |
| 4 | `Cancelled` |

---

## Common Error Responses

| Status | Meaning |
|---|---|
| `400 Bad Request` | Invalid JSON body, invalid GUID format, sale not active, or not enough tickets |
| `404 Not Found` | Event / ticket type / order with the given ID does not exist |
| `409 Conflict` | Optimistic-concurrency contention — retry the reservation |

---

## Events

### 1. List all events

**`GET /events`**

Returns every event with its nested ticket types.

**Sample response — `200 OK`**

```json
[
  {
    "id": "11111111-1111-1111-1111-111111111111",
    "name": "Summer Music Festival 2026",
    "description": "A 3-day outdoor music festival featuring top artists.",
    "venue": "Central Park Arena",
    "eventDate": "2026-07-15T18:00:00Z",
    "status": 1,
    "createdAt": "2026-08-24T10:00:00Z",
    "ticketTypes": [
      {
        "id": "22222222-2222-2222-2222-222222222222",
        "name": "General Admission",
        "price": 49.99,
        "totalQuantity": 500,
        "availableQuantity": 500,
        "saleStartsAt": "2026-08-23T10:00:00Z",
        "saleEndsAt": "2027-08-24T10:00:00Z"
      },
      {
        "id": "33333333-3333-3333-3333-333333333333",
        "name": "VIP Pass",
        "price": 149.99,
        "totalQuantity": 100,
        "availableQuantity": 100,
        "saleStartsAt": "2026-08-23T10:00:00Z",
        "saleEndsAt": "2027-08-24T10:00:00Z"
      }
    ]
  }
]
```

---

### 2. Get a single event

**`GET /events/{id}`**

| Path param | Type | Description |
|---|---|---|
| `id` | Guid | The event ID |

**Sample request**

```bash
curl http://localhost:7071/api/events/11111111-1111-1111-1111-111111111111
```

**Sample response — `200 OK`**

```json
{
  "id": "11111111-1111-1111-1111-111111111111",
  "name": "Summer Music Festival 2026",
  "description": "A 3-day outdoor music festival featuring top artists.",
  "venue": "Central Park Arena",
  "eventDate": "2026-07-15T18:00:00Z",
  "status": 1,
  "createdAt": "2026-08-24T10:00:00Z",
  "ticketTypes": [
    {
      "id": "22222222-2222-2222-2222-222222222222",
      "name": "General Admission",
      "price": 49.99,
      "totalQuantity": 500,
      "availableQuantity": 500,
      "saleStartsAt": "2026-08-23T10:00:00Z",
      "saleEndsAt": "2027-08-24T10:00:00Z"
    }
  ]
}
```

**Errors:** `400` (invalid GUID) · `404` (not found)

---

### 3. Create an event

**`POST /events`**

Creates an event (always `Draft` status initially) with one or more ticket types.

**Request body**

| Field | Type | Required | Description |
|---|---|---|---|
| `name` | string (≤200) | yes | Event name |
| `description` | string (≤2000) | no | Event description |
| `venue` | string (≤500) | yes | Venue |
| `eventDate` | DateTime (ISO 8601) | yes | Event date/time (UTC) |
| `ticketTypes` | array | yes | One or more ticket types |

**Ticket type object**

| Field | Type | Required | Description |
|---|---|---|---|
| `name` | string (≤100) | yes | Ticket category name |
| `price` | decimal | yes | Unit price |
| `totalQuantity` | int | yes | Initial stock (also becomes `availableQuantity`) |
| `saleStartsAt` | DateTime | yes | Sale window start (UTC) |
| `saleEndsAt` | DateTime | yes | Sale window end (UTC) |

**Sample request**

```bash
curl -X POST http://localhost:7071/api/events \
  -H "Content-Type: application/json" \
  -d '{
    "name": "Tech Conference 2026",
    "description": "Annual technology conference.",
    "venue": "Convention Center",
    "eventDate": "2026-09-10T09:00:00Z",
    "ticketTypes": [
      {
        "name": "Standard Pass",
        "price": 99.99,
        "totalQuantity": 250,
        "saleStartsAt": "2026-01-01T00:00:00Z",
        "saleEndsAt": "2026-12-31T23:59:59Z"
      }
    ]
  }'
```

**Sample response — `201 Created`**

```json
{
  "id": "5f6f4a1e-1f2a-4b3c-9d1e-2a3b4c5d6e7f",
  "name": "Tech Conference 2026",
  "description": "Annual technology conference.",
  "venue": "Convention Center",
  "eventDate": "2026-09-10T09:00:00Z",
  "status": 0,
  "createdAt": "2026-08-24T10:05:00Z",
  "ticketTypes": [
    {
      "id": "7a1b2c3d-4e5f-6a7b-8c9d-0e1f2a3b4c5d",
      "name": "Standard Pass",
      "price": 99.99,
      "totalQuantity": 250,
      "availableQuantity": 250,
      "saleStartsAt": "2026-01-01T00:00:00Z",
      "saleEndsAt": "2026-12-31T23:59:59Z"
    }
  ]
}
```

**Errors:** `400` (missing/invalid body)

---

### 4. Update an event

**`PUT /events/{id}`**

Updates an event's details and status.

**Request body**

| Field | Type | Required | Description |
|---|---|---|---|
| `name` | string | yes | Event name |
| `description` | string | no | Event description |
| `venue` | string | yes | Venue |
| `eventDate` | DateTime | yes | Event date/time (UTC) |
| `status` | int / string | yes | `0`-`3` (or `Draft`, `Published`, `Cancelled`, `Completed`) |

**Sample request**

```bash
curl -X PUT http://localhost:7071/api/events/11111111-1111-1111-1111-111111111111 \
  -H "Content-Type: application/json" \
  -d '{
    "name": "Summer Music Festival 2026 — Updated",
    "description": "Now with fireworks!",
    "venue": "Central Park Arena — Main Stage",
    "eventDate": "2026-07-16T18:00:00Z",
    "status": 1
  }'
```

**Sample response — `200 OK`**

```json
{
  "id": "11111111-1111-1111-1111-111111111111",
  "name": "Summer Music Festival 2026 — Updated",
  "description": "Now with fireworks!",
  "venue": "Central Park Arena — Main Stage",
  "eventDate": "2026-07-16T18:00:00Z",
  "status": 1,
  "createdAt": "2026-08-24T10:00:00Z",
  "ticketTypes": []
}
```

**Errors:** `400` (invalid GUID or body) · `404` (not found)

---

### 5. Delete an event

**`DELETE /events/{id}`**

Deletes an event; its ticket types are removed via cascade (delete fails if any ticket type has orders).

**Sample request**

```bash
curl -X DELETE http://localhost:7071/api/events/11111111-1111-1111-1111-111111111111
```

**Sample response — `204 No Content`** (empty body)

**Errors:** `400` (invalid GUID) · `404` (not found)

---

## Tickets

### 6. Reserve tickets

**`POST /tickets/reserve`**

The flash-sale hot path. Atomically decrements `availableQuantity` using optimistic concurrency, creates a `Pending` order, and enqueues it for async payment processing. Up to 3 automatic retries on concurrency conflicts.

**Request body**

| Field | Type | Required | Description |
|---|---|---|---|
| `ticketTypeId` | Guid | yes | The ticket type to reserve from |
| `customerEmail` | string (≤256) | yes | Buyer email |
| `quantity` | int | yes | Number of tickets (must be > 0) |

**Sample request**

```bash
curl -X POST http://localhost:7071/api/tickets/reserve \
  -H "Content-Type: application/json" \
  -d '{
    "ticketTypeId": "22222222-2222-2222-2222-222222222222",
    "customerEmail": "buyer@example.com",
    "quantity": 2
  }'
```

**Sample response — `201 Created`**

```json
{
  "id": "3fa85f64-5717-4562-b3fc-2c963f66afa6",
  "ticketTypeId": "22222222-2222-2222-2222-222222222222",
  "customerEmail": "buyer@example.com",
  "quantity": 2,
  "totalPrice": 99.98,
  "status": 0,
  "createdAt": "2026-08-24T10:10:00Z",
  "processedAt": null
}
```

**Errors**

| Status | Body | Meaning |
|---|---|---|
| `400` | `{"error":"Sale is not currently active."}` | Current UTC is outside the sale window |
| `400` | `{"error":"Not enough tickets available."}` | Insufficient stock |
| `400` | — | Invalid body / quantity ≤ 0 / missing email |
| `404` | — | Ticket type not found |
| `409` | `{"error":"High demand. Please try again."}` | Contention after 3 retries |

---

## Orders

### 7. Get an order

**`GET /orders/{id}`**

Returns an order's details and current status.

**Sample request**

```bash
curl http://localhost:7071/api/orders/3fa85f64-5717-4562-b3fc-2c963f66afa6
```

**Sample response — `200 OK`**

```json
{
  "id": "3fa85f64-5717-4562-b3fc-2c963f66afa6",
  "ticketTypeId": "22222222-2222-2222-2222-222222222222",
  "customerEmail": "buyer@example.com",
  "quantity": 2,
  "totalPrice": 99.98,
  "status": 2,
  "createdAt": "2026-08-24T10:10:00Z",
  "processedAt": "2026-08-24T10:10:02Z"
}
```

**Errors:** `400` (invalid GUID) · `404` (not found)

> The `ProcessOrder` queue function transitions the order `Pending (0) → Processing (1) → Confirmed (2)` on simulated payment success (~90%), or `→ Failed (3)` and restores stock on failure.

---

## Seed Data

On first startup, `DbInitializer` runs `MigrateAsync()` and then — only if the `Events` table is empty — inserts the following default data. Re-runs are idempotent (skipped when data already exists).

### Seeded events & ticket types

| Event | ID | Ticket Type | TicketTypeId | Price | Stock |
|---|---|---|---|---|---|
| Summer Music Festival 2026 | `11111111-1111-1111-1111-111111111111` | General Admission | `22222222-2222-2222-2222-222222222222` | 49.99 | 500 |
| Summer Music Festival 2026 | `11111111-1111-1111-1111-111111111111` | VIP Pass | `33333333-3333-3333-3333-333333333333` | 149.99 | 100 |
| Tech Conference 2026 | `44444444-4444-4444-4444-444444444444` | Standard Pass | `55555555-5555-5555-5555-555555555555` | 99.99 | 250 |

Seed ticket types use a sale window of `now - 1 day` → `now + 1 year`, so they are immediately reservable.
