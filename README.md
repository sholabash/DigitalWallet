# Digital Wallet API

A small banking backend built with **.NET 10**, **ASP.NET Core**, **EF Core** and **PostgreSQL**.
Users register, get a wallet, top it up, and send money to each other, with the guarantees a real payment system needs:

- **No money is lost or created.** Every movement is recorded as ledger entries (double-entry: a debit and a matching credit).
- **No double payments.** Requests carry an `Idempotency-Key`; retrying the same request moves money only once.
- **No overspending under load.** Optimistic concurrency (PostgreSQL `xmin`) plus automatic retries mean parallel transfers can never push a balance below zero. An integration test fires 10 transfers at once to prove it.
- **Secure by default.** JWT authentication, hashed passwords (PBKDF2), rate-limited login, secrets kept out of git, and a build that fails on vulnerable packages.

## Live demo

**Website:** https://digitalwallet-demo.netlify.app (first load can take up to a minute - free hosting wakes up)

| Log in as | Email | Password |
|---|---|---|
| Ada Okafor | `demo.ada@digitalwallet.app` | *see below* |
| Bola Adeyemi | `demo.bola@digitalwallet.app` | *see below* |

Top-ups are simulated - no real money. Try sending money from Ada to Bola. Hosting guide: [DEPLOY.md](DEPLOY.md).

## Architecture

Clean architecture: dependencies point inward, so business rules don't depend on the database or HTTP.

```
Api  ──►  Infrastructure  ──►  Application  ──►  Domain
```

| Layer | Responsibility | Examples |
| --- | --- | --- |
| **Domain** | Business rules, no dependencies | `Wallet`, `LedgerEntry`, `WalletTransaction`, `User` |
| **Application** | Use cases and the interfaces they need | `AuthService`, `TransferService`, `IdempotentExecutor` |
| **Infrastructure** | Database and security implementations | `AppDbContext`, repositories, `UnitOfWork`, `PasswordHasher` |
| **Api** | HTTP: controllers, JWT, error handling | `TransfersController`, `GlobalExceptionHandler` |

## How a transfer works

1. The controller validates the request and reads the `Idempotency-Key` header.
2. `IdempotentExecutor` checks whether this key was already used. If yes, it returns the original result.
3. Both wallets are loaded; `WalletTransaction.Transfer` debits the sender (throwing if funds are short) and credits the receiver.
4. The transaction row, two ledger entries and both balance updates are saved in **one database transaction**.
5. If another request changed either wallet in the meantime, PostgreSQL rejects the stale update; the operation is retried with fresh data (up to 3 attempts).

## API

| Method | Endpoint | Description |
| --- | --- | --- |
| `POST` | `/api/auth/register` | Create an account and a first wallet |
| `POST` | `/api/auth/login` | Get an access token |
| `GET` | `/api/wallets` | My wallets |
| `POST` | `/api/wallets` | Open a wallet in another currency |
| `GET` | `/api/wallets/{id}` | One wallet |
| `GET` | `/api/wallets/{id}/entries` | Wallet history (paged, newest first) |
| `POST` | `/api/wallets/{id}/top-ups` | Add money (needs `Idempotency-Key`) |
| `POST` | `/api/transfers` | Send money (needs `Idempotency-Key`) |
| `GET` | `/api/health` | Health check |

Errors use the standard [Problem Details](https://www.rfc-editor.org/rfc/rfc9457) format: `400` validation, `401` not logged in, `404` not found, `409` conflict, `422` business rule (e.g. insufficient funds), `429` too many login attempts.

Example requests are in [`src/DigitalWallet.Api/DigitalWallet.Api.http`](src/DigitalWallet.Api/DigitalWallet.Api.http).

## Running locally

Requirements: [.NET 10 SDK](https://dotnet.microsoft.com/download) and [Docker Desktop](https://www.docker.com/products/docker-desktop/).

```bash
# 1. Start PostgreSQL
docker compose up -d db

# 2. Set a JWT signing key (stored outside the repo)
dotnet user-secrets set "Jwt:Key" "<a random value of at least 32 characters>" --project src/DigitalWallet.Api

# 3. Run the API (the database schema is created automatically in Development)
dotnet run --project src/DigitalWallet.Api
```

Or run everything in containers:

```bash
JWT_KEY=<a random value of at least 32 characters> docker compose up --build
# API on http://localhost:8080
```

## Tests

```bash
dotnet test
```

- **Unit tests** cover the domain rules (balances, ledger entries, currencies, idempotency checks) and run in milliseconds.
- **Integration tests** start a real PostgreSQL in Docker with [Testcontainers](https://dotnet.testcontainers.org/) and call the API over HTTP, including the concurrent-transfer test. Docker must be running.

CI runs the full build and both test suites on every push (see `.github/workflows/ci.yml`).

## Design decisions

- **`decimal` for money**, stored as `numeric(18,2)`: `double` cannot represent 0.10 exactly.
- **Guid v7 IDs**: time-ordered, so PostgreSQL indexes stay compact compared with random GUIDs.
- **Optimistic over pessimistic locking**: no database locks are held while code runs; conflicts are rare and retried.
- **Ledger entries are append-only**: corrections are new entries, never edits, which keeps a full audit trail.
- **Database constraints as the last line of defence**: a `CHECK (Balance >= 0)` constraint and unique indexes for email and idempotency keys.
- **Time comes from `TimeProvider`**, so tests can control the clock.

## Possible next steps

- Currency conversion between wallets
- A settlement account so top-ups are double-entry too
- Refresh tokens and email verification
- Outbox pattern to publish "transfer completed" events
