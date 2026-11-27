"use client";

import Link from "next/link";
import { fmtDate, Skeleton, useAgent, useLoad } from "@/components/agent/shell";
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
  const pct = (n?: number) => (n == null ? t("disc.na") : `${n}%`);
  const tone = (n?: number) => (n == null ? "" : n >= 80 ? "green" : n >= 50 ? "amber" : "red");
  return (
    <div className="stack">
      <div className="row"><h2 style={{ margin: 0 }}>{t("disc.title")}</h2><span className="spacer" /><Link className="button secondary small" href="/more/tasks">{t("tasks.title")}</Link></div>
      <div className="grid-2">
        {([["disc.today", data.today], ["disc.week", data.week], ["disc.month", data.month], ["disc.overall", data.score]] as const).map(([k, v]) => (
          <section key={k} className="card stack" style={{ gap: 2 }}>
            <div className="muted" style={{ fontSize: "0.8rem" }}>{t(k)}</div>
            <strong style={{ fontSize: "1.6rem" }}>{pct(v)}</strong>
            {v != null && <span className={`chip ${tone(v)}`} style={{ alignSelf: "flex-start" }}>{t(v >= 80 ? "band.green" : v >= 50 ? "band.amber" : "band.red")}</span>}
          </section>
        ))}
      </div>
      <section className="card stack" style={{ gap: 6 }}>
        <strong>{t("disc.how")}</strong>
        <div className="muted" style={{ fontSize: "0.85rem" }}>{t("disc.formula")}</div>
        <div>{t("disc.units", { earned: data.earned, possible: data.possible })}</div>
        <div className="row" style={{ flexWrap: "wrap", gap: 6 }}>
          <span className="chip green">{t("disc.on_time", { n: data.onTime })}</span>
          <span className="chip amber">{t("disc.late", { n: data.late })}</span>
          <span className="chip red">{t("disc.missed", { n: data.missed })}</span>
          <span className="chip">{t("disc.eligible", { n: data.eligibleDays })}</span>
        </div>
        <div className="row" style={{ gap: 12 }}>
          <span>🔥 {t("disc.streak", { n: data.streak })}</span>
          {data.trend != null && <span>{data.trend > 0 ? "▲" : data.trend < 0 ? "▼" : "■"} {t("disc.trend", { n: Math.abs(data.trend) })}</span>}
        </div>
        <div className="muted" style={{ fontSize: "0.78rem" }}>{t("disc.excluded")}</div>
      </section>
      <section className="stack" style={{ gap: 6 }}>
        <strong>{t("disc.missed_tasks")}</strong>
        {(data.missedTasks ?? []).length === 0 ? <div className="empty">{t("disc.no_missed")}</div> : (
          <div className="list">
            {(data.missedTasks ?? []).map((m, i) => (
              <div key={i}><div className="grow"><div style={{ fontWeight: 600 }}>{m.title}</div><div className="sub">{fmtDate(m.date, locale, { weekday: "short", day: "numeric", month: "short" })} · {t("tasks.weight", { w: m.weight })}</div></div></div>
            ))}
          </div>
        )}
      </section>
      <div className="muted" style={{ fontSize: "0.78rem" }}>{t("disc.not_business")}</div>
    </div>
  );
}
