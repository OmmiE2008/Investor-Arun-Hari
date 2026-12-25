"use client";

import Link from "next/link";
import { useState } from "react";
import { Dial } from "@/components/agent/graphics";
import { Icon } from "@/components/icons";
import { fmtDate, inr, Skeleton, useAgent, useLoad } from "@/components/agent/shell";
import { useI18n } from "@/lib/i18n";

type Mine = { id: string; code: string; name: string; description: string; icon: string; kind: string; threshold: number; current: number; percent: number; earnedAt?: string; evidence?: string };
type Reward = { id: string; kind: string; title: string; description?: string; value?: number; status: string; proposedAt: string; decidedAt?: string; fulfilledAt?: string };
type Course = { id: string; title: string; lessons: number; completed: number };

const BADGE_ICON: Record<string, string> = { flame: "fire", medal: "trophy", star: "sparkle", target: "plan", book: "book", trend: "chart", chart: "chart" };

/** A35 Achievements: badges with their criteria and progress, earned date and evidence, recognitions and rewards, and certificates. */
export default function AchievementsPage() {
  const { t, locale } = useI18n();
  const { on } = useAgent();
  const [picked, setPicked] = useState<string | null>(null);
  const mine = useLoad<Mine[]>(on("achievements") ? "/v1/achievements" : null);
  const rewards = useLoad<Reward[]>(on("achievements") ? "/v1/achievements/rewards" : null);
  const courses = useLoad<Course[]>(on("academy") ? "/v1/academy/courses" : null);
  if (!on("achievements")) return <div className="empty">{t("common.off_module")}</div>;
  if (!mine.data) return <Skeleton h={70} n={4} />;
  const earned = mine.data.filter((a) => a.earnedAt);
  // Closest to being won comes first.
  const next = mine.data.filter((a) => !a.earnedAt).sort((a, b) => b.percent - a.percent);
  const shown = mine.data.find((a) => a.id === picked) ?? next[0] ?? earned[0];
  const done = (courses.data ?? []).filter((c) => c.lessons > 0 && c.completed >= c.lessons);
  return (
    <div className="stack">
      <section className="card stack">
        <strong>{t("ach.earned_of", { n: earned.length, total: mine.data.length })}</strong>
        {shown && (
          <div className="row badge-note" role="status"><div className="grow"><strong>{shown.name}</strong><div className="sub">{shown.description}{shown.evidence ? ` ${shown.evidence}` : ""}</div></div>
            {shown.earnedAt && <Link className="button secondary small" href={`/more/achievements/certificate?a=${shown.id}`}>{t("ach.certificate")}</Link>}</div>
        )}
        <div className="badges">
          {[...earned, ...next].map((a) => (
            <button key={a.id} type="button" aria-pressed={shown?.id === a.id} className={a.earnedAt ? "won" : ""} onClick={() => setPicked(a.id)}>
              <span className="medal"><Dial percent={a.earnedAt ? 100 : a.percent} text="" size={68} tint={a.earnedAt ? "green" : undefined} /><Icon name={BADGE_ICON[a.icon] ?? a.icon} size={26} /></span>
              <b>{a.name}</b><span>{a.earnedAt ? fmtDate(a.earnedAt, locale) : `${Math.round(a.current)}/${a.threshold}`}</span>
            </button>
          ))}
        </div>
      </section>
      {done.length > 0 && <>
        <strong>{t("ach.course_certificates")}</strong>
        <div className="list">
          {done.map((c) => <div key={c.id}><div className="grow"><div style={{ fontWeight: 600 }}>{c.title}</div><div className="sub">{t("ach.course_done", { n: c.lessons })}</div></div>
            <Link className="button secondary small" href={`/more/achievements/certificate?c=${c.id}`}>{t("ach.certificate")}</Link></div>)}
        </div>
      </>}
      {(rewards.data ?? []).length > 0 && <strong>{t("ach.rewards")}</strong>}
      {(rewards.data ?? []).length > 0 && (
        <div className="list">
          {(rewards.data ?? []).map((r) => (
            <div key={r.id}><div className="grow"><div style={{ fontWeight: 600 }}>{r.title}</div><div className="sub">{t(`rkind.${r.kind}`)}{r.value ? ` · ${inr(r.value)}` : ""} · {fmtDate(r.proposedAt, locale)}{r.description ? ` · ${r.description}` : ""}</div></div>
              <span className={`chip ${r.fulfilledAt ? "green" : r.status === "Approved" ? "green" : "amber"}`}>{r.fulfilledAt ? t("ach.fulfilled") : t(`rstatus.${r.status}`)}</span></div>
          ))}
        </div>
      )}
      <div className="muted small-print">{(rewards.data ?? []).length === 0 ? `${t("ach.no_rewards")} ` : ""}{t("ach.settlement")}</div>
    </div>
  );
}
