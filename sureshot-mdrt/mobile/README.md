# Mobile (Flutter)

The agent app for Android and iOS. It talks to the same API as the web app, so every rule (feature switches,
cohort visibility, report deadlines, permissions) is enforced on the server.

## What is in it

- Sign in with mobile, email or agent ID and the admin-issued password, with MFA when the account needs it.
- First-run steps: change password, consent, profile.
- Home: programme day, green/orange/red performance band (the app bar takes the band colour), next action, discipline, MDRT progress, events.
- Report: tap counters for calls, prospects, meetings, presentations and policies, premium, save. Voice entry when the `voice_reporting` module is on.
- Voice report: consent first, the phone turns speech into text (`speech_to_text`), the server reads the numbers, the agent checks them before they are saved.
- Learn: academy courses, lessons and quizzes; AI coach (when `ai_coach` is on) with sources and "ask my mentor".
- Mentor: ask by category, follow the thread, reply, rate a resolved answer.
- More: notifications, AI role-play practice (`role_play`), webinars (`academy`), privacy requests (export, correction, deletion), language, sign out.
- Strings: English ships in `assets/i18n/en.json` (copied from `web/src/lib/en-fallback.json`); other languages load from `/v1/i18n/{locale}`, so admins edit them once for web and mobile. Urdu is laid out right to left.
- Tokens: the refresh token is kept in the platform keychain/keystore (`flutter_secure_storage`), the access token only in memory.

## Build and run

```bash
flutter pub get
flutter test
# Android emulator talking to a local API (10.0.2.2 is the host machine):
flutter run --dart-define=API_URL=http://10.0.2.2:5080
# Release builds must use https:
flutter build appbundle --dart-define=API_URL=https://api.your-domain.in
flutter build ipa --dart-define=API_URL=https://api.your-domain.in
```

Debug Android builds allow plain http so a local API works; release builds do not.
Microphone and speech-recognition permission texts are in `android/app/src/main/AndroidManifest.xml` and `ios/Runner/Info.plist`.

## Before store submission

- Set the application ID / bundle ID (currently `in.sureshot.sureshot_mdrt`) and signing keys under the Super Admin's store accounts.
- Replace the default launcher icons (`flutter_launcher_icons` or by hand) with the SURESHOT artwork.
- Push notifications (optional next step): add Firebase to both platforms (`flutterfire configure`), add `firebase_messaging`,
  and register the device token with the API. The server already records notifications; the web app shows them today.
- Keep `assets/i18n/en.json` in step with the web fallback: `cp ../web/src/lib/en-fallback.json assets/i18n/en.json`.
