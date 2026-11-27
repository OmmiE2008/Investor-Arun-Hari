# Security test list (run on staging before go-live, then quarterly)

Automated coverage already in `backend/tests`: scope isolation (AC-09), onboarding gate, MFA for sensitive roles, lockout,
token refresh reuse, privacy guard on posts and notes, append-only audit and ledgers, export permission, data requests.

Manual or tool-assisted checks on staging:

1. **Authentication**: lockout after the set number of failures; temporary password expiry; MFA cannot be skipped for Super Admin,
   Admin and Partner Admin; a signed-out device (More > My devices) loses access at its next request; password change signs out other devices.
2. **Authorisation**: with a mentor and a partner admin account, try every `/v1/admin/*` URL from the OpenAPI list for agents outside
   their scope (expect 403/404); try changing another agent's report, goal, query and privacy request by id.
3. **Input**: OWASP ZAP baseline scan of `app.` and `api.`; CSV export opened in Excel shows formulas as text; uploads reject
   executables and oversize files; community posts and notes with phone, Aadhaar, PAN and policy numbers are blocked.
4. **Transport and headers**: TLS 1.2+, HSTS, no mixed content; cookies `Secure`, `HttpOnly`, `SameSite`; CORS limited to the app.
5. **Secrets**: none in the repository (`git grep -i -E "key|secret|password"` reviewed), none in logs, keys rotated after staff changes.
6. **Files**: S3 bucket blocks public access; signed links expire; another agent's file id returns 404.
7. **AI**: coach refuses to answer outside approved material; role-play flags guaranteed-return and pressure-selling lines;
   no customer details are sent to the model (privacy guard runs first).
8. **Mobile**: release build uses https only; refresh token stored in Keychain/Keystore; no tokens in device logs.
9. **Load**: `ops/load/k6-agent-day.js` with 150 agents meets its thresholds.
10. **Restore drill**: as in `docs/deployment.md`.

Record findings, owner and fix date in the release notes.
