# Brief coverage check (27 Nov 2026, before this round of work)

Every component in the master prompt (sections 1–32) and the 46-page blueprint, checked against the build at
commit `e6e716a`. **Done** = built, wired to the API and tested. **Partial** = built but missing parts the
documents ask for. **Missing** = not built. **Needs account** = code can be prepared, but it only runs once the
Super Admin creates the outside account (store, WhatsApp, Firebase, video, AI key, cloud).

The "This round" column says what this round of work changes. The status after this round is in
[brief-coverage-status.md](brief-coverage-status.md).

## Platform and architecture (prompt 3–4, blueprint 3)

| Component | Before | This round |
| --- | --- | --- |
| ASP.NET Core clean-architecture modular monolith, PostgreSQL, versioned REST `/v1` | Done | – |
| Next.js admin console and responsive agent PWA | Done | Add the missing screens below |
| Flutter Android and iOS apps | Missing | Build the Flutter app over the same API (PWA stays the fallback the brief allows) |
| Module switches (feature flags) | Done | Switches for each new module |
| Redis cache and durable job queue | Partial (in-process reminder worker, idempotent) | Durable job table with retries for campaigns, alerts, expiry and leaderboard snapshots |
| Private S3 storage with signed URLs | Missing | File service: private storage behind signed, expiring links; local disk in development, S3 once the bucket exists |
| Separate dev / staging / production, secrets outside code | Partial (env vars, no deploy) | Deployment guide and environment templates (needs cloud account) |
| 12 Indian languages + Urdu, central dictionary, admin corrections | Done (catalogue, versioned strings, admin editor; only English and draft Hindi switched on) | Language variants for notifications, content, webinars and groups |

## Roles and permissions (prompt 5, blueprint 2)

| Component | Before | This round |
| --- | --- | --- |
| Super Admin, Admin, Partner Admin, Mentor, Agent with own / assigned / cohort / all scopes | Done | – |
| Department Admin, Moderator, Business Verifier, Auditor roles | Partial (custom roles possible, not seeded) | Seed the four roles with the right permissions; Auditor is read-only |
| Backend enforcement, partners cannot grant themselves rights, MFA for sensitive roles | Done | – |
| Export needs its own permission and is audited | Partial (audited, uses reports.view) | `reports.export` permission |

## Onboarding (prompt 6, blueprint 4.1, 6.1)

| Component | Before | This round |
| --- | --- | --- |
| Language first, admin-issued login, forced password change, consent with versions, profile | Done | – |
| Bulk import CSV/XLSX with dry run, row errors, duplicates | Done (AC-01 test) | – |
| Account activate / suspend / reinstate with reason, lockout, admin password reset | Done | – |
| OTP verification | Not needed at launch (Kunal: no SMS OTP); authenticator MFA for staff | – |
| Device / session list and sign-out of a device | Partial (sessions exist, no screen) | My devices screen with sign-out |
| Completion percentage and pending sections | Done | – |

## Assessment and Agent Intelligence (prompt 7, blueprint 4.2, 7)

| Component | Before | This round |
| --- | --- | --- |
| 184 questions in 15 sections, all question types, conditional follow-ups | Done (v0.2 bank) | – |
| Versions, translations, admin add / edit / delete / move | Done | – |
| Auto-save, resume, review before submit, mandatory vs optional, why-we-ask text | Done | – |
| Reopen with audit, previous answers kept | Done | – |
| Intelligence profile: dimension scores, strengths, development areas, recommendations | Done | – |
| Learning preferences and recommended mentor category on the profile | Missing | Add both, from the personality and working-preference answers |
| Compare agents by language, experience, skill, development need | Partial (cohort averages and distributions) | Comparison table with those filters |

## Goals (prompt 8, blueprint 4.3, 8.1–8.2)

| Component | Before | This round |
| --- | --- | --- |
| Metric catalogue, draft, review, declaration, lock, monthly split | Done | – |
| Locked goals immutable, admin-only reset with reason, versions, approver, dates | Done (AC-05 test) | – |
| Reverse planner with conservative / expected / ambitious scenarios | Done | Use the agent's own verified conversion when enough data exists |
| MDRT criteria configurable by qualification year, marked verified before use | Missing (single target setting) | MDRT criteria table by year with a "verified against MDRT publication" flag; MDRT dashboard |

## Daily execution and discipline (prompt 9, blueprint 4.4, 8.3–8.6)

