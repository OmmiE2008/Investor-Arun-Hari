"use client";

import Link from "next/link";
import { useRouter } from "next/navigation";
import { useEffect, useState } from "react";
import { useAgent } from "@/components/agent/shell";
import { Icon, Tone } from "@/components/icons";
import { api, logout } from "@/lib/api";
import { useI18n } from "@/lib/i18n";

type Lang = { code: string; nativeName: string };

export default function MorePage() {
  const { t, locale, setLocale } = useI18n();
  const { me, on } = useAgent();
  const router = useRouter();
  const [langs, setLangs] = useState<Lang[]>([]);
  useEffect(() => { api<Lang[]>("/v1/languages").then(setLangs).catch(() => undefined); }, []);
  type Item = { href: string; label: string; icon: string; tone: Tone; badge?: number };
  // Goals, business, courses, library, coach and mentors live in the bottom tabs, so they are not repeated here.
  const groups: [string, (Item | false)[]][] = [
    ["more.g_progress", [
      on("daily_execution") && { href: "/more/tasks", label: t("tasks.title"), icon: "check", tone: "green" },
      on("daily_execution") && { href: "/more/calendar", label: t("more.calendar"), icon: "calendar", tone: "blue" },
      on("daily_execution") && { href: "/more/discipline", label: t("disc.title"), icon: "chart", tone: "red" },
      on("daily_execution") && { href: "/more/history", label: t("hist.title"), icon: "list", tone: "gray" },
      { href: "/more/mdrt", label: t("mdrt.title"), icon: "trophy", tone: "amber" },
      { href: "/more/growth", label: t("more.growth"), icon: "plan", tone: "green" },
      on("points") && { href: "/more/rewards", label: t("pts.title"), icon: "sparkle", tone: "amber" },
      on("achievements") && { href: "/more/achievements", label: t("ach.title"), icon: "shield", tone: "purple" },
      on("leave") && { href: "/more/leave", label: t("more.leave"), icon: "leave", tone: "amber" },
    ]],
    ["more.g_together", [
      on("role_play") && { href: "/more/practice", label: t("more.practice"), icon: "chat", tone: "teal" },
      on("academy") && { href: "/more/webinars", label: t("more.webinars"), icon: "video", tone: "blue" },
      on("competitions") && { href: "/more/competitions", label: t("more.competitions"), icon: "trophy", tone: "purple" },
      on("groups") && { href: "/more/groups", label: t("groups.title"), icon: "users", tone: "green" },
    ]],
    ["more.g_account", [
      on("accountability") && { href: "/more/notices", label: t("more.notices"), icon: "notice", tone: "gray" },
      on("accountability") && { href: "/more/accountability", label: t("more.policies"), icon: "shield", tone: "gray" },
      { href: "/more/privacy", label: t("more.privacy"), icon: "person", tone: "gray" },
      { href: "/more/devices", label: t("more.devices"), icon: "phone", tone: "gray" },
    ]],
  ];
  return (
    <div className="stack more">
      <Link href="/more/settings" className="who">
        <span className="avatar" aria-hidden>{me.fullName.split(" ").map((x) => x[0]).slice(0, 2).join("")}</span>
        <span className="grow"><strong>{me.fullName}</strong><span>{me.cohort?.name}</span></span>
        <Icon name="settings" />
      </Link>
      {groups.map(([title, list]) => {
        const items = list.filter(Boolean) as Item[];
        return items.length === 0 ? null : (
          <section key={title}>
            <h2>{t(title)}</h2>
            <nav className="quick grid" aria-label={t(title)}>
              {items.map((i) => <Link key={i.href} href={i.href}><span className={`ic ${i.tone}`}><Icon name={i.icon} size={22} /></span>{i.label}</Link>)}
            </nav>
          </section>
        );
      })}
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
