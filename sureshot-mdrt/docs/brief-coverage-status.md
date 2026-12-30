# Brief coverage status: item by item (27 Nov 2026, second full recheck)

This page checks every item in the uploaded prompt (sections 1 to 32) and the two specification files (functional
requirements, screen lists, acceptance criteria and notification catalogue) against the code in this folder.

- **Done**: built, wired to the API, reachable from a screen, and covered by tests where it has logic.
- **Partial**: works, with the gap named in the same row.
- **Needs account**: the code is ready; it switches on with a setting once the Super Admin creates the outside account.

Verification for this pass: 105 API tests passing on real PostgreSQL (plus the new reliability tests), 6 Flutter tests,
`flutter analyze` clean apart from existing deprecation notes, web type-check and `next build` passing, and a route scan
showing that every admin API endpoint now has a web screen.

## What this recheck found and fixed

The first coverage page grouped items by area. Checking item by item showed several features that had an API but no screen,
or no screen on the phone. These are now built:

| Gap found | Now built |
| --- | --- |
| Admin had no screen for daily task definitions or correction approvals | Admin > Daily tasks (add, edit, retire tasks; approve or reject corrections) |
| Community moderation actions (report resolution, feature, archive, delete comment) had no admin screen | Admin > Community |
| Staff list, role add/revoke, agent assignment, MFA reset, permission matrix editing | Admin > Staff (list and role matrix) |
| Agent 360 tools: timeline, goal history and admin-raised reset, plan editor, learning profile, practice, poke, emergency leave, access | Tools tabs in the Agent 360 drawer, and a full page at Admin > Agents > agent |
| Competition rules fields, corrections, snapshots, groups; accountability ledger, legal review, evidence; reward ledger; mentor list and assignment; library metadata and approvals; academy archive and ratings; segments and compare; consent publishing; group members | Added to the existing admin pages |
| Agent web had no pages for tasks, discipline, history, MDRT, community post detail, groups, achievements, accountability, settings | Added under the agent app |
| Phone app had no assessment, goals, tasks, discipline, history, calendar, leave, community, groups, competitions, achievements, library, notices or settings | Added (`programme.dart`, `engage.dart`) and wired into More with module switches |
| Lifecycle notifications N-001 to N-005, N-007, N-009, N-016 were not sent automatically | New lifecycle job, sent once each, runs in the background worker |
| Evidence files could be attached by someone other than their owner | Ownership check added, with a test |
| No request ID for tracing errors; no alert on sign-in from a new device | `X-Request-Id` on every response and in server-error bodies; new-device security notification and audit entry |
| Quiet hours and deadlines were saved with a local offset | All times now stored in UTC, with a test |

## Prompt sections 1 to 32