| Component | Before | This round |
| --- | --- | --- |
| Daily report with activity counts, deadline, grace, late flag | Done | – |
| Admin-configured task definitions (daily, weekly, monthly, recurring) with weight, priority, due time, type (checkbox, number, duration, notes, evidence) | Missing (fixed activity list) | Task definitions per cohort; agent fills tasks on Home |
| Discipline = weighted completed applicable tasks ÷ applicable weights × 100, numeric capped, "not applicable" when zero, period scores summed not averaged | Partial (different formula) | Implement the brief's formula exactly, with daily, weekly, monthly, overall, missed tasks, streak, trend |
| Leave with balance and limits, holidays, approved leave excluded, pending not excluded | Partial (no limits or balance) | Annual and monthly allowance, balance, emergency override |
| Daily, weekly, monthly, annual calendar views | Partial (month view) | Week and year views |
| Correction request for a closed report | Missing | Correction requests with admin approval keeping the original value |

## Motivation and notifications (prompt 10, blueprint 4.5, appendix A)

| Component | Before | This round |
| --- | --- | --- |
| In-app notifications, report reminders (idempotent) | Done | – |
| Campaigns: templates with language variants, audience by cohort / group / language / experience / performance band, schedule, pause, cancel | Missing (one-off broadcast only) | Campaign builder and scheduler |
| Automatic morning / afternoon / evening, weekly and monthly messages | Missing | Motivation schedule driven by templates |
| Inactivity alerts and milestone messages | Missing | From the early warning engine and achievements |
| Personal pokes from admins | Partial (broadcast to one) | Poke button on Agent 360 |
| Quiet hours and channel preferences | Missing | Preferences screen; push held during quiet hours |
| Delivery log with failures and retries | Missing | Delivery records per channel |
| Push (FCM / APNs), WhatsApp Business, email | Needs account | Provider adapters ready, switched on by settings |

## Academy and webinars (prompt 11–12, blueprint 4.6, 9.1–9.2)

| Component | Before | This round |
| --- | --- | --- |
| Courses, lessons, video, quizzes with pass mark, completion tracking | Done | – |
| Resource fields: category (15 from the brief), language, trainer, duration, publish date, schedule, archive, feedback | Partial | Add the missing fields, schedule and archive, lesson feedback |
| Webinars: trainer, language, start/end, link, audience, registration, capacity, attendance, recording, feedback, weekly fixed calendar | Partial (calendar event + join) | Webinar module with all of these and recurring weekly sessions |
| Attendance correction with audit | Missing | Admin attendance screen |
| Google Meet / Zoom link creation and attendance import | Needs account | Links pasted by admin now; adapter later |

## Queries and mentorship (prompt 13, blueprint 4.7, 9.3)

| Component | Before | This round |
| --- | --- | --- |
| Agent query with thread and mentor reply | Done | – |
| Ticket number, the 11 categories, priority, attachment, statuses Submitted → Closed, feedback | Partial | Full ticket model |
| SLA targets by priority with escalation | Missing | SLA due times and overdue escalation |
| Mentor assignment engine (expertise, language, workload) | Missing | Mentor profiles and automatic routing |
| One-to-one booking | Done | – |
| Category-wise group query sessions | Missing | Covered by webinars with a "query session" type |

## Community (prompt 14, blueprint 4.8, 9.4)

| Component | Before | This round |
| --- | --- | --- |
| Posts held until approved, moderation with reason | Done (AC-10) | – |
| Comments, reactions, reporting, request changes, feature | Partial (cheers only) | Add all of these |
| Language, experience and achievement groups, group room | Missing | Groups module shared with competitions |
| Privacy warning and blocking of phone numbers, policy numbers, medical words | Partial (warning only) | Server check that blocks likely customer data |

## Competitions and gamification (prompt 15, blueprint 4.9, 10.1–10.2)

| Component | Before | This round |
| --- | --- | --- |
| Competitions with metric, dates, individual leaderboard from verified data | Done | – |
| Group competitions and group leaderboards | Missing | From groups |
| Rules: points, weights, caps, tie-break, eligibility, published before start | Partial | Add caps, tie-break, eligibility; rules frozen once started |
| Weekly / monthly winners, leaderboard snapshots, disqualification with audit | Missing | Snapshots and audited corrections |
| Achievement badges (consistency, learning, improvement, milestone) | Missing | Achievements engine |

## Content distribution centre (prompt 16, blueprint 9.5)

| Component | Before | This round |
| --- | --- | --- |
| Library items with type, tags, language, publish, coach approval | Done | – |
| Category list from the brief, version, uploader, audience, publish and expiry dates, approval status, owner, source reference | Partial | Add all fields; automatic withdrawal on expiry; download / share tracking |
| File upload (posters, reels, PDFs) | Missing | Via the private file service |

