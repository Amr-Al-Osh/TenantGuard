# TenantGuard

[![CI](https://github.com/Amr-Al-Osh/TenantGuard/actions/workflows/ci.yml/badge.svg)](https://github.com/Amr-Al-Osh/TenantGuard/actions/workflows/ci.yml)

A small ASP.NET Core and EF Core starter for SaaS apps where many companies share one database.
It is the isolation layer I keep rebuilding for multi-tenant products, pulled out on its own with tests
that try to break it.

The hard part of shared-database multi-tenancy is not adding a `TenantId` column. It is making sure no
query, write, raw SQL call or token can quietly cross from one tenant into another. That is what this repo
is about.

## What it covers

| Concern | How |
|---|---|
| Where the tenant comes from | Only the signed access token (`tenant_id` claim). Never a route value, query string or body. |
| Reads | A named EF Core 10 query filter (`"Tenant"`) on every root entity. Children are filtered through their parent, so there is one source of truth. No tenant means no rows. |
| Writes | `SaveChanges` stamps the tenant on new rows and refuses to add a row for another tenant or move a row between tenants. |
| Raw SQL | EF filters do not apply to Dapper. `QueryForTenantAsync` refuses SQL without `@TenantId` and always binds it from the current tenant. |
| Authorization | A fixed permission catalog, roles mapped to it, a named permission on every endpoint, and a fallback policy that denies anonymous calls. |
| Sign-in | PBKDF2 hashes via ASP.NET Core Identity's hasher, lockout after five wrong passwords (also against the right one while locked), one answer for every failure, rate limiting. |
| Sessions | Short-lived JWTs plus opaque refresh tokens stored as SHA-256 hashes. Tokens rotate on every use; reusing an old one revokes the whole family. |
| Audit | One `AuditEntry` per change, written in the same `SaveChanges`, so a failed save leaves no audit row. `[Sensitive]` values are masked. |

Another tenant's record and a record that does not exist both return `404`, so ids cannot be probed.

## Run it

Requires the .NET 10 SDK.

```bash
git clone https://github.com/Amr-Al-Osh/TenantGuard.git
cd TenantGuard
dotnet run --project src/TenantGuard.Api
```

The development profile creates a SQLite file and two demo tenants. All demo users share the password
`Demo-Passw0rd!`:

| User | Tenant | Role |
|---|---|---|
| `admin@northwind.test` | Northwind | Admin |
| `viewer@northwind.test` | Northwind | Viewer |
| `admin@contoso.test` | Contoso | Admin |

```bash
curl -s -X POST http://localhost:5080/auth/sign-in \
  -H "Content-Type: application/json" \
  -d '{"email":"admin@northwind.test","password":"Demo-Passw0rd!"}'

curl -s http://localhost:5080/projects -H "Authorization: Bearer <accessToken>"
```

Sign in as Contoso and ask for a Northwind project id: you get `404`.

## Endpoints

| Method | Path | Permission |
|---|---|---|
| POST | `/auth/sign-in`, `/auth/refresh`, `/auth/sign-out` | anonymous, rate limited |
| GET | `/projects`, `/projects/{id}`, `/projects/{id}/tasks` | `projects.read` |
| POST, PUT | `/projects`, `/projects/{id}`, `/projects/{id}/tasks` | `projects.write` |
| DELETE | `/projects/{id}` | `projects.delete` |
| GET | `/audit` | `audit.read` |

## Tests

```bash
dotnet test
```

Unit tests run the `DbContext` and the Dapper helpers against in-memory SQLite. Integration tests host the
real API with `WebApplicationFactory` and attack it: reading, updating and deleting another tenant's project
by id, planting a `tenantId` in a request body, adding a task under another tenant's project, forging a token
with a different key, replaying a used refresh token.

## Using it in a real app

- Swap SQLite for SQL Server or PostgreSQL and use migrations instead of `EnsureCreated`.
- Set `Jwt:SigningKey` (32+ bytes) from a secret store or environment variable. The key in
  `appsettings.Development.json` is for local use only, and the app refuses to start without one.
- Treat every `IgnoreQueryFilters` call as a review item. In this repo there are exactly two: sign-in and
  refresh, which must find a user before any tenant is known.
- The Dapper guard catches a query that forgets the tenant. It cannot prove the parameter sits in the right
  `WHERE` clause, so raw SQL still deserves a careful read.
- Two refresh calls racing with the same token can both succeed. If that matters for you, add a row version
  or an atomic update on the token.

## License

MIT

## Build platforms (4 December 2026)

Owner decision: debug and local builds target `win-x64`; releases publish `linux-x64`, framework-dependent. `Directory.Build.props` sets the local default (output folders keep their names) and every publish command run on Windows must pass `-r linux-x64`. `Directory.Build.targets` leaves out the native `.pdb` files that NuGet packages ship.