| # | Section | Status | Notes |
| --- | --- | --- | --- |
| 1 | Your role | Done | Architecture, plan and code delivered |
| 2 | Business background (12 programme pillars) | Done | Each pillar maps to a module below |
| 3 | Platform requirements (mobile, web, admin, 12 languages, offline-tolerant, scalable) | Partial | All built; 11 of 13 languages need translating in Admin > Languages; Hindi needs a native review |
| 4 | Technology stack | Done | Flutter, Next.js, ASP.NET Core, PostgreSQL, S3, FCM adapter, WhatsApp adapter, RAG coach. Redis not used at 150 agents (PostgreSQL queue instead) |
| 5 | Roles and permissions | Done | 9 roles, permission matrix editable in Admin > Staff |
| 6 | Agent onboarding (10 steps) | Done | Language, login, verification, consent, profile, assessment, summary, goals, confirm, calendar active |
| 7 | 184-question assessment | Done | Versions, translations, conditions, save/resume, review, reopen, analytics; on web and phone |
| 8 | Annual goal commitment | Done | 8-step flow, one-time lock, versioned reset with reason and approver; on web and phone |
| 9 | Daily execution and discipline calendar | Done | Tasks, weights, cutoff, late/missed, leave, holidays, formula, streak, calendar views, corrections |
| 10 | Motivation engine | Done | Campaigns, time slots, triggers, pokes, quiet hours. Push/WhatsApp/email need accounts |
| 11 | Training academy | Done | Courses, lessons, quizzes, progress, certificates (printable page) |
| 12 | Webinars and live training | Partial | All built; Meet/Zoom link creation and attendance import need accounts (links pasted today) |
| 13 | Query management and mentorship | Partial | All built; agents cannot attach files to a query yet (staff can) |
| 14 | Community and experience sharing | Partial | All built; post attachments not supported yet (text posts) |
| 15 | Competitions and gamification | Done | Individual and group, caps, tie-break, frozen rules, snapshots, corrections, achievements |
| 16 | Content distribution centre | Done | Approval, language, version, expiry, download/share tracking |
| 17 | Performance intelligence: Agent 360 | Done | 360 view, segments, alerts with next action, plans, compare, mentor dashboard |
| 18 | Accountability, penalties, rewards | Done | Policies, 8-state cases, legal review, append-only ledger, appeals, rewards ledger. Policy wording needs legal review |
| 19 | Administration dashboard (34 modules) | Done | See AD01 to AD34 below |
| 20 | Agent application screens (40) | Done | See A01 to A40 below |
| 21 | Database architecture | Done | EF Core migrations, audit columns, soft delete, append-only ledgers |
| 22 | API development | Done | `/v1` REST, validation, problem details, request IDs, rate limits, OpenAPI |
| 23 | AI assistant | Done | Answers only from approved material with citations; Claude used when `Ai__ApiKey` is set, rules otherwise |
| 24 | Security and privacy | Done | MFA for staff, hashed passwords, private files with signed links, consent versions, data export/deletion, retention, new-device alert |
| 25 | Design system and UX | Done | Shared tokens, Indian scripts, no pop-ups in admin, mobile-first agent screens |
| 26 | Analytics and reporting | Partial | 15 reports as CSV/XLSX; PDF export and scheduled report emails not built |
| 27 | Quality assurance | Partial | Automated tests done; load, security and restore runs need a staging server |
| 28 | Implementation roadmap | Done | In `programme-plan` and [deployment.md](deployment.md) |
| 29 | Required deliverables | Done | Code, architecture, API docs, test and deployment guides, demo |
| 30 | Development rules | Done | No secrets in code, feature switches, audit on admin actions |
| 31 | First task (plan before coding) | Done | Plan and open questions delivered before build |
| 32 | Advanced intelligence and execution | Done | Learning profile, reverse planner, early warnings, engagement score, role-play, voice reporting |

## Functional requirements

| ID range | Status | Gaps |
| --- | --- | --- |
| FR-AUTH-001 to 008 | Done | FR-AUTH-007 SMS one-time codes need an SMS account; staff use authenticator codes today |
| FR-ASMT-001 to 009 | Done | |
| FR-GOAL-001 to 008 | Done | |
| FR-EXEC-001 to 009 | Done | FR-EXEC-002 file evidence on web; the phone takes evidence as notes until a file picker is added |
| FR-NOTIF-001 to 007 | Done | FR-NOTIF-004 WhatsApp and push need accounts |
| FR-ACA-001 to 007 | Done | FR-ACA-004 provider attendance import needs Meet/Zoom accounts; manual attendance works |
| FR-MENT-001 to 007 | Partial | FR-MENT-004 agent-side attachments not built |
| FR-COM-001 to 007 | Partial | FR-COM-001 post attachments not built |
| FR-GAME-001 to 006 | Done | |
| FR-PERF-001 to 008 | Partial | FR-PERF-008 PDF export not built (CSV and XLSX are) |

## Agent screens A01 to A40