## Performance intelligence (prompt 17, 32 B, F, G, L, O; blueprint 11)

| Component | Before | This round |
| --- | --- | --- |
| Agent 360 with profile, assessment, goal, discipline, business, notices, leave, performance colour | Done | Add learning, engagement, journey timeline, alerts, next best action |
| Reported vs verified business kept apart | Done (AC-12) | Five-step verification states, evidence, correction history |
| Segments: high potential, inactive, needs mentoring, high discipline / low conversion, high sales / weak discipline, improving, at risk | Missing | Segment engine with explanations |
| Early warning alerts with severity, reason, data, mentor, action, resolution | Missing | Alerts engine (never triggers penalties) |
| Individual development plan, editable by mentors | Missing | Development plan from the profile |
| Mentor performance dashboard | Missing | Mentor dashboard |
| Agent journey timeline | Partial (audit history) | Timeline |
| Engagement indicator separate from discipline and business | Missing | Engagement score |
| Private personal motivations | Missing | Private notes only the agent sees |
| Founder executive dashboard with cohort comparison and trends | Partial (summary) | Executive dashboard |

## Accountability and rewards (prompt 18, blueprint 10.3–10.5)

| Component | Before | This round |
| --- | --- | --- |
| Notices with acknowledge, appeal, decision by someone else | Done | – |
| Policy engine: trigger, amount or formula, maximum, evidence, notice period, response window, appeal route, authority, legal review | Missing | Policies table; monetary policies blocked until marked legally reviewed |
| Case workflow: flagged → under review → notice → response → appeal → upheld / overturned → closed, with evidence | Missing | Case engine with the 8 states |
| Penalty ledger append-only with reversals; no automatic deductions | Missing | Ledger (database rejects updates and deletes) |
| Reward ledger and reward approvals | Missing | Reward ledger |

## Administration (prompt 19, blueprint 5.3–5.4) – 34 modules

Done: login, dashboard, agent management, Agent 360, bulk onboarding, roles, question bank, assessment analytics,
goal management, reset approvals, calendar, leave, academy, query management, mentoring schedule, community
moderation, competitions, content, reports, languages, settings, audit log.
Partial: partner management (via roles and assignment), discipline analytics, notification scheduler.
Missing: motivation campaigns, webinar management, attendance management, group management, performance
intelligence, MDRT dashboard, accountability centre, appeals, rewards. **All of these are in this round.**
Search, filters, sorting, pagination and export: partial; this round adds them to the agent list and reports.

## Agent screens (prompt 20, blueprint 5.2) – 40 screens

Done: splash, language, login, change password, consent, profile, assessment intro / sections / question /
review, goal intro / entry / confirmation, home, calendar, daily tasks, activity history, discipline,
MDRT progress, academy, quiz, query centre and detail, mentor booking, community feed and create post,
challenges, leaderboard, content library, notifications, leave, accountability, profile and settings.
Missing: OTP (not needed), webinar details, recordings, post detail with comments, group room, achievements,
my reports. **All except OTP are in this round.**

## AI (prompt 23, 32 C, D, H, I; blueprint 13.4)

| Component | Before | This round |
| --- | --- | --- |
| Coach answering only from approved material with sources, routes to mentor | Done (search-based) | Plug in a language model behind the same rule (needs AI key); feedback and "wrong answer" queue |
| Role-play simulator with 7 customer personas, scored on 8 skills | Missing | Simulator with scripted personas now, language model when the key is set |
| Voice reporting with consent, transcription, extraction, confirmation | Missing | Voice entry on the daily report (browser speech), confirm before save |
| Personalised learning recommendations | Partial (from coaching rules) | Recommend from skill gaps, recent activity and queries |

## Reports, privacy, data lifecycle (prompt 24, 26, 32 N; blueprint 11.3, 12.5, 15)

| Component | Before | This round |
| --- | --- | --- |
| CSV export of agents | Done | – |
| The 14 standard reports with CSV and Excel export | Partial | All standard reports, CSV and XLSX |
| Download my data, deletion request workflow, retention settings | Missing | Data requests module |
| Audit log append-only, critical actions logged | Done (AC-14) | – |

## Testing and delivery (prompt 27–29, blueprint 17)

| Component | Before | This round |
| --- | --- | --- |
| API tests against real PostgreSQL, unit tests, browser e2e | Done (46 tests) | Tests for every new module |
| Load test, security test, restore drill | Missing | k6 load script and security test list (run on staging) |
| Production deployment, monitoring, backups | Needs account | Deployment guide |
