"use client";

import Link from "next/link";
import { useEffect, useState } from "react";
import { ErrorBox } from "@/components/ui";
import { Band, fmtDate, shortInr, Skeleton, useAgent, useLoad } from "@/components/agent/shell";
import { ACTIVITIES, EventItem, EventList } from "@/components/agent/events";
import { Icon, Tiles, Tone } from "@/components/icons";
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
  performance?: Perf;
};
type Perf = { score: number; band: Band; parts: { key: string; percent: number; band: Band }[]; focus?: string; toNextBand?: number; greenFrom: number; amberFrom: number };

const PART_ICON: Record<string, string> = { discipline: "shield", tasks: "phone", meetings: "handshake", attendance: "video", goal: "trophy" };
/** Streak levels give a reason to come back tomorrow. */
const level = (streak: number) => (streak >= 60 ? ["platinum", 4] : streak >= 21 ? ["gold", 3] : streak >= 7 ? ["silver", 2] : ["bronze", 1]) as [string, number];


/** Home: where am I, the one thing to do next, and today's report right here without opening another screen. */
export default function HomePage() {
  const { t, locale } = useI18n();
  const { me, on, setBand } = useAgent();
  const { data, error, reload } = useLoad<Today>("/v1/today");
  useEffect(() => { if (data) setBand(data.performance?.band ?? null); }, [data, setBand]);

  if (error instanceof ApiError && error.code === "enrolment.none") return <div className="alert info">{error.message}</div>;
  if (!data) return <><ErrorBox error={error} /><Skeleton h={110} n={3} /></>;

  const time = data.deadline ? new Date(data.deadline).toLocaleTimeString(locale === "en" ? "en-IN" : `${locale}-IN`, { hour: "numeric", minute: "2-digit" }) : "";
  const pct = data.programmeDay ? Math.round((100 * data.programmeDay) / data.totalDays) : 0;
  const first = me.fullName.split(" ")[0];

  return (
    <div className="stack" style={{ gap: 12 }}>
      <section className="hero">
        <div className="row" style={{ alignItems: "flex-start" }}>
          <div className="grow">
            <div className="day">{data.programmeDay ? t("home.day_of", { day: data.programmeDay, total: data.totalDays }) : data.day1 ? t("home.starts_in", { date: fmtDate(data.day1, locale, { day: "numeric", month: "long" }) }) : t("home.not_scheduled")}</div>
            <h1>{t("home.hello", { name: first })}</h1>
            {data.performance && <div className="perf-label">{t(`perf.${data.performance.band}`)}</div>}
            {data.discipline && (() => { const [lv, n] = level(data.discipline.streak); return <div className="level"><Icon name="fire" size={16} />{t("perf.streak_days", { n: data.discipline.streak })} · {t(`level.${lv}`)} {"★".repeat(n)}</div>; })()}
          </div>
          {data.performance && (
            <div className="score-ring" style={{ ["--p" as string]: data.performance.score }} aria-label={t("perf.score")}>
              <b>{data.performance.score}</b><span>{t("perf.score")}</span>
            </div>
          )}
        </div>
        {data.programmeDay && <div className="progress" aria-hidden><div style={{ width: `${pct}%` }} /></div>}
        {data.performance ? (
          <div className="parts">
            {data.performance.parts.map((p) => (
              <div key={p.key} className={`part ${p.band}`}><Icon name={PART_ICON[p.key] ?? "chart"} size={16} /><b>{p.percent}%</b><span>{t(`perf.part.${p.key}`)}</span></div>
            ))}
          </div>
        ) : (data.discipline || data.progress) && (
          <div className="hero-stats">
            {data.discipline && <div><Icon name="shield" size={18} /><b>{data.discipline.score ?? "–"}</b><span>{t("stat.discipline")}</span></div>}
            {data.discipline && <div><Icon name="fire" size={18} /><b>{data.discipline.streak}</b><span>{t("stat.streak")}</span></div>}
            {data.progress && (
              <Link href="/plan?tab=business"><Icon name="trophy" size={18} />
                <b>{data.progress.targetSet ? `${data.progress.percent}%` : data.progress.goalPremium ? `${data.progress.goalPercent}%` : shortInr(data.progress.verified)}</b>
                <span>{data.progress.targetSet ? t("stat.mdrt") : data.progress.goalPremium ? t("stat.goal") : t("stat.verified_biz")}</span>
              </Link>
            )}
          </div>
        )}
      </section>

      {data.performance?.focus && data.performance.toNextBand ? (
        <div className={`nudge ${data.performance.band}`}>
          <Icon name={PART_ICON[data.performance.focus] ?? "chart"} size={20} />
          <div><strong>{t(data.performance.band === "red" ? "perf.to_orange" : "perf.to_green", { n: data.performance.toNextBand })}</strong>
            <div>{t(`perf.tip.${data.performance.focus}`)}</div></div>
        </div>
      ) : data.performance?.band === "green" && data.performance.focus && (data.performance.parts.find((x) => x.key === data.performance!.focus)?.band ?? "green") !== "green" ? (
        <div className="nudge green"><Icon name={PART_ICON[data.performance.focus] ?? "chart"} size={20} />
          <div><strong>{t("perf.lift_part", { part: t(`perf.part.${data.performance.focus}`) })}</strong><div>{t(`perf.tip.${data.performance.focus}`)}</div></div></div>
      ) : data.performance?.band === "green" ? (
        <div className="nudge green"><Icon name="trophy" size={20} /><div><strong>{t("perf.keep_green")}</strong><div>{t("perf.keep_green_sub")}</div></div></div>
      ) : null}

      <PrimaryAction primary={data.primary} time={time} />

      {on("daily_execution") && data.programmeDay && <ReportCard data={data} time={time} onSaved={reload} />}

      <Tiles cols={4} items={[
        on("business_verification") && { href: "/plan?tab=business", icon: "policy", label: t("biz.add"), tone: "green" as Tone },
        on("ai_coach") && { href: "/learn?tab=coach", icon: "sparkle", label: t("learn.coach"), tone: "purple" as Tone },
        on("daily_execution") && { href: "/more/calendar", icon: "calendar", label: t("more.calendar"), tone: "blue" as Tone },
        on("mentorship") && { href: "/mentor", icon: "chat", label: t("mentor.ask"), tone: "teal" as Tone },
        on("daily_execution") && { href: "/more/tasks", icon: "check", label: t("tasks.title"), tone: "green" as Tone },
        on("daily_execution") && { href: "/more/discipline", icon: "chart", label: t("disc.title"), tone: "red" as Tone },
        { href: "/more/mdrt", icon: "trophy", label: t("mdrt.title"), tone: "amber" as Tone },
        on("community") && { href: "/community", icon: "users", label: t("mentor.community"), tone: "purple" as Tone },
      ].filter(Boolean) as { href: string; icon: string; label: string; tone: Tone }[]} />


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
  const [party, setParty] = useState(false);
  useEffect(() => setValues(data.today_Values ?? {}), [data.today_Values]);
  const counted = ACTIVITIES.filter((k) => k !== "premium");

  if (data.reportState === "off") return <div className="card muted" id="report">{t("report.off")}</div>;
  const set = (k: string, v: number) => setValues((s) => ({ ...s, [k]: Math.max(0, v) }));

  async function save() {
    setBusy(true);
    setError(null);
    try {
      await api("/v1/daily/report", { method: "PUT", json: { date: data.today, values } });
      const hit = counted.filter((k) => data.targets[k]).every((k) => (values[k] ?? 0) >= data.targets[k]);
      if (hit && counted.some((k) => data.targets[k])) { setParty(true); setTimeout(() => setParty(false), 2400); toast(t("report.all_hit")); }
      else toast(t("report.saved", { time }));
      onSaved();
    } catch (e) {
      setError(e);
    } finally {
      setBusy(false);
    }
  }

  const icon: Record<string, [string, Tone]> = { calls: ["phone", "blue"], prospects: ["userplus", "purple"], meetings: ["handshake", "teal"], presentations: ["present", "amber"], policies: ["policy", "green"], premium: ["rupee", "red"] };
  const withTarget = counted.filter((k) => data.targets[k]);
  const todayPct = withTarget.length ? Math.round((100 * withTarget.reduce((a, k) => a + Math.min(1, (values[k] ?? 0) / data.targets[k]), 0)) / withTarget.length) : null;
  const bandOf = (p: number): Band => (p >= 100 ? "green" : p >= 50 ? "amber" : "red");
  return (
    <section className="card stack" id="report" style={{ scrollMarginTop: 70, gap: 10 }}>
      <div className="row">
        {todayPct !== null && <div className={`mini-ring ${bandOf(todayPct)}`} style={{ ["--p" as string]: todayPct }}><span>{todayPct}%</span></div>}
        <strong>{t("report.title")}</strong>
        <span className="spacer" />
        {data.reportState === "done" ? <span className="chip green">✓ {t("cal.reported")}</span> : <span className="chip red">{t("cal.due")}</span>}
      </div>
      <div className="muted" style={{ fontSize: "0.78rem", marginTop: -6 }}>{t("report.tap_hint")}</div>
      <div className="counts">
        {counted.map((k) => {
          const v = values[k] ?? 0, target = data.targets[k];
          return (
            <div key={k} className={`count ${v ? "on" : ""} ${target ? `b-${bandOf((100 * v) / target)}` : ""}`} role="button" tabIndex={0} aria-label={`+1 ${t(`act.${k}`)}`}
              onClick={() => set(k, v + 1)} onKeyDown={(e) => (e.key === "Enter" || e.key === " ") && set(k, v + 1)}>
              {v > 0 && <button type="button" className="mn" aria-label={`- ${t(`act.${k}`)}`} onClick={(e) => { e.stopPropagation(); set(k, v - 1); }}><Icon name="minus" size={14} /></button>}
              <span className={`ic ${icon[k][1]}`} style={{ width: 34, height: 34, borderRadius: 10 }}><Icon name={icon[k][0]} size={18} /></span>
              <span className="num">{v}</span>
              <span className="nm">{t(`act.${k}`)}</span>
              {target ? <span className={`tg ${v >= target ? "met" : ""}`}>{v >= target ? "✓ " : ""}{t("report.target", { n: target })}</span> : null}
            </div>
          );
        })}
        <button type="button" className="count" onClick={save} disabled={busy} style={{ background: "var(--perf, var(--brand))", color: "#fff", borderColor: "var(--perf, var(--brand))", justifyContent: "center" }}>
          <Icon name="check" size={26} /><span className="nm" style={{ color: "#fff", fontSize: "0.82rem" }}>{t("report.save")}</span>
        </button>
      </div>
      <label className="premium-row">
        <span className="ic red" style={{ width: 34, height: 34, borderRadius: 10 }}><Icon name="rupee" size={18} /></span>
        <span className="nm" style={{ fontSize: "0.8rem", color: "var(--muted)", fontWeight: 600 }}>{t("act.premium")}</span>
        <input inputMode="numeric" aria-label={t("act.premium")} value={values.premium ? values.premium.toLocaleString("en-IN") : ""} placeholder="0"
          onChange={(e) => set("premium", Number(e.target.value.replace(/[^0-9]/g, "")) || 0)} style={{ textAlign: "right" }} />
      </label>
      <ErrorBox error={error} />
      {party && <div className="confetti" aria-hidden>{Array.from({ length: 24 }, (_, i) => <i key={i} style={{ ["--i" as string]: i }} />)}</div>}
    </section>
  );
}