| Screen | Web | Phone | Notes |
| --- | --- | --- | --- |
| A01 Splash | Done | Done | |
| A02 Language | Done | Done | |
| A03 Login | Done | Done | Forgot password sends the agent to their admin |
| A04 OTP / verification | Partial | Partial | Authenticator codes for staff; SMS codes need an account |
| A05 Change password | Done | Done | |
| A06 Consent | Done | Done | |
| A07 Profile | Done | Done | |
| A08 to A11 Assessment intro, sections, question, review | Done | Done (new) | |
| A12 to A14 Goal intro, entry, confirmation | Done | Done (new) | |
| A15 Home | Done | Done | |
| A16 Calendar | Done | Done (new) | |
| A17 Daily tasks | Done (new) | Done (new) | Phone evidence as notes |
| A18 Activity history | Done (new) | Done (new) | With correction requests |
| A19 Discipline | Done (new) | Done (new) | |
| A20 MDRT progress | Done (new) | Done | |
| A21 to A24 Academy, webinar, recordings, quiz | Done | Done | |
| A25 to A26 Query centre and detail | Done | Done | Agent attachments not built |
| A27 Mentor booking | Done | Done | |
| A28 to A30 Community feed, create post, post detail | Done (new detail) | Done (new) | Text posts only |
| A31 to A32 Challenges and leaderboard | Done | Done (new) | |
| A33 Group room | Done (new) | Done (new) | |
| A34 Content library | Done | Done (new) | |
| A35 Achievements | Done (new) | Done (new) | Certificate as printable page |
| A36 Notifications | Done | Done | |
| A37 Leave | Done | Done (new) | |
| A38 Accountability | Done (new) | Done (new) | |
| A39 My reports | Partial | Partial | Summaries in history and discipline; no per-period download for agents |
| A40 Profile and settings | Done (new) | Done (new) | |

## Admin screens AD01 to AD34

| Screen | Status | Where |
| --- | --- | --- |
| AD01 Admin login with MFA | Done | Login, onboarding MFA |
| AD02 Master dashboard | Done | Admin home |
| AD03 Agent management | Done | Agents |
| AD04 Agent 360 | Done (tools added) | Agents drawer and agent page |
| AD05 Bulk onboarding | Done | Import |
| AD06 Partner management | Done | Cohorts and Staff (partner admin role scoped to cohorts) |
| AD07 RBAC | Done (new) | Staff > Roles |
| AD08 Question bank | Done | Assessment |
| AD09 Assessment analytics | Done | Assessment |
| AD10 Goal management | Done | Goals |
| AD11 Goal reset approvals | Done | Goals, Approvals |
| AD12 Calendar management | Done (new task screen) | Calendar, Daily tasks |
| AD13 Leave management | Done | Calendar, Approvals |
| AD14 Discipline analytics | Done | Daily tasks, Reports |
| AD15 Motivation campaigns | Done | Engagement |
| AD16 Notification scheduler | Done | Engagement delivery log |
| AD17 Academy management | Done | Academy |
| AD18 Webinar management | Done | Webinars |
| AD19 Attendance | Partial | Webinars; provider import needs account |
| AD20 Query management | Done | Mentoring |
| AD21 Mentorship schedule | Done (mentor list added) | Mentoring |
| AD22 Community moderation | Done (new) | Community, Approvals |
| AD23 Competition management | Done (rules, corrections, snapshots added) | Competitions |
| AD24 Group management | Done (members added) | Groups |
| AD25 Content management | Done (metadata and approvals added) | Library |
| AD26 Performance intelligence | Done (segments, compare added) | Intelligence |
| AD27 MDRT dashboard | Done | Intelligence |
| AD28 Accountability centre | Done (ledger, legal review added) | Accountability |
| AD29 Appeals | Done | Accountability, Notices |
| AD30 Rewards | Done (ledger added) | Rewards |
| AD31 Reports | Partial | Reports; no PDF or scheduled emails |
| AD32 Language manager | Done | Languages |
| AD33 System settings | Done | Settings, Switches |
| AD34 Audit logs | Done | Audit |

## Acceptance criteria AC-01 to AC-16

