"use client";

import Link from "next/link";
import { useAgent } from "@/components/agent/shell";
import { Icon, Tone } from "@/components/icons";
import { useI18n } from "@/lib/i18n";

export default function MorePage() {
  const { t } = useI18n();
  const { me, on } = useAgent();
  type Item = { href: string; label: string; icon: string; tone: Tone; badge?: number };
  // Account pages, language and sign out are in Settings, one tap from the name at the top.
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
    </div>
  );
}
