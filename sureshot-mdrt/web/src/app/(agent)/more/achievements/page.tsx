"use client";

import Link from "next/link";
import { fmtDate, inr, Skeleton, useAgent, useLoad } from "@/components/agent/shell";
import { useI18n } from "@/lib/i18n";

type Mine = { id: string; code: string; name: string; description: string; icon: string; kind: string; threshold: number; current: number; percent: number; earnedAt?: string; evidence?: string };
type Reward = { id: string; kind: string; title: string; description?: string; value?: number; status: string; proposedAt: string; decidedAt?: string; fulfilledAt?: string };
type Course = { id: string; title: string; lessons: number; completed: number };

/** A35 Achievements: badges with their criteria and progress, earned date and evidence, recognitions and rewards, and certificates. */
export default function AchievementsPage() {
  const { t, locale } = useI18n();
  const { on } = useAgent();
  const mine = useLoad<Mine[]>(on("achievements") ? "/v1/achievements" : null);
  const rewards = useLoad<Reward[]>(on("achievements") ? "/v1/achievements/rewards" : null);
  const courses = useLoad<Course[]>(on("academy") ? "/v1/academy/courses" : null);
  if (!on("achievements")) return <div className="empty">{t("common.off_module")}</div>;
  if (!mine.data) return <Skeleton h={70} n={4} />;
  const earned = mine.data.filter((a) => a.earnedAt);
  const next = mine.data.filter((a) => !a.earnedAt);
  const done = (courses.data ?? []).filter((c) => c.lessons > 0 && c.completed >= c.lessons);
  return (
    <div className="stack">
      <h2 style={{ margin: 0 }}>{t("ach.title")}</h2>
      <strong>{t("ach.earned")} ({earned.length})</strong>
      {earned.length === 0 && <div className="empty">{t("ach.none")}</div>}
      <div className="list">
        {earned.map((a) => (
          <div key={a.id}>
            <span style={{ fontSize: "1.6rem" }} aria-hidden>{a.icon || "🏅"}</span>
            <div className="grow"><div style={{ fontWeight: 700 }}>{a.name}</div><div className="sub">{a.description} · {fmtDate(a.earnedAt!, locale, { day: "numeric", month: "short", year: "numeric" })}{a.evidence ? ` · ${a.evidence}` : ""}</div></div>
            <Link className="button secondary small" href={`/more/achievements/certificate?a=${a.id}`}>{t("ach.certificate")}</Link>
          </div>
        ))}
      </div>
      <strong>{t("ach.next")}</strong>
      <div className="list">
        {next.map((a) => (
          <div key={a.id} style={{ alignItems: "stretch" }}>
            <span style={{ fontSize: "1.4rem", opacity: 0.5 }} aria-hidden>{a.icon || "🏅"}</span>
            <div className="grow"><div style={{ fontWeight: 600 }}>{a.name}</div><div className="sub">{a.description}</div>
              <div className="progress" style={{ marginTop: 6 }} aria-label={`${a.percent}%`}><span style={{ width: `${a.percent}%` }} /></div>
              <div className="muted" style={{ fontSize: "0.75rem" }}>{t("ach.progress", { current: Math.round(a.current), threshold: a.threshold, percent: a.percent })}</div></div>
          </div>
        ))}
      </div>
      {done.length > 0 && <>
        <strong>{t("ach.course_certificates")}</strong>
        <div className="list">
          {done.map((c) => <div key={c.id}><div className="grow"><div style={{ fontWeight: 600 }}>{c.title}</div><div className="sub">{t("ach.course_done", { n: c.lessons })}</div></div>
            <Link className="button secondary small" href={`/more/achievements/certificate?c=${c.id}`}>{t("ach.certificate")}</Link></div>)}
        </div>
      </>}
      <strong>{t("ach.rewards")}</strong>
      {(rewards.data ?? []).length === 0 ? <div className="empty">{t("ach.no_rewards")}</div> : (
        <div className="list">
          {(rewards.data ?? []).map((r) => (
            <div key={r.id}><div className="grow"><div style={{ fontWeight: 600 }}>{r.title}</div><div className="sub">{t(`rkind.${r.kind}`)}{r.value ? ` · ${inr(r.value)}` : ""} · {fmtDate(r.proposedAt, locale)}{r.description ? ` · ${r.description}` : ""}</div></div>
              <span className={`chip ${r.fulfilledAt ? "green" : r.status === "Approved" ? "green" : "amber"}`}>{r.fulfilledAt ? t("ach.fulfilled") : t(`rstatus.${r.status}`)}</span></div>
          ))}
        </div>
      )}
      <div className="muted" style={{ fontSize: "0.78rem" }}>{t("ach.settlement")}</div>
    </div>
  );
}
