# Brief coverage status (27 Nov 2026, after this round)

The status of every component in [brief-coverage.md](brief-coverage.md) after this round of work.
**Done** = built, wired to the API and covered by tests. **Partial** = works, with the gap named. **Needs account** = the code is
ready and switched on by a setting once the Super Admin creates the outside account. Tests: 99 API tests on PostgreSQL, 4 Flutter
tests, web type-check and production build.

## Summary

| Area | Status |
| --- | --- |
| Platform, roles, onboarding, assessment, goals | Done |
| Daily execution, discipline, leave, calendar | Done |
| Motivation, notifications, campaigns | Done (push, WhatsApp, email need accounts) |
| Academy, webinars, queries, mentorship, community | Done (Meet/Zoom auto-links need accounts) |
| Competitions, gamification, content centre | Done |
| Performance intelligence, accountability, rewards | Done |
| AI coach, role-play, voice reporting | Done (uses Claude when an API key is set, built-in rules otherwise) |
| Reports, privacy, retention, audit | Done |
| Web admin console and agent app | Done |
| Flutter Android and iOS app | Done for agents (push needs Firebase; store submission needs store accounts) |
| Languages | Partial: 13 languages in the catalogue, English and draft Hindi switched on; the other 11 need translating in Admin > Languages |
| Load, security and restore tests | Scripts and checklists ready; they run on staging once it exists |
| Production hosting, domain, monitoring | Needs account; steps in [deployment.md](deployment.md) |

## Platform and architecture

| Component | Status |
| --- | --- |
| ASP.NET Core modular monolith, PostgreSQL, `/v1` REST | Done |
| Next.js admin console and agent PWA | Done |
| Flutter Android and iOS apps | Done: sign-in, onboarding, home with performance colour, report, voice report, academy and quizzes, AI coach, mentor queries, role-play, webinars, notifications, devices, privacy, language |
| Module switches | Done, including `role_play` and `voice_reporting` |
| Job queue with retries | Done with a PostgreSQL-backed delivery queue and a background worker (Redis is not needed at 150 agents; can be added later) |
| Private file storage with signed links | Done: local disk in development, private S3 when `Files__S3Bucket` is set |
| Separate environments, secrets outside code | Done in code; [deployment.md](deployment.md) lists every setting. Hosting needs account |
| 12 Indian languages + Urdu, admin corrections | Partial, see above |

## Roles and onboarding

| Component | Status |
| --- | --- |
| Super Admin, Admin, Partner Admin, Mentor, Agent, Department Admin, Moderator, Business Verifier, Auditor | Done |
| `reports.export` permission, audited exports | Done |
| Language first, admin-issued login, forced password change, versioned consent, profile, bulk import | Done |
| My devices with sign-out of a device | Done (web and mobile) |

## Assessment, goals, daily execution

| Component | Status |
| --- | --- |
| 184-question bank, versions, translations, admin add/edit/delete, auto-save, review, reopen | Done |
| Intelligence profile with learning preferences and recommended mentor category; agent comparison | Done |
| Goals with lock, declaration, monthly split, admin-only reset with reason | Done |
| Reverse planner using the agent's own verified conversion when there is enough history | Done |
| MDRT criteria by qualification year with a "verified" flag, MDRT dashboard | Done |
| Task definitions with weights, the brief's discipline formula, missed tasks, streak, trend | Done |
| Leave allowance and balance, emergency leave, holidays | Done |
| Calendar: week, month and year views | Done |
| Correction requests for closed reports | Done |

## Motivation and notifications

| Component | Status |
| --- | --- |
| Campaign builder with language variants, audiences, schedule, pause, cancel | Done |
| Morning/afternoon/evening, weekly and monthly messages; inactivity and milestone messages; personal pokes | Done |
| Quiet hours and channel preferences; delivery log with retries | Done |
| Push (FCM), WhatsApp Business, email | Needs account (adapters ready) |

## Learning, mentorship, community, competitions, content

| Component | Status |
| --- | --- |
| Courses, lessons, quizzes, resource fields, schedule, archive, lesson feedback | Done |
| Webinars with registration, capacity, attendance, attendance correction, recording, rating, weekly series | Done |
| Google Meet / Zoom link creation and attendance import | Needs account (links pasted by admins today) |
| Query tickets: 11 categories, priority, SLA, escalation, mentor routing, feedback | Done |
| Community comments, reactions, reporting, featuring, groups, privacy blocking | Done |
| Group competitions, caps, tie-break, eligibility, frozen rules, snapshots, audited corrections, achievements | Done |
| Content centre with approval, expiry, file upload, download/share tracking | Done |

## Performance intelligence, accountability, rewards

| Component | Status |
| --- | --- |
| Agent 360 with learning, engagement, timeline, and alerts carrying a suggested next action | Done |
| Segments, early-warning alerts, development plans, engagement score, private motivations | Done |
| Mentor effectiveness (no single ranking; business shown for context only) | Done |
| Founder executive dashboard | Done |
| Accountability policies, 8-state case workflow, append-only penalty ledger, no automatic deductions | Done |
| Reward ledger and approvals | Done |

## AI

| Component | Status |
| --- | --- |
| Coach answering only from approved material, citing sources, routing to a mentor | Done (Claude rephrases with citations when `Ai__ApiKey` is set) |
| Coach answer feedback and a "wrong answer" review queue for the content team | Done |
| Role-play with 7 customer personas, scored on 8 skills, ethics flags | Done |
| Voice reporting: consent, transcript, extraction, confirm before saving | Done (speech-to-text on the phone or browser; server transcription needs a provider) |
| Personalised learning recommendations | Done |

## Reports, privacy, data lifecycle

| Component | Status |
| --- | --- |
| The blueprint's 12 standard reports (cohort overview, agent directory, assessment, goal register, daily discipline, training attendance, query SLA, competition result, business progress, accountability register, notification delivery, audit) plus mentor effectiveness, interventions and practice, as CSV or Excel | Done |
| Download my data, correction and deletion requests | Done |
| Retention periods for voice transcripts, read notifications, role-play conversations and ended sign-ins, removed nightly | Done |
| Append-only audit log | Done |

## Testing and delivery

| Component | Status |
| --- | --- |
| API tests on real PostgreSQL, unit tests, Flutter tests, web build in CI | Done (`ci/github-actions.yml`, to be copied to `.github/workflows/`) |
| Load test (`ops/load/k6-agent-day.js`), security list (`ops/security-checklist.md`), restore drill | Ready; run on staging |
| Production deployment, monitoring, backups | Needs account; see [deployment.md](deployment.md) |
