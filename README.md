# TradingSystem

[![CI](https://github.com/KeqJiil/TradingSystem/actions/workflows/ci.yml/badge.svg)](https://github.com/KeqJiil/TradingSystem/actions/workflows/ci.yml)

A portfolio project: a trading platform built as independent .NET microservices that talk over Kafka. It implements patterns used in production distributed systems — transactional outbox/inbox, event sourcing, CQRS with read models, reliable messaging, and a zero-allocation matching engine running as its own process.

> The project is under active development. The status below is what actually exists in the repository today.

## Status

| Component | Responsibility | Status |
|---|---|---|
| **Stock** | Instruments, metadata, price (event-sourced), hourly and daily OHLC candles | 🟢 Feature-complete (HTTP API) |
| **Order** | Order lifecycle: placing, cancel requests, fills, expiry; gRPC API | 🟡 gRPC + JWT, persistence, messaging, idempotent placement and a local Stock replica done; matcher commands are next |
| **Messaging** (shared library) | Kafka producer/consumer host, outbox, inbox, retries, DLQ, cleanup | 🟢 In use by Stock and Order |
| **Contracts** | Schema-first protobuf event and service contracts | 🟢 In use by Stock and Order; matcher contracts are next |
| **Matcher** | Order book and matching; the future price source | 🟡 Engine, snapshots and the host process done; not connected to Kafka yet |
| **Matcher gateway** | Connects the matcher to Kafka: commands, reports, snapshot files, replay | ⚪ Next |
| **Portfolio** | Positions, balances, portfolio value | ⚪ Planned |
| **Identity** | Authentication and authorization (likely Keycloak) | ⚪ Planned |

## Architecture

```mermaid
flowchart LR
    Client([Client])

    subgraph Sync["Synchronous APIs"]
        Stock[("Stock\nHTTP")]
        Order[("Order\ngRPC")]
        Portfolio[("Portfolio\nplanned")]
    end

    Kafka{{"Kafka"}}
    Gateway["Matcher gateway\nplanned"]
    Matcher["Matcher\nin-memory order books"]

    Client -->|"quotes / metadata"| Stock
    Client -->|"place / cancel / query"| Order
    Client -.->|"positions"| Portfolio

    Stock -- outbox --> Kafka
    Order -- outbox --> Kafka
    Kafka -- "stock events" --> Stock
    Kafka -- "stock events, matcher reports" --> Order
    Kafka -. "matcher commands" .-> Gateway
    Gateway -. "execution reports" .-> Kafka
    Gateway <-. "Unix socket" .-> Matcher

    style Gateway stroke-dasharray: 4 3
    style Portfolio stroke-dasharray: 4 3
```

Stock and Order each own their database. State changes and their outgoing messages are written in the same transaction (outbox); incoming messages are deduplicated (inbox) where the service needs it. Kafka messages are keyed so that per-entity order is preserved: `order-events-topic` is keyed by `OrderId`, and the planned `matcher-commands-topic` is keyed by instrument.

Stock publishes price and metadata events, and other services keep local replicas of what they need: Order validates new orders against its own copy of the instruments.

The matcher has no database and knows nothing about Kafka. It keeps order books in memory, and its state can be written to a snapshot and restored by a new process.

## Tech stack

- **.NET 10** and C#
- **ASP.NET Core** — minimal-API endpoints in Stock, **gRPC** (`Grpc.AspNetCore`, HTTP/2, server reflection in development) in Order, JWT bearer authentication in Order
- **Protocol Buffers** (`Google.Protobuf`, `Grpc.Tools`) — schema-first contracts in [src/Contracts](src/Contracts); C# classes are generated at build time
- **MediatR** — CQRS handlers with tracing, validation and resilience pipeline behaviours
- **FluentValidation** — command validation in Stock
- **Apache Kafka** (`Confluent.Kafka`) — asynchronous messaging, retry and dead-letter topics
- **MS SQL Server** — **Dapper** and **DbUp** in Stock and in the messaging library; **Entity Framework Core** in Order
- **Hangfire** — cron-scheduled candle jobs in Stock
- **Polly** — resilience around transient SQL errors
- **OpenTelemetry** — traces, metrics and logs; correlation id on top of W3C trace context; Aspire dashboard for local viewing
- **Unix domain sockets** with a small binary protocol — between the matcher and its gateway
- **xUnit**, **Testcontainers** (SQL Server, Kafka) — integration tests against real dependencies
- **Docker Compose** — local infrastructure and services

## Repository layout

```
src/
├── Contracts/                 # protobuf contracts (schema is the source of truth)
├── Services/
│   ├── Stock/                 # Stock service (HTTP, Dapper, event store, read models)
│   ├── Stock.Tests/
│   ├── Order/                 # Order service (gRPC, EF Core, DDD aggregate)
│   ├── Order.Tests/
│   ├── Matcher.Core/          # matching engine: order books, order pool, index, snapshots
│   ├── Matcher/               # matcher process: binary protocol over a Unix socket
│   ├── Matcher.Tests/
│   ├── Matcher.Benchmarks/
│   ├── Messaging.Abstractions/  # consumer, middleware and serializer contracts
│   ├── Messaging/             # Kafka host, topics, publishing and consuming pipelines
│   ├── Messaging.Dapper/      # outbox / inbox / unit of work on Dapper
│   ├── Messaging.EFCore/      # outbox / inbox / cleanup on EF Core
│   ├── Messaging.Testing/     # SQL Server and Kafka fixtures for service tests
│   └── Messaging*.Tests/      # library tests
docs/perf/                     # performance investigations with measurements
compose.yaml                   # local infrastructure and services
```

## Stock service

Stock is the first service and the place where the patterns for the others were worked out.

- **Event sourcing for price only** — `events_store` is an append-only log of price deltas. Instrument metadata (name, currency, trading hours, open-to-trade flag) is state-based with a monotonic `metadata_version`.
- **Transactional outbox** — changes and their messages are written in one transaction through the shared messaging library.
- **CQRS with an asynchronous read model** — Stock consumes its own topics to build `stock_data_projection`: last-writer-wins per metadata field, version checks for price, and gaps filled inline by replaying `events_store`.
- **OHLC candles** — hourly and daily candles by event time, built by Hangfire jobs and immutable once written.
- **Idempotency without an inbox** — domain versions and natural keys make redelivery safe.
- **Unit of work** — optimistic concurrency, and retry of the whole transaction on transient SQL errors.
- **Observability** — correlation id, W3C trace context across HTTP, outbox, Kafka and Hangfire; health checks at `/health/live` and `/health/ready`.
- **Versioned migrations** — 15 sequential DbUp scripts in [Migrations](src/Services/Stock/Infrastructure/Persistence/Migrations).

HTTP API under `/api/v1/stocks`:

| Method | Route | Purpose |
|---|---|---|
| `PUT` | `/{id}` | Create a stock (idempotent) |
| `PATCH` | `/{id}/name` | Change name |
| `PATCH` | `/{id}/trading-time` | Change trading hours |
| `PUT` | `/{id}/open-to-trade` | Set open-to-trade flag |
| `GET` | `/{id}/metadata` | Metadata |
| `GET` | `/{id}` | Current state, including price |
| `GET` | `/{id}/prices/hourly` | Hourly candles |
| `GET` | `/{id}/prices/daily` | Daily candles |
| `GET` | `/{id}/prices/daily/{date}` | Daily candle for one date |

Example requests are in [Stock.http](src/Services/Stock/Stock.http).

## Order service

Order accepts and tracks orders. It has no HTTP API; clients use gRPC.

Implemented:

- **Domain model** — `Order` aggregate with the lifecycle *PendingNew → New → PartiallyFilled → Filled*, plus reject, cancel request and cancel rejection, cancel, and expiry. Value objects `Price`, `Quantity`, `OrderTerms` (market / limit, time in force) and the `Fill` entity. `ApplyFillSpecification` validates fills. Results are returned instead of exceptions.
- **Persistence** — EF Core with a `MessagePublishingInterceptor`, so domain events go into the outbox on `SaveChanges`. Migrations apply on start.
- **gRPC API** — `OrderService` with `CreateOrder`, `RequestOrderCancel`, `GetById` and `GetListByUserId`. Bearer JWT authentication; the user id is taken from the token.
- **Messaging** — publishes order events to `order-events-topic` (keyed by `OrderId`, protobuf). Consumes matcher execution reports (`OrderAccepted`, `OrderRejected`, `Fill`, `OrderExpired`, `OrderCanceled`, `CancelRejected`) from `matcher-execution-reports-topic` in consumer group `order-execution-reports-group`.
- **Idempotent placement** — the client supplies the order id, so a repeated `CreateOrder` does not create a second order.
- **Stock replica** — consumes Stock events into a local versioned copy, validates `CreateOrder` against it and returns the stock name in responses.
- **Conflicts** — a duplicate key maps to `AlreadyExists` and a concurrent update to `Aborted`.
- **Observability** — OpenTelemetry tracing and metrics, correlation middleware, Kafka health check.

Planned for Order: publishing place and cancel commands to `matcher-commands-topic`.

## Matcher

The matcher is split into a library with the matching logic and a thin process around it.

**Engine** ([Matcher.Core](src/Services/Matcher.Core)):

- **Price-time priority** — limit and market orders with Day, GTC, IOC and FOK.
- **Self-trade prevention** — the resting order is cancelled.
- **Instruments** — can be added, closed and reopened at runtime. Closing expires Day orders and keeps GTC orders.
- **Deterministic** — the same commands always produce the same events, so state can be rebuilt by replay.
- **No allocations on the hot path** — orders live in a preallocated pool of structs, price levels in sorted arrays, and an open-addressing index finds an order by its id.
- **Snapshots** — the whole state is written as raw bytes and restored into a new engine.

**Process** ([Matcher](src/Services/Matcher)):

- Listens on a Unix socket and serves one connection: a request frame in, a reply out. A reply ends with `End` or `Error`, and nothing before `End` may be published.
- A GC watchdog stops the process if a collection happens during trading.
- A test kills a real process, restores a new one from the snapshot and checks that it continues with the same events.

The Kafka side is the job of a separate gateway process, which is not written yet, so the matcher is not part of `compose.yaml`.

## Messaging library

A shared library in `src/Services/Messaging*` used by every service.

- **Messaging** — Kafka producer and consumer host, topic registration, publish and consume middleware (logging, tracing, exception handling), retries and dead-letter topics, outbox relay.
- **Messaging.Abstractions** — consumer, middleware, publisher and serializer contracts.
- **Messaging.Dapper** — outbox, inbox, unit of work with transient-error retry, cleanup jobs and migrations for the `messaging` schema.
- **Messaging.EFCore** — the same outbox, inbox and cleanup on top of EF Core.
- **Messaging.Testing** — SQL Server and Kafka fixtures, and `Published.OfTypeAsync<T>` for asserting published messages in service tests.

The outbox keeps per-key order: a row is claimed only when no earlier row with the same topic and key is pending. Metrics cover processing duration, retries, dead letters and the age of the oldest pending outbox row.

## Topics

| Topic | Key | Producer | Consumer |
|---|---|---|---|
| `stock-created-topic` | StockId | Stock | Stock, Order |
| `stock-status-toggled-topic` | StockId | Stock | Stock, Order |
| `price-topic` | StockId | Stock | Stock |
| `price-change-requested-topic` | StockId | Stock | Stock |
| `stock-name-changed-topic` | StockId | Stock | Stock, Order |
| `stock-trading-time-changed-topic` | StockId | Stock | Stock, Order |
| `order-events-topic` | OrderId | Order | none yet |
| `matcher-commands-topic` (planned) | StockId | Order | Matcher gateway |
| `matcher-execution-reports-topic` | not fixed yet | Matcher gateway (planned) | Order |

Event contracts are protobuf, except the matcher execution reports, which are JSON until the matcher contracts are written.

## Running locally

Requirements: Docker and the .NET 10 SDK.

Create a `.env` file next to `compose.yaml`:

```dotenv
MSSQL_STOCK_PASSWORD=<sa password for stock-db>
ConnectionStrings__DefaultConnection=Server=stock-db,1433;Database=StockDb;User Id=sa;Password=<sa password for stock-db>;TrustServerCertificate=True

MSSQL_ORDER_PASSWORD=<sa password for order-db>
ConnectionStrings__OrderDbConnectionString=Server=order-db,1433;Database=OrderDb;User Id=sa;Password=<sa password for order-db>;TrustServerCertificate=True
ORDER_JWT_SIGNING_KEY=<base64-encoded symmetric key, at least 32 bytes>
```

Start everything:

```bash
docker compose up -d
```

Add `--profile observability` to also start the Aspire dashboard.

| Endpoint | URL |
|---|---|
| Stock HTTP API | `http://localhost:8081` |
| Order gRPC | `http://localhost:8083` (HTTP/2) |
| Order health | `http://localhost:8082/health/ready` |
| Aspire dashboard | `http://localhost:18888` (with `--profile observability`) |
| Kafka (from host) | `localhost:9092` |
| Stock SQL Server | `localhost:1434` |
| Order SQL Server | `localhost:1435` |

Order expects JWTs with issuer `dotnet-user-jwts`, audience `http://localhost:5026`, signed with the key from `ORDER_JWT_SIGNING_KEY`. The user id is read from the `sub` claim. Services apply their own migrations on startup.

To run a service on the host instead of in a container, start only the infrastructure (`docker compose up -d kafka stock-db order-db`) and replace the container host names in the connection strings with `localhost,1434` (Stock) or `localhost,1435` (Order).

## Tests

Integration tests start SQL Server and Kafka in containers through Testcontainers, so Docker must be running.

```bash
dotnet build TradingSystem.slnx
dotnet test TradingSystem.slnx
```

Without Docker, the matcher tests and the Order domain and mapping tests can still run:

```bash
dotnet test src/Services/Matcher.Tests
dotnet test src/Services/Order.Tests --filter "FullyQualifiedName~Domain|FullyQualifiedName~Translator"
```

CI runs build and tests on every push to `main` and on pull requests (see [.github/workflows/ci.yml](.github/workflows/ci.yml)).

## Conventions

- Handlers return `Result` / `Result<T>`; callers map the error type to an outcome (Kafka consume outcome, HTTP or gRPC status). Exceptions are not used for expected failures.
- Tests use real dependencies (SQL Server and Kafka through Testcontainers, real persistence implementations), not mocks.
- Test names follow `Method_Condition_Expected`.

## What's next

1. Matcher gateway: Kafka commands and reports, snapshot files, replay after a crash.
2. Matcher commands from Order, and an end-to-end test of the whole order path.
3. Matcher performance write-up in [docs/perf](docs/perf).
4. Portfolio, Identity, and deployment.

Deferred: reconciliation of stuck orders (needs the matcher), authentication in Stock (needs Identity), and redrive of messages from the dead-letter topics.

## License

MIT — see [LICENSE](LICENSE).
