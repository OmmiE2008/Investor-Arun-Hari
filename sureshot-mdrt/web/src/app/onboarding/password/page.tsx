"use client";

import { FormEvent, useState } from "react";
import { useRouter } from "next/navigation";
import { Brand, ErrorBox, Loading, TryAgain } from "@/components/ui";
import { api, ApiError, routeForStep, SessionResponse, setSession } from "@/lib/api";
import { useI18n } from "@/lib/i18n";
import { useSession } from "@/lib/useSession";

export default function ChangePasswordPage() {
  const router = useRouter();
  const { t } = useI18n();
  const { me, loading, error: down, retry } = useSession({ step: "change_password" });
  const [current, setCurrent] = useState("");
  const [next, setNext] = useState("");
  const [confirm, setConfirm] = useState("");
  const [error, setError] = useState<unknown>(null);
  const [busy, setBusy] = useState(false);

  async function submit(e: FormEvent) {
    e.preventDefault();
    if (next !== confirm) {
      setError(new ApiError(400, "mismatch", t("password.mismatch")));
      return;
    }
    setBusy(true);
    setError(null);
    try {
      const s = await api<SessionResponse>("/v1/auth/password/change", { method: "POST", json: { currentPassword: current, newPassword: next } });
      setSession(s);
      router.replace(routeForStep(s.nextStep, me?.kind));
    } catch (err) {
      setError(err);
    } finally {
      setBusy(false);
    }
  }

  if (down) return <main className="agent-shell"><Brand /><TryAgain error={down} onRetry={retry} /></main>;
  if (loading) return <main className="agent-shell"><Loading /></main>;
  return (
    <main className="agent-shell">
      <Brand />
      <h1>{t("password.title")}</h1>
      <p className="muted">{t("password.subtitle")}</p>
      <form className="stack" onSubmit={submit}>
        <ErrorBox error={error} />
        <label>{t("password.current")}<input type="password" autoComplete="current-password" required value={current} onChange={(e) => setCurrent(e.target.value)} /></label>
        <label>{t("password.new")}<input type="password" autoComplete="new-password" minLength={8} required value={next} onChange={(e) => setNext(e.target.value)} /></label>
        <label>{t("password.confirm")}<input type="password" autoComplete="new-password" minLength={8} required value={confirm} onChange={(e) => setConfirm(e.target.value)} /></label>
        <p className="muted">{t("password.rules")}</p>
        <button disabled={busy}>{t("common.continue")}</button>
      </form>
    </main>
  );
}