| ID | Test | Status |
| --- | --- | --- |
| AC-01 | Bulk import 150 agents | Done, tested |
| AC-02 | First login | Done, tested |
| AC-03 | Assessment save/resume | Done, tested |
| AC-04 | Assessment submit | Done, tested |
| AC-05 | Goal one-time rule | Done, tested |
| AC-06 | Daily report | Done, tested |
| AC-07 | Leave effect | Done, tested |
| AC-08 | Notification language | Done, tested |
| AC-09 | Partner permissions | Done, tested |
| AC-10 | Community moderation | Done, tested |
| AC-11 | Competition integrity | Done, tested |
| AC-12 | Business verification | Done, tested |
| AC-13 | Penalty appeal | Done, tested |
| AC-14 | Audit trace | Done, tested |
| AC-15 | Language rendering | Partial: Indian fonts render; 11 languages need translated strings |
| AC-16 | Recovery | Ready: restore drill script; runs on staging |

## Notifications N-001 to N-020

| ID | Event | Status |
| --- | --- | --- |
| N-001 | Welcome | Done (new, lifecycle job) |
| N-002 | Assessment pending | Done (new, every 3 days) |
| N-003 | Assessment submitted | Done (new, agent and staff) |
| N-004 | Goal commitment pending | Done (new, every 3 days) |
| N-005 | Goal locked | Done (new) |
| N-006 | Daily plan | Done (morning campaign slot) |
| N-007 | Task due | Done (new, 30 minutes before) |
| N-008 | Daily report pending | Done |
| N-009 | Daily report missed | Done (new, agent, mentor and staff digest) |
| N-010 | Weekly webinar | Done (day before and at start) |
| N-011 | Webinar changed | Done |
| N-012 | Query assigned | Done |
| N-013 | Query response | Done |
| N-014 | Query overdue | Done (escalation levels) |
| N-015 | Post approved/rejected | Done |
| N-016 | Competition launched | Done (new) |
| N-017 | Achievement unlocked | Done |
| N-018 | Leave decision | Done |
| N-019 | Accountability notice | Done |
| N-020 | Appeal decision | Done |

All are in-app today and are sent once each. Push, WhatsApp and email copies go out once those accounts are added.

## Standard reports

Cohort overview, agent directory, assessment, goal register, daily discipline, training attendance, query SLA, competition
result, business progress, accountability register, notification delivery and audit, plus mentor effectiveness,
interventions and practice. **Done** as CSV and XLSX; PDF not built.

## Engagement, rewards and dead ends (30 Dec 2026)

| Area | What was added |
|---|---|
| Points and levels | Module `points`. Seven ways to earn, six levels, a weekly league and a reward shop. The ledger cannot be edited, and a refused reward gives the points back |
| Messages by hand | Admin > Messages > Send now: choose a group or named agents, see who gets it, add bonus points |
| Automatic messages | Admins create, change, switch on and end them in the app. All starter messages are off until switched on |
| Phone alerts | Web Push from the web app without outside accounts. The store apps still need Firebase |
| Sound and vibration | Web and phone app, with a switch for each. iPhone browsers have no vibration for web pages |
| Fallbacks | A screen that cannot load offers "Try again". A lost connection no longer signs anyone out. A daily report sent offline waits on the phone and goes out by itself |
| Dead ends | Alerts that led to missing pages, missing-page and error screens, and old links |

## Still open

1. **File attachments on the phone and for agent posts and queries.** Needs a file-picker package and an upload step; the
   server already stores private files.
2. **PDF export** of reports. Certificates have a printable page today.
3. **Scheduled report emails** (AD31).
4. **Outside accounts**: Firebase push for the store apps, WhatsApp Business, email, SMS codes, Meet/Zoom, Claude API key, S3, hosting and domain.
   Steps are in [deployment.md](deployment.md).
5. **Translations**: 11 languages to translate; Hindi needs a native speaker's review.
6. **Legal review** of accountability policies and consent wording.
7. **Staging runs** of the load test, security checklist and restore drill.
