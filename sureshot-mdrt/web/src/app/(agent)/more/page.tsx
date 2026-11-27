"use client";

import { useRouter } from "next/navigation";
import { useEffect, useState } from "react";
import { useAgent } from "@/components/agent/shell";
import { Icon, Tiles, Tone } from "@/components/icons";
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
    on("daily_execution") && { href: "/more/tasks", label: t("tasks.title"), icon: "check", tone: "green" },
    on("daily_execution") && { href: "/more/discipline", label: t("disc.title"), icon: "chart", tone: "red" },
    on("daily_execution") && { href: "/more/history", label: t("hist.title"), icon: "list", tone: "gray" },
    on("daily_execution") && { href: "/more/calendar", label: t("more.calendar"), icon: "calendar", tone: "blue" },
    { href: "/more/mdrt", label: t("mdrt.title"), icon: "trophy", tone: "amber" },
    on("community") && { href: "/community", label: t("mentor.community"), icon: "users", tone: "teal" },
    on("groups") && { href: "/more/groups", label: t("groups.title"), icon: "users", tone: "purple" },
    on("achievements") && { href: "/more/achievements", label: t("ach.title"), icon: "sparkle", tone: "amber" },
    on("accountability") && { href: "/more/accountability", label: t("acc.title"), icon: "shield", tone: "gray" },
    on("leave") && { href: "/more/leave", label: t("more.leave"), icon: "leave", tone: "amber" },
    on("competitions") && { href: "/more/competitions", label: t("more.competitions"), icon: "trophy", tone: "purple" },
    on("notifications") && { href: "/more/notifications", label: t("more.notifications"), icon: "bell", tone: "red", badge: unread },
    on("accountability") && { href: "/more/notices", label: t("more.notices"), icon: "notice", tone: "gray" },
    on("assessment") && { href: "/plan?tab=profile", label: t("more.profile"), icon: "compass", tone: "teal" },
    on("business_verification") && { href: "/plan?tab=business", label: t("plan.business"), icon: "briefcase", tone: "green" },
    on("goals") && { href: "/plan", label: t("plan.goals"), icon: "plan", tone: "red" },
    on("content_library") && { href: "/learn?tab=library", label: t("learn.library"), icon: "library", tone: "blue" },
    on("role_play") && { href: "/more/practice", label: t("more.practice"), icon: "chat", tone: "teal" },
    on("voice_reporting") && { href: "/more/voice", label: t("more.voice"), icon: "phone", tone: "red" },
    on("academy") && { href: "/more/webinars", label: t("more.webinars"), icon: "video", tone: "purple" },
    { href: "/more/growth", label: t("more.growth"), icon: "sparkle", tone: "green" },
    { href: "/more/privacy", label: t("more.privacy"), icon: "shield", tone: "gray" },
    { href: "/more/devices", label: t("more.devices"), icon: "phone", tone: "blue" },
    { href: "/more/settings", label: t("set.title"), icon: "settings", tone: "gray" },
  ].filter(Boolean) as { href: string; label: string; icon: string; tone: Tone; badge?: number }[];
  return (
    <div className="stack">
      <div className="card row" style={{ gap: 12 }}>
        <span className="ic red"><Icon name="person" size={22} /></span>
        <div className="grow" style={{ minWidth: 0 }}><strong>{me.fullName}</strong><div className="muted" style={{ fontSize: "0.85rem" }}>{me.mobile ?? me.email ?? me.loginId} · {me.cohort?.name}</div></div>
      </div>
      <Tiles items={items} />
      <label className="premium-row" style={{ fontWeight: 600 }}>
        <span className="ic blue" style={{ width: 34, height: 34, borderRadius: 10 }}><Icon name="globe" size={18} /></span>
        <span style={{ fontSize: "0.85rem" }}>{t("more.language")}</span>
        <select style={{ flex: 1, minWidth: 0 }} value={locale} onChange={async (e) => { setLocale(e.target.value); await api("/v1/me/language", { method: "PUT", json: { locale: e.target.value } }).catch(() => undefined); }}>
          {langs.map((l) => <option key={l.code} value={l.code}>{l.nativeName}</option>)}
        </select>
      </label>
      <button className="secondary row" style={{ justifyContent: "center", gap: 8 }} onClick={async () => { await logout(); router.replace("/login"); }}><Icon name="logout" size={18} />{t("common.sign_out")}</button>
    </div>
  );
}
