"use client";

import { FormEvent, useState } from "react";
import Link from "next/link";
import { Brand, ErrorBox, fieldErrors } from "@/components/ui";
import { api } from "@/lib/api";
import { useI18n } from "@/lib/i18n";

export default function RequestAccessPage() {
  const { t, locale } = useI18n();
  const [form, setForm] = useState({ fullName: "", mobile: "", email: "", city: "", agencyCode: "", inviteCode: "" });
  const [error, setError] = useState<unknown>(null);
  const [done, setDone] = useState(false);
  const [busy, setBusy] = useState(false);
  const errs = fieldErrors(error);
  const set = (k: keyof typeof form) => (e: React.ChangeEvent<HTMLInputElement>) => setForm({ ...form, [k]: e.target.value });

  async function submit(e: FormEvent) {
    e.preventDefault();
    setBusy(true);
    setError(null);
    try {
      await api("/v1/access-requests", { method: "POST", json: { ...form, email: form.email || null, locale } });
      setDone(true);
    } catch (err) {
      setError(err);
    } finally {
      setBusy(false);
    }
  }

  return (
    <main className="agent-shell">
      <Brand />
      <h1>{t("request.title")}</h1>
      <p className="muted">{t("request.subtitle")}</p>
      {done ? (
        <div className="stack">
          <div className="alert ok">{t("request.done")}</div>
          <Link href="/login">{t("login.title")}</Link>
        </div>
      ) : (
        <form className="stack" onSubmit={submit}>
          <ErrorBox error={error} />
          <label>{t("request.full_name")}<input required value={form.fullName} onChange={set("fullName")} />{errs.fullName && <span className="field-error">{errs.fullName}</span>}</label>
          <label>{t("request.mobile")}<input required inputMode="tel" value={form.mobile} onChange={set("mobile")} />{errs.mobile && <span className="field-error">{errs.mobile}</span>}</label>
          <label>{t("request.email")} ({t("common.optional")})<input type="email" value={form.email} onChange={set("email")} />{errs.email && <span className="field-error">{errs.email}</span>}</label>
          <label>{t("request.city")}<input value={form.city} onChange={set("city")} /></label>
          <label>{t("request.agency_code")}<input value={form.agencyCode} onChange={set("agencyCode")} /></label>
          <label>{t("request.invite_code")}<input required value={form.inviteCode} onChange={set("inviteCode")} />{errs.inviteCode && <span className="field-error">{errs.inviteCode}</span>}</label>
          <button disabled={busy}>{t("request.submit")}</button>
          <Link href="/login">{t("common.back")}</Link>
        </form>
      )}
    </main>
  );
}
