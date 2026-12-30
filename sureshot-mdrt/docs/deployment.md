# Deployment guide

Nothing in this repository deploys by itself. The Super Admin creates the cloud, domain, store, Firebase, WhatsApp and
AI accounts, then sets the values below as secrets in the hosting platform. No secret is ever committed.

## Environments

| | Development | Staging | Production |
| --- | --- | --- | --- |
| Purpose | Laptops and CI | Rehearsal with copied, anonymised data; load and security tests | Agents and staff |
| Database | Local PostgreSQL 16 (`docker compose up -d`) | Managed PostgreSQL 16, own instance | Managed PostgreSQL 16 (Multi-AZ), point-in-time recovery on |
| Files | Local folder | Private S3 bucket | Private S3 bucket, server-side encryption, versioning, no public access |
| Messaging | Off (in-app only) | Test FCM project, WhatsApp test number | Live FCM project, approved WhatsApp templates, SES |
| AI | Off, or a development key | Separate key with a low spend limit | Production key with a spend limit |
| Region | – | `ap-south-1` (Mumbai) | `ap-south-1` (Mumbai), so personal data stays in India |

Suggested shape on AWS (any equivalent works): the API as a container on ECS Fargate or App Runner (2 tasks minimum),
the Next.js web app as a container or on Vercel with the API URL set server-side, RDS PostgreSQL, S3, CloudWatch logs,
and an Application Load Balancer with an ACM certificate for `api.<domain>` and `app.<domain>`.

## API settings (environment variables)

| Setting | Variable | Notes |
| --- | --- | --- |
| Database | `ConnectionStrings__Main` | Required. Use SSL (`SSL Mode=Require`) outside development |
| Token signing key | `Jwt__SigningKey` | Required, base64, 32 bytes or more; different in each environment |
| First Super Admin | `Bootstrap__SuperAdminEmail`, `Bootstrap__SuperAdminPassword` | Used once; remove after first sign-in |
| Migrations | `Database__MigrateOnStartup` | `true` on one instance only, or run migrations as a release step |
| Behind a load balancer | `Proxy__KnownProxies__0` | The load balancer's address range, so limits apply per real client |
| Allowed origins | `Cors__Origins__0` | Only if the browser calls the API directly |
| Files | `Files__S3Bucket`, `Files__S3Region` | Bucket stays private; the API hands out short signed links. Prefer an IAM role over `Files__S3AccessKey`/`Files__S3SecretKey` |
| Phone alerts from the web app | `Channels__PublicBaseUrl` | The https address of the web app. No other account is needed: the server makes and keeps its own signing key. iPhones show alerts only after the agent adds the app to the Home Screen |
| Push for the store apps | `Channels__FcmProjectId`, `Channels__FcmServiceAccountJson` | From the Firebase project of the Android and iOS apps |
| WhatsApp | `Channels__WhatsAppPhoneNumberId`, `Channels__WhatsAppAccessToken` | Official WhatsApp Business Platform only; templates approved by Meta |
| Email | `Channels__SmtpHost`, `Channels__SmtpUser`, `Channels__SmtpPassword`, `Channels__EmailFrom` | For example Amazon SES SMTP |
| Links in messages | `Channels__PublicBaseUrl` | `https://app.<domain>` |
| AI coach, role-play, voice extraction | `Ai__ApiKey` (or `ANTHROPIC_API_KEY`), optional `Ai__Model`, `Ai__Effort` | Without a key these features use the built-in rules |

Web app: `SURESHOT_API_URL` (server-side only). Mobile app: built with `--dart-define=API_URL=https://api.<domain>`.

## Release steps

1. CI passes (copy `ci/github-actions.yml` to `.github/workflows/` to switch it on): API tests against PostgreSQL, web lint and build, Flutter analyze and test.
2. Build and push images tagged with the commit.
3. Back up the database (automatic snapshot plus a manual one before a migration).
4. Apply migrations (`dotnet ef database update` from a release job, or `Database__MigrateOnStartup=true` on a single instance).
5. Deploy the API, then the web app. Health check: `GET /health`.
6. Smoke test on the live site: sign in as a test agent, save a report, open Admin > Today.
7. Switch modules on in Admin > Settings only once they have been checked on staging.

## Backups and restore drill

- Automatic daily snapshots kept 35 days, point-in-time recovery on, S3 versioning on.
- Once a month on staging: restore last night's snapshot into a new instance, point a staging API at it, sign in and open
  Agent 360 for three agents. Write down how long the restore took; the target is under 1 hour.

## Monitoring

- Alarms: API 5xx above 1% for 5 minutes, p95 latency above 1.5 s, database CPU above 80%, free storage below 20%,
  the delivery queue growing for 30 minutes, the background worker not logging for 30 minutes.
- Logs carry no passwords, tokens, OTPs or customer details. Keep 90 days.

## Data retention

Settings under `retention.*` (Admin > Settings) control how long voice transcripts, read notifications, role-play
conversations and ended sign-ins are kept. The background worker removes them nightly. Programme records (reports,
verified business, audit log, ledgers) are kept for the programme and its statutory period.
