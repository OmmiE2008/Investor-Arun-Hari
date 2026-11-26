"use client";

import Link from "next/link";
import { useRouter } from "next/navigation";
import { useEffect, useState } from "react";
import { useAgent } from "@/components/agent/shell";
import { api, logout } from "@/lib/api";
import { useI18n } from "@/lib/i18n";

type Lang = { code: string; nativeName: string };

export default function MorePage() {
  const { t, locale, setLocale } = useI18n();
  const { me, on, unread } = useAgent();
  const router = useRouter();
  const [langs, setLangs] = useState<Lang[]>([]);
  useEffect(() => { api<Lang[]>("/v1/languages").then(setLangs).catch(() => undefined); }, []);
  const items = [
    on("daily_execution") && { href: "/more/calendar", label: t("more.calendar"), icon: "📅" },
    on("leave") && { href: "/more/leave", label: t("more.leave"), icon: "🌴" },
    on("competitions") && { href: "/more/competitions", label: t("more.competitions"), icon: "🏆" },
    on("accountability") && { href: "/more/notices", label: t("more.notices"), icon: "📋" },
    on("notifications") && { href: "/more/notifications", label: t("more.notifications"), icon: "🔔", badge: unread },
    on("assessment") && { href: "/plan?tab=profile", label: t("more.profile"), icon: "🧭" },
  ].filter(Boolean) as { href: string; label: string; icon: string; badge?: number }[];
  return (
    <div className="stack">
      <div className="card"><strong>{me.fullName}</strong><div className="muted">{me.mobile ?? me.email ?? me.loginId} · {me.cohort?.name}</div></div>
      <div className="list">
        {items.map((i) => (
          <Link key={i.href} href={i.href} className="list-row">
            <span aria-hidden style={{ fontSize: "1.2rem" }}>{i.icon}</span><div className="grow">{i.label}</div>
            {i.badge ? <span className="chip red">{i.badge}</span> : null}<span aria-hidden>›</span>
          </Link>
        ))}
      </div>
      <label>{t("more.language")}
        <select value={locale} onChange={async (e) => { setLocale(e.target.value); await api("/v1/me/language", { method: "PUT", json: { locale: e.target.value } }).catch(() => undefined); }}>
          {langs.map((l) => <option key={l.code} value={l.code}>{l.nativeName}</option>)}
        </select>
      </label>
      <button className="secondary" onClick={async () => { await logout(); router.replace("/login"); }}>{t("common.sign_out")}</button>
    </div>
  );
}
