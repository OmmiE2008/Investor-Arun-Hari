"use client";

import { FormEvent, useEffect, useState } from "react";
import Link from "next/link";
import { useRouter } from "next/navigation";
import { Brand, ErrorBox } from "@/components/ui";
import { api, getMe, routeForStep, SessionResponse, setSession } from "@/lib/api";
import { useI18n } from "@/lib/i18n";

export default function LoginPage() {
  const router = useRouter();
  const { t, locale } = useI18n();
  const [identifier, setIdentifier] = useState("");
  const [password, setPassword] = useState("");
  const [mfaToken, setMfaToken] = useState<string | null>(null);
  const [code, setCode] = useState("");
  const [error, setError] = useState<unknown>(null);
  const [ended, setEnded] = useState(false);
  useEffect(() => { setEnded(new URLSearchParams(window.location.search).has("ended")); }, []);
  const [busy, setBusy] = useState(false);

  async function finish(s: SessionResponse) {
    setSession(s);
    const me = await getMe();
    router.replace(routeForStep(me.nextStep, me.kind));
  }

  async function submit(e: FormEvent) {
    e.preventDefault();
    setBusy(true);
    setError(null);
    try {
      if (mfaToken) {
        await finish(await api<SessionResponse>("/v1/auth/mfa/verify", { method: "POST", json: { mfaToken, code, deviceName: navigator.userAgent.slice(0, 100) } }));
        return;
      }
      const s = await api<SessionResponse>("/v1/auth/login", { method: "POST", json: { identifier, password, locale, deviceName: navigator.userAgent.slice(0, 100) } });
      if (s.status === "mfa_required") setMfaToken(s.mfaToken!);
      else await finish(s);
    } catch (err) {
      setError(err);
    } finally {
      setBusy(false);
    }
  }

  return (
    <main className="agent-shell">
      <Brand />
      <h1>{mfaToken ? t("mfa.title") : t("login.title")}</h1>
      <form className="stack" onSubmit={submit}>
        {ended && !error && <div className="alert info">{t("login.ended")}</div>}
        <ErrorBox error={error} />
        {!mfaToken ? (
          <>
            <label>
              {t("login.identifier")}
              <input autoComplete="username" required value={identifier} onChange={(e) => setIdentifier(e.target.value)} />
            </label>
            <label>
              {t("login.password")}
              <input type="password" autoComplete="current-password" required value={password} onChange={(e) => setPassword(e.target.value)} />
            </label>
          </>
        ) : (
          <label>
            {t("mfa.code")}
            <input inputMode="numeric" autoComplete="one-time-code" pattern="[0-9 ]{6,7}" required autoFocus value={code} onChange={(e) => setCode(e.target.value)} />
          </label>
        )}
        <button disabled={busy}>{mfaToken ? t("common.continue") : t("login.submit")}</button>
        {!mfaToken && (
          <>
            <p className="muted">{t("login.forgot")}</p>
            <Link href="/request-access">{t("login.request_access")}</Link>
            <Link href="/" className="muted">{t("lang.title")}</Link>
          </>
        )}
      </form>
    </main>
  );
}
