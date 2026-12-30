"use client";

import Link from "next/link";
import { useRouter } from "next/navigation";
import { useEffect, useState } from "react";
import { ErrorBox } from "@/components/ui";
import { Skeleton, useAgent, useLoad } from "@/components/agent/shell";
import { AlertsCard } from "@/components/agent/alerts-card";
import { Icon } from "@/components/icons";
import { api, logout } from "@/lib/api";
import { useI18n } from "@/lib/i18n";

type Prefs = { quietFrom?: string; quietTo?: string; push: boolean; email: boolean; whatsApp: boolean; whatsAppOptInAt?: string; mutedCategories: string[] };
const CATS = ["Motivation", "Reminder", "Recognition", "Report", "Announcement", "Poke"];

/** A07 Profile and A40 Profile and settings: personal details, communication preferences and quiet hours, password, devices, consent and support. */
export default function SettingsPage() {
  const { t, locale, setLocale } = useI18n();
  const { me, on, toast } = useAgent();
  const router = useRouter();
  const [langs, setLangs] = useState<{ code: string; nativeName: string }[]>([]);
  useEffect(() => { api<{ code: string; nativeName: string }[]>("/v1/languages").then(setLangs).catch(() => undefined); }, []);
  const prefs = useLoad<Prefs>("/v1/me/preferences");
  const [p, setP] = useState<Prefs | null>(null);
  useEffect(() => { if (prefs.data) setP(prefs.data); }, [prefs.data]);
  const pr = me.profile;
  const [f, setF] = useState({ fullName: me.fullName, city: pr?.city ?? "", state: pr?.state ?? "", agencyCode: pr?.agencyCode ?? "", branch: pr?.branch ?? "", division: pr?.division ?? "", yearsAsAgent: pr?.yearsAsAgent?.toString() ?? "" });
  const [pw, setPw] = useState({ currentPassword: "", newPassword: "", confirm: "" });
  // Every switch saves on its own; there is no Save button to miss.
  async function setPref(next: Prefs) {
    const before = p;
    setP(next);
    try {
      await api("/v1/me/preferences", { method: "PUT", json: { ...next, quietFrom: next.quietFrom ? next.quietFrom.slice(0, 5) + ":00" : null, quietTo: next.quietTo ? next.quietTo.slice(0, 5) + ":00" : null } });
      setErr({}); toast(t("common.saved"));
    } catch (e) { setP(before); setErr({ prefs: e }); }
  }
  const [err, setErr] = useState<{ prof?: unknown; prefs?: unknown; pw?: unknown }>({});
  return (
    <div className="stack">
      <div className="setlist">
      <AlertsCard />
      <details className="fold">
        <summary><Icon name="person" size={20} />{t("set.profile")}</summary>
        <div className="stack">
        <label>{t("set.name")}<input value={f.fullName} onChange={(e) => setF({ ...f, fullName: e.target.value })} /></label>
        <div className="pair wrap">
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
        </div>
      </details>

      <details className="fold">
        <summary><Icon name="bell" size={20} />{t("set.notifications")}</summary>
        <div className="stack">
        {!p ? <Skeleton h={120} /> : <>
          <div className="pair wrap">
            <label>{t("set.quiet_from")}<input type="time" value={p.quietFrom?.slice(0, 5) ?? ""} onChange={(e) => setPref({ ...p, quietFrom: e.target.value || undefined })} /></label>
            <label>{t("set.quiet_to")}<input type="time" value={p.quietTo?.slice(0, 5) ?? ""} onChange={(e) => setPref({ ...p, quietTo: e.target.value || undefined })} /></label>
          </div>
          <label className="check"><input type="checkbox" checked={p.push} onChange={(e) => setPref({ ...p, push: e.target.checked })} />{t("set.push")}</label>
          <label className="check"><input type="checkbox" checked={p.email} onChange={(e) => setPref({ ...p, email: e.target.checked })} />{t("set.email")}</label>
          <label className="check"><input type="checkbox" checked={p.whatsApp} onChange={(e) => setPref({ ...p, whatsApp: e.target.checked })} />{t("set.whatsapp")}</label>
          <div className="muted" style={{ fontSize: "0.78rem" }}>{t("set.whatsapp_help")}</div>
          <div className="eyebrow">{t("set.mute")}</div>
          <div className="row" style={{ flexWrap: "wrap", gap: 6 }}>
            {CATS.map((c) => {
              const muted = p.mutedCategories.includes(c);
              return <button key={c} className={`small ${muted ? "secondary" : ""}`} aria-pressed={!muted} onClick={() => setPref({ ...p, mutedCategories: muted ? p.mutedCategories.filter((x) => x !== c) : [...p.mutedCategories, c] })}>{muted ? "🔕" : "🔔"} {t(`ncat.${c}`)}</button>;
            })}
          </div>
          <ErrorBox error={err.prefs} />
        </>}
        </div>
      </details>

      <details className="fold">
        <summary><Icon name="lock" size={20} />{t("set.password")}</summary>
        <div className="stack">
        <label>{t("set.current_pw")}<input type="password" autoComplete="current-password" value={pw.currentPassword} onChange={(e) => setPw({ ...pw, currentPassword: e.target.value })} /></label>
        <label>{t("set.new_pw")}<input type="password" autoComplete="new-password" value={pw.newPassword} onChange={(e) => setPw({ ...pw, newPassword: e.target.value })} /></label>
        <label>{t("set.confirm_pw")}<input type="password" autoComplete="new-password" value={pw.confirm} onChange={(e) => setPw({ ...pw, confirm: e.target.value })} /></label>
        {pw.confirm && pw.confirm !== pw.newPassword && <div className="field-error">{t("set.pw_mismatch")}</div>}
        <div className="muted" style={{ fontSize: "0.78rem" }}>{t("set.pw_rules")}</div>
        <ErrorBox error={err.pw} />
        <button disabled={!pw.currentPassword || pw.newPassword.length < 8 || pw.newPassword !== pw.confirm} onClick={async () => {
          try { await api("/v1/auth/password/change", { method: "POST", json: { currentPassword: pw.currentPassword, newPassword: pw.newPassword } }); setPw({ currentPassword: "", newPassword: "", confirm: "" }); toast(t("set.pw_changed")); setErr({}); } catch (e) { setErr({ pw: e }); }
        }}>{t("set.change_pw")}</button>
        </div>
      </details>

      <div className="list">
        {([[true, "/more/devices", "more.devices"], [true, "/more/privacy", "set.privacy_consent"], [on("accountability"), "/more/notices", "more.notices"], [on("accountability"), "/more/accountability", "more.policies"]] as [boolean, string, string][])
          .filter(([show]) => show).map(([, href, label]) => <Link key={href} href={href} className="list-row"><span className="grow">{t(label)}</span><Icon name="arrow" size={18} /></Link>)}
      </div>
      </div>
      <div className="row more-foot">
        <label className="lang"><Icon name="globe" size={20} />
          <select aria-label={t("more.language")} value={locale} onChange={async (e) => { setLocale(e.target.value); await api("/v1/me/language", { method: "PUT", json: { locale: e.target.value } }).catch(() => undefined); }}>
            {langs.map((l) => <option key={l.code} value={l.code}>{l.nativeName}</option>)}
          </select>
        </label>
        <button className="secondary" onClick={async () => { await logout(); router.replace("/login"); }}><Icon name="logout" size={18} />{t("common.sign_out")}</button>
      </div>
    </div>
  );
}
