# Sureshot MDRT

365-day performance platform for LIC agents: assessment, goals, daily execution, learning, community,
performance and governance. Built in five weekly sprints before the 6 January 2027 event, with every
module behind a switch that stays off until its tests pass.

| Folder | What |
| --- | --- |
| `backend/` | ASP.NET Core (.NET 10) API, PostgreSQL, tests |
| `web/` | Next.js agent web app (installable PWA) and admin console |
| `mobile/` | Flutter agent app for Android and iOS |
| `docs/` | Architecture, [brief coverage status](docs/brief-coverage-status.md), [deployment guide](docs/deployment.md) |
| `ops/` | Load test and security test list for staging |
| `ci/` | GitHub Actions workflow, ready to switch on |

## Sprint 1: foundation (done)

- Language picker first, then sign-in by mobile, email or login ID
- Admin-issued temporary passwords, forced change at first sign-in, lockout, password reset
- Authenticator MFA for Super Admin and sensitive roles
- Roles and permissions with scopes (own, assigned mentor or partner, cohort, all)
- Agent onboarding: password, consent (versioned, purpose-specific), profile
- Admin: agents, bulk import from CSV or Excel with dry run and row errors, access-request approval queue,
  staff and roles, cohorts with admin-set day 1, module switches, languages and translations, audit log
- Acceptance tests AC-01 (import), AC-02 (onboarding gate) and AC-09 (scope isolation), plus security tests

## Performance colours

Each agent gets a score from 0 to 100: the average of discipline, daily tasks (calls, prospects and presentations against target over the last 7 working days), meetings against target, attendance at required sessions in the last 30 days, and verified premium against where the goal should be by today. Today only counts once it is reported.

The agent app turns green at 80 or more, orange from 50 to 79 and red below 50. Admins change both lines in Settings (`performance.green_from`, `performance.amber_from`). Admins see the same colours on Today, Reports (lowest score first) and Agent 360.

## Run it locally

Prerequisites: .NET 10 SDK, Node 22, PostgreSQL 16 (or `docker compose up -d`).

```bash
# 1. API (applies migrations and seeds reference data in Development)
cd backend
export ConnectionStrings__Main="Host=localhost;Database=sureshot_dev;Username=sureshot;Password=devonly"
export Jwt__SigningKey="$(openssl rand -base64 32)"
export Bootstrap__SuperAdminEmail="you@example.com"
export Bootstrap__SuperAdminPassword="choose-a-temporary-password"
dotnet run --project src/Sureshot.Api        # http://localhost:5080

# 2. Web
cd ../web
cp .env.example .env.local
npm install && npm run dev                     # http://localhost:3000
```

Sign in at http://localhost:3000 with the bootstrap email and temporary password. You will set your own
password, then an authenticator app, then accept the consent texts. Development also creates a `DEMO`
cohort with invite code `DEMO2027`.

## Tests

```bash
cd backend && dotnet test     # needs PostgreSQL; set SURESHOT_TEST_DB to point elsewhere
cd web && npm run lint && npm run build
cd mobile && flutter analyze && flutter test
```

Each API test run creates and drops its own database.

## Configuration

| Setting | Environment variable | Notes |
| --- | --- | --- |
| Database | `ConnectionStrings__Main` | Required |
| Token signing key | `Jwt__SigningKey` | Required, base64, 32 bytes or more |
| First Super Admin | `Bootstrap__SuperAdminEmail`, `Bootstrap__SuperAdminPassword` | Used once, only while no Super Admin exists |
| Allowed web origins | `Cors__Origins__0` | Only if the web app calls the API directly |
| Migrate on start | `Database__MigrateOnStartup` | `true` in Development |
| API address for the web app | `SURESHOT_API_URL` | Server-side only |
| Web server address, if not on the same machine | `Proxy__KnownProxies__0` | Lets sign-in limits count each real client, not the web server |

| AI coach, role-play and voice extraction | `Ai__ApiKey` or `ANTHROPIC_API_KEY` | Optional. Without it these features use built-in rules |
| Private file storage | `Files__S3Bucket`, `Files__S3Region` | Optional. Local disk without it |
| Push, WhatsApp, email | `Channels__*` | Optional. See [deployment.md](docs/deployment.md) |

Hosting, domain and app-store accounts are created by the Super Admin; nothing here deploys anywhere.
What is built against the brief: [docs/brief-coverage-status.md](docs/brief-coverage-status.md).
