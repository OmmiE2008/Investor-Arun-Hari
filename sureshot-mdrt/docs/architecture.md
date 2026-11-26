# Architecture (sprint 1)

This follows the approved build plan: one ASP.NET Core modular monolith holds every business rule; the
Next.js web app (agent PWA and admin) and, later, the Flutter apps are thin clients over the same API.

## Backend layout (clean architecture)

| Project | Holds | Depends on |
| --- | --- | --- |
| `Sureshot.Domain` | Entities and pure rules: users, roles, scopes, cohorts, enrolments, consent, audit, identifier and password rules | nothing |
| `Sureshot.Application` | Use cases: sign-in, onboarding, access control, admin services, import, translations, module switches | Domain |
| `Sureshot.Infrastructure` | PostgreSQL (EF Core), migrations, seeding, password hashing, JWT, TOTP, Data Protection | Application |
| `Sureshot.Api` | HTTP endpoints, authentication, onboarding gate, rate limits, error mapping | Infrastructure |
| `Sureshot.Tests` | Unit tests and API tests against a real throwaway PostgreSQL database | Api |

Database schemas separate the modules: `core` (identity, roles, consent, settings), `programme` (cohorts,
enrolments), `i18n` (languages and strings), `audit` (append-only log). Later modules add their own schemas.

## Security model

- **Sign-in** by mobile number, email or login ID with an admin-issued temporary password that must be
  changed at first sign-in and expires after 7 days (setting). Passwords are hashed with PBKDF2 (210,000 rounds).
- **Sessions**: 15-minute access tokens (JWT) and 30-day refresh tokens that rotate on every use. The web
  app keeps the refresh token in an httpOnly cookie, never in JavaScript. Presenting a rotated token more
  than 60 seconds after rotation ends the whole device session (theft detection); within 60 seconds it is
  treated as a lost response and the session continues.
- **Every request** re-checks the account: suspension, password reset, role change or sign-out take effect at once.
- **Lockout**: 5 failed attempts in 15 minutes lock the account for 15 minutes (settings); admins can unlock with a reason.
- **Authenticator (TOTP) MFA** is required for the Super Admin and for any role holding approve, configure
  or export rights. Role changes need a fresh authenticator code, and nobody can change their own roles.
- **Authorisation** is permission + scope (own, assigned, cohort, all), checked in one place
  (`AccessService`). Agents outside the caller's scope answer 404, so their existence is not revealed.
- **Onboarding gate**: password, then authenticator (staff), then consent, then profile (agents). Calling a
  later step's API early returns 403 with the step still owed.
- **Audit log** is append-only: a database trigger rejects updates, deletes and truncation.
- **Secrets** are never in the repository: connection string, JWT key and the first Super Admin come from
  environment variables or the secret store.

## Module switches

Every module has a switch (`Admin > Module switches`). Sprint 1 switches on `onboarding` and
`access_requests`; every other module is off until its acceptance tests pass. Switching needs a reason and is audited.

## Languages

All 13 languages from the blueprint are in the catalogue. English and Hindi are on; the Hindi strings are a
first draft that needs a native-speaker review. Others switch on once reviewed. Each string is versioned;
only approved versions are served, and missing ones fall back to English (flagged in the response).
