"use client";

import Link from "next/link";
import { useEffect, useState } from "react";
import { ErrorBox } from "@/components/ui";
import { Skeleton, useAgent, useLoad } from "@/components/agent/shell";
import { api } from "@/lib/api";
import { useI18n } from "@/lib/i18n";

type Prefs = { quietFrom?: string; quietTo?: string; push: boolean; email: boolean; whatsApp: boolean; whatsAppOptInAt?: string; mutedCategories: string[] };
const CATS = ["Motivation", "Reminder", "Recognition", "Report", "Announcement", "Poke"];

/** A07 Profile and A40 Profile and settings: personal details, communication preferences and quiet hours, password, devices, consent and support. */
export default function SettingsPage() {
  const { t } = useI18n();
  const { me, toast } = useAgent();
  const prefs = useLoad<Prefs>("/v1/me/preferences");
  const [p, setP] = useState<Prefs | null>(null);
  useEffect(() => { if (prefs.data) setP(prefs.data); }, [prefs.data]);
  const pr = me.profile;
  const [f, setF] = useState({ fullName: me.fullName, city: pr?.city ?? "", state: pr?.state ?? "", agencyCode: pr?.agencyCode ?? "", branch: pr?.branch ?? "", division: pr?.division ?? "", yearsAsAgent: pr?.yearsAsAgent?.toString() ?? "" });
  const [pw, setPw] = useState({ currentPassword: "", newPassword: "", confirm: "" });
  const [err, setErr] = useState<{ prof?: unknown; prefs?: unknown; pw?: unknown }>({});
  return (
    <div className="stack">
      <h2 style={{ margin: 0 }}>{t("set.title")}</h2>

      <section className="card stack" style={{ gap: 8 }}>
        <strong>{t("set.profile")}</strong>
        <label>{t("set.name")}<input value={f.fullName} onChange={(e) => setF({ ...f, fullName: e.target.value })} /></label>
        <div className="grid-2">
          <label>{t("set.city")}<input value={f.city} onChange={(e) => setF({ ...f, city: e.target.value })} /></label>
          <label>{t("set.state")}<input value={f.state} onChange={(e) => setF({ ...f, state: e.target.value })} /></label>
          <label>{t("set.agency")}<input value={f.agencyCode} onChange={(e) => setF({ ...f, agencyCode: e.target.value })} /></label>
          <label>{t("set.branch")}<input value={f.branch} onChange={(e) => setF({ ...f, branch: e.target.value })} /></label>
          <label>{t("set.division")}<input value={f.division} onChange={(e) => setF({ ...f, division: e.target.value })} /></label>
          <label>{t("set.years")}<input type="number" min={0} max={60} value={f.yearsAsAgent} onChange={(e) => setF({ ...f, yearsAsAgent: e.target.value })} /></label>
        </div>
        <div className="muted" style={{ fontSize: "0.78rem" }}>{t("set.contact", { contact: me.mobile ?? me.email ?? me.loginId ?? "" })}</div>
        <ErrorBox error={err.prof} />
        <button onClick={async () => {
          try { await api("/v1/me/profile", { method: "PATCH", json: { ...f, yearsAsAgent: f.yearsAsAgent ? Number(f.yearsAsAgent) : null } }); toast(t("common.saved")); setErr({}); } catch (e) { setErr({ prof: e }); }
        }}>{t("common.save")}</button>
      </section>

      <section className="card stack" style={{ gap: 8 }}>
        <strong>{t("set.notifications")}</strong>
        {!p ? <Skeleton h={120} /> : <>
          <div className="grid-2">
            <label>{t("set.quiet_from")}<input type="time" value={p.quietFrom?.slice(0, 5) ?? ""} onChange={(e) => setP({ ...p, quietFrom: e.target.value || undefined })} /></label>
            <label>{t("set.quiet_to")}<input type="time" value={p.quietTo?.slice(0, 5) ?? ""} onChange={(e) => setP({ ...p, quietTo: e.target.value || undefined })} /></label>
          </div>
          <label className="row" style={{ gap: 8 }}><input type="checkbox" checked={p.push} onChange={(e) => setP({ ...p, push: e.target.checked })} />{t("set.push")}</label>
          <label className="row" style={{ gap: 8 }}><input type="checkbox" checked={p.email} onChange={(e) => setP({ ...p, email: e.target.checked })} />{t("set.email")}</label>
          <label className="row" style={{ gap: 8 }}><input type="checkbox" checked={p.whatsApp} onChange={(e) => setP({ ...p, whatsApp: e.target.checked })} />{t("set.whatsapp")}</label>
          <div className="muted" style={{ fontSize: "0.78rem" }}>{t("set.whatsapp_help")}</div>
          <div className="eyebrow">{t("set.mute")}</div>
          <div className="row" style={{ flexWrap: "wrap", gap: 6 }}>
            {CATS.map((c) => {
              const muted = p.mutedCategories.includes(c);
              return <button key={c} className={`small ${muted ? "secondary" : ""}`} aria-pressed={!muted} onClick={() => setP({ ...p, mutedCategories: muted ? p.mutedCategories.filter((x) => x !== c) : [...p.mutedCategories, c] })}>{muted ? "🔕" : "🔔"} {t(`ncat.${c}`)}</button>;
            })}
          </div>
          <ErrorBox error={err.prefs} />
          <button onClick={async () => {
            try {
              await api("/v1/me/preferences", { method: "PUT", json: { ...p, quietFrom: p.quietFrom ? p.quietFrom.slice(0, 5) + ":00" : null, quietTo: p.quietTo ? p.quietTo.slice(0, 5) + ":00" : null } });
              toast(t("common.saved")); prefs.reload(); setErr({});
            } catch (e) { setErr({ prefs: e }); }
          }}>{t("common.save")}</button>
        </>}
      </section>

      <section className="card stack" style={{ gap: 8 }}>
        <strong>{t("set.password")}</strong>
        <label>{t("set.current_pw")}<input type="password" autoComplete="current-password" value={pw.currentPassword} onChange={(e) => setPw({ ...pw, currentPassword: e.target.value })} /></label>
        <label>{t("set.new_pw")}<input type="password" autoComplete="new-password" value={pw.newPassword} onChange={(e) => setPw({ ...pw, newPassword: e.target.value })} /></label>
        <label>{t("set.confirm_pw")}<input type="password" autoComplete="new-password" value={pw.confirm} onChange={(e) => setPw({ ...pw, confirm: e.target.value })} /></label>
        {pw.confirm && pw.confirm !== pw.newPassword && <div className="field-error">{t("set.pw_mismatch")}</div>}
        <div className="muted" style={{ fontSize: "0.78rem" }}>{t("set.pw_rules")}</div>
        <ErrorBox error={err.pw} />
        <button disabled={!pw.currentPassword || pw.newPassword.length < 8 || pw.newPassword !== pw.confirm} onClick={async () => {
          try { await api("/v1/auth/password/change", { method: "POST", json: { currentPassword: pw.currentPassword, newPassword: pw.newPassword } }); setPw({ currentPassword: "", newPassword: "", confirm: "" }); toast(t("set.pw_changed")); setErr({}); } catch (e) { setErr({ pw: e }); }
        }}>{t("set.change_pw")}</button>
      </section>

      <div className="list">
        <Link href="/more/devices" style={{ color: "inherit" }}><div className="grow">{t("more.devices")}</div>›</Link>
        <Link href="/more/privacy" style={{ color: "inherit" }}><div className="grow">{t("set.privacy_consent")}</div>›</Link>
        <Link href="/mentor" style={{ color: "inherit" }}><div className="grow">{t("set.support")}</div>›</Link>
      </div>
    </div>
  );
}
