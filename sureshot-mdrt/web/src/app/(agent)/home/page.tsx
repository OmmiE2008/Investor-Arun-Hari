"use client";

import Link from "next/link";
import { useEffect, useState } from "react";
import { ErrorBox } from "@/components/ui";
import { fmtDate, shortInr, Skeleton, useAgent, useLoad } from "@/components/agent/shell";
import { ACTIVITIES, EventItem, EventList } from "@/components/agent/events";
import { api, ApiError } from "@/lib/api";
import { useI18n } from "@/lib/i18n";

type Today = {
  programmeDay?: number; totalDays: number; today: string; day1?: string;
  primary?: { key: string; link: string };
  reportState: "none" | "due" | "done" | "off"; deadline?: string;
  today_Values: Record<string, number>; targets: Record<string, number>;
  discipline?: { score?: number; streak: number };
  progress?: { target: number; targetSet: boolean; verified: number; pending: number; percent: number; goalPremium: number; goalPercent: number };
  events: EventItem[]; unread: number; assessmentState: string; goalsLocked: boolean;
};


/** Home: where am I, the one thing to do next, and today's report right here without opening another screen. */
export default function HomePage() {
  const { t, locale } = useI18n();
  const { me, on } = useAgent();
  const { data, error, reload } = useLoad<Today>("/v1/today");

  if (error instanceof ApiError && error.code === "enrolment.none") return <div className="alert info">{error.message}</div>;
  if (!data) return <><ErrorBox error={error} /><Skeleton h={110} n={3} /></>;

  const time = data.deadline ? new Date(data.deadline).toLocaleTimeString(locale === "en" ? "en-IN" : `${locale}-IN`, { hour: "numeric", minute: "2-digit" }) : "";
  const pct = data.programmeDay ? Math.round((100 * data.programmeDay) / data.totalDays) : 0;
  const first = me.fullName.split(" ")[0];

  return (
    <div className="stack" style={{ gap: 12 }}>
      <section className="hero">
        <div className="day">{data.programmeDay ? t("home.day_of", { day: data.programmeDay, total: data.totalDays }) : data.day1 ? t("home.starts_in", { date: fmtDate(data.day1, locale, { day: "numeric", month: "long" }) }) : t("home.not_scheduled")}</div>
        <h1>{t("home.hello", { name: first })}</h1>
        {data.programmeDay && <div className="progress" aria-hidden><div style={{ width: `${pct}%` }} /></div>}
      </section>

      <PrimaryAction primary={data.primary} time={time} />

      {(data.discipline || data.progress) && (
        <div className="stats">
          {data.discipline && <div className="stat"><div className="v">{data.discipline.score ?? "–"}</div><div className="l">{t("stat.discipline")}</div></div>}
          {data.discipline && <div className="stat"><div className="v">{data.discipline.streak}</div><div className="l">{t("stat.streak")}</div></div>}
          {data.progress && (
            <Link href="/plan?tab=business" className="stat" style={{ color: "inherit", textDecoration: "none" }}>
              <div className="v">{data.progress.targetSet ? `${data.progress.percent}%` : data.progress.goalPremium ? `${data.progress.goalPercent}%` : shortInr(data.progress.verified)}</div>
              <div className="l">{data.progress.targetSet ? t("stat.mdrt") : data.progress.goalPremium ? t("stat.goal") : t("stat.verified_biz")}</div>
            </Link>
          )}
        </div>
      )}

      {on("daily_execution") && data.programmeDay && <ReportCard data={data} time={time} onSaved={reload} />}

      {on("daily_execution") && (
        <>
          <div className="eyebrow">{t("week.title")}</div>
          <EventList events={data.events} />
        </>
      )}
    </div>
  );
}

function PrimaryAction({ primary, time }: { primary?: Today["primary"]; time: string }) {
  const { t } = useI18n();
  if (!primary) return <div className="card" style={{ textAlign: "center" }}>{t("home.all_done")}</div>;
  const sub: Record<string, string> = {
    assessment: t("next.assessment_sub"), goals: t("next.goals_sub"), report: t("next.report_sub", { time }), webinar: "", learn: t("next.learn_sub"),
  };
  const go = () => {
    if (primary.key === "report") document.getElementById("report")?.scrollIntoView({ behavior: "smooth", block: "start" });
  };
  const body = (
    <>
      <div>
        <div className="eyebrow" style={{ color: "rgba(255,255,255,0.8)", margin: 0 }}>{t("home.next")}</div>
        <div className="t">{t(`next.${primary.key}`)}</div>
        {sub[primary.key] && <div className="s">{sub[primary.key]}</div>}
      </div>
      <span className="arrow" aria-hidden>→</span>
    </>
  );
  return primary.key === "report" ? <button className="cta" onClick={go}>{body}</button> : <Link className="cta" href={primary.link}>{body}</Link>;
}

function ReportCard({ data, time, onSaved }: { data: Today; time: string; onSaved: () => void }) {
  const { t } = useI18n();
  const { toast } = useAgent();
  const [values, setValues] = useState<Record<string, number>>(data.today_Values ?? {});
  const [busy, setBusy] = useState(false);
  const [error, setError] = useState<unknown>(null);
  useEffect(() => setValues(data.today_Values ?? {}), [data.today_Values]);

  if (data.reportState === "off") return <div className="card muted" id="report">{t("report.off")}</div>;
  const set = (k: string, v: number) => setValues((s) => ({ ...s, [k]: Math.max(0, v) }));

  async function save() {
    setBusy(true);
    setError(null);
    try {
      await api("/v1/daily/report", { method: "PUT", json: { date: data.today, values } });
      toast(t("report.saved", { time }));
      onSaved();
    } catch (e) {
      setError(e);
    } finally {
      setBusy(false);
    }
  }

  return (
    <section className="card stack" id="report" style={{ scrollMarginTop: 70 }}>
      <div className="row">
        <strong>{t("report.title")}</strong>
        <span className="spacer" />
        {data.reportState === "done" ? <span className="chip green">✓ {t("cal.reported")}</span> : <span className="chip red">{t("cal.due")}</span>}
      </div>
      <div className="steppers">
        {ACTIVITIES.map((k) => (
          <div key={k} className={`stepper ${k === "premium" ? "wide" : ""}`}>
            <div className="name"><span>{t(`act.${k}`)}</span>{data.targets[k] ? <span>{t("report.target", { n: data.targets[k] })}</span> : null}</div>
            <div className="ctrl">
              {k !== "premium" && <button type="button" aria-label={`- ${t(`act.${k}`)}`} onClick={() => set(k, (values[k] ?? 0) - 1)}>−</button>}
              <input inputMode="numeric" aria-label={t(`act.${k}`)} value={values[k] ?? 0}
                onChange={(e) => set(k, Number(e.target.value.replace(/[^0-9]/g, "")) || 0)} onFocus={(e) => e.target.select()} />
              {k !== "premium" && <button type="button" aria-label={`+ ${t(`act.${k}`)}`} onClick={() => set(k, (values[k] ?? 0) + 1)}>+</button>}
            </div>
          </div>
        ))}
      </div>
      <ErrorBox error={error} />
      <button onClick={save} disabled={busy} style={{ minHeight: 50 }}>{t("report.save")}</button>
    </section>
  );
}

