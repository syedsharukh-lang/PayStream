# PayStream — Payments Transfer Microservice (API + Idempotency + Outbox)

**Author:** Sharukh Basha — Senior .NET Developer (10+ yrs)  
**Stack:** .NET 8 • Minimal API • EF Core (SQL Server) • JWT (JwtBearer) • Rate Limiting • Outbox (stub) • Docker • CI

> **In one line:** Initiate a payment transfer with an **idempotent** POST, secured by **JWT scopes**, write to SQL, **publish an event** (stub), and expose **health** + **Swagger**.

---

## Why this exists (business-first)
- **No double charges:** `Idempotency-Key` guarantees we never process the same transfer twice on retries.
- **Fast & safe:** API accepts the command, stores the transfer, and emits an event (swap stub → Kafka/Service Bus).
- **Operational from day one:** Health check, rate limit (60/min/IP), and clean contracts (Swagger).

---

## Quick start (Docker)

```bash
docker compose up --build
```

Generate a demo JWT (HS256, dev only), then call the API:

```powershell
# PowerShell: make a demo token
python - <<'PY'
import jwt; print(jwt.encode({"sub":"user-42","scope":"transfer:write transfer:read","exp":4102444800}, "dev-secret", algorithm="HS256"))
PY

# Create a transfer (replace <TOKEN>)
curl -s -X POST http://localhost:8090/transfers ^
  -H "Authorization: Bearer <TOKEN>" ^
  -H "Idempotency-Key: 1c3b4e5a-7e9f-49d9-8c1e-abc123" ^
  -H "Content-Type: application/json" ^
  -d "{ \"fromAccount\":\"CHK-1001\", \"toAccount\":\"SAV-2002\", \"amount\": 125.50, \"currency\": \"USD\" }"

# Fetch by id (replace with actual id from response)
curl -s http://localhost:8090/transfers/1 -H "Authorization: Bearer <TOKEN>"
```

Open **Swagger**: http://localhost:8090/swagger  
Health: `GET /healthz` → `{"status":"ok"}`

---

## Endpoints

- `POST /transfers` → **201 Created** with body `{ id, status, amount, currency, createdUtc }`  
  - Headers: `Authorization: Bearer <jwt>` (scope `transfer:write`), optional `Idempotency-Key`
- `GET /transfers/{id}` → **200 OK** (scope `transfer:read`)
- `GET /healthz` → basic liveness

---

## Design notes
- **Idempotency:** store a SHA-256 hash of the `Idempotency-Key` tied to the created `TransferId`. Repeats return the same transfer (within DB scope).
- **Security:** local HS256 secret for demo; production uses **RS256** and validates issuer/audience.
- **Outbox:** `IEventBus` abstraction writes JSON lines to `outbox.jsonl` (one line per event). Swap with Kafka/Service Bus quickly.
- **Rate limiting:** token bucket ~60 req/min/IP using ASP.NET Core rate limiter.
- **Data:** EF Core, SQL Server in Docker; migrations-ready.

---

## Mapping to my real-world work
This mirrors how I ship payment/command services: **idempotent APIs**, **outbox/event-driven** processing, **JWT scope policies**, clean **Swagger contracts**, and **operability** (health, rate limit). Replace the stub with Kafka/Service Bus and wire CI/CD to Azure—good to go.

---

## License
MIT © 2025 Sharukh Basha