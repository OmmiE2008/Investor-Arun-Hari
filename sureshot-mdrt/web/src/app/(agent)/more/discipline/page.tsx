"use client";

import Link from "next/link";
import { fmtDate, Skeleton, useAgent, useLoad } from "@/components/agent/shell";
import { Dial, SplitBar, Tint } from "@/components/agent/graphics";
import { Icon } from "@/components/icons";
import { useI18n } from "@/lib/i18n";

type Discipline = { score?: number; streak: number; onTime: number; late: number; missed: number; eligibleDays: number; trend?: number; today?: number; week?: number; month?: number;
  earned: number; possible: number; missedTasks?: { date: string; code: string; title: string; weight: number }[] };

/** A19 Discipline: daily, weekly, monthly and overall scores, the denominator behind them, trend, streak and which tasks were missed. */
export default function DisciplinePage() {
  const { t, locale } = useI18n();
  const { on } = useAgent();
  const { data } = useLoad<Discipline>(on("daily_execution") ? "/v1/daily/discipline" : null);
  if (!on("daily_execution")) return <div className="empty">{t("common.off_module")}</div>;
  if (!data) return <Skeleton h={80} n={4} />;
  const tint = (n?: number): Tint | undefined => (n == null ? undefined : n >= 80 ? "green" : n >= 50 ? "amber" : "red");
  // The same task is often missed on several days, so say it once with the count, worst first.
  const byTask = new Map<string, { title: string; dates: string[] }>();
  for (const m of data.missedTasks ?? []) {
    const g = byTask.get(m.code) ?? { title: m.title, dates: [] };
    g.dates.push(m.date);
    byTask.set(m.code, g);
  }
  const missed = [...byTask.entries()].sort((a, b) => b[1].dates.length - a[1].dates.length);
  const most = Math.max(1, ...missed.map(([, m]) => m.dates.length));
  return (
    <div className="stack">
      <section className="card dials">
        {([["disc.today", data.today], ["disc.week", data.week], ["disc.month", data.month], ["disc.overall", data.score]] as const).map(([k, v]) => (
          <div key={k}><Dial percent={v ?? 0} text={v == null ? "–" : `${v}`} tint={tint(v)} /><span>{t(k)}</span></div>
        ))}
      </section>
      <section className="card stack" style={{ gap: 12 }}>
        <div className="row facts">
          <span><Icon name="fire" size={20} /><b>{t("disc.streak", { n: data.streak })}</b></span>
          {data.trend != null && <span className={data.trend < 0 ? "down" : "up"}>{data.trend > 0 ? "▲" : data.trend < 0 ? "▼" : "■"} {t("disc.trend", { n: Math.abs(data.trend) })}</span>}
        </div>
        <SplitBar items={[{ label: t("disc.on_time", { n: data.onTime }), n: data.onTime, tint: "green" }, { label: t("disc.late", { n: data.late }), n: data.late, tint: "amber" }, { label: t("disc.missed", { n: data.missed }), n: data.missed, tint: "red" }]} />
      </section>
      <section className="card stack" style={{ gap: 10 }}>
        <div className="row"><strong className="grow">{t("disc.missed_tasks")}</strong><Link className="button secondary small" href="/more/tasks">{t("tasks.title")}</Link></div>
        {missed.length === 0 ? <div className="muted">{t("disc.no_missed")}</div> : missed.slice(0, 5).map(([code, m]) => (
          <div key={code} className="missrow">
            <span>{m.title}</span><b>{m.dates.length === 1 ? fmtDate(m.dates[0], locale) : t("disc.times", { n: m.dates.length })}</b>
            <div className="ftrack"><i className="red" style={{ width: `${(100 * m.dates.length) / most}%` }} /></div>
          </div>
        ))}
        {missed.length > 5 && (
          <details><summary>{t("common.more_n", { n: missed.length - 5 })}</summary>
            <div className="stack" style={{ gap: 4, marginTop: 6 }}>{missed.slice(5).map(([code, m]) => <div key={code} className="row"><span className="grow">{m.title}</span><b>{t("disc.times", { n: m.dates.length })}</b></div>)}</div>
          </details>
        )}
      </section>
      <details className="fold">
        <summary>{t("disc.how")}</summary>
        <p>{t("disc.formula")}</p>
        <p>{t("disc.units", { earned: data.earned, possible: data.possible })}, {t("disc.eligible", { n: data.eligibleDays })}.</p>
        <p>{t("disc.excluded")}</p>
        <p>{t("disc.not_business")}</p>
      </details>
    </div>
  );
}
