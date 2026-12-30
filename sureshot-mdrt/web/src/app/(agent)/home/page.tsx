"use client";

import Link from "next/link";
import { useEffect, useMemo, useState } from "react";
import { ErrorBox } from "@/components/ui";
import { Band, fmtDate, Skeleton, useAgent, useLoad } from "@/components/agent/shell";
import { ACTIVITIES, EventItem, NextEvent } from "@/components/agent/events";
import { ScoreDial } from "@/components/agent/graphics";
import { Icon } from "@/components/icons";
import { api, ApiError, isOffline } from "@/lib/api";
import { sound } from "@/lib/feedback";
import { useI18n } from "@/lib/i18n";
import { dropReport, keepReport, REPORT_SENT, waiting } from "@/lib/outbox";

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

/** Home asks two things only: how am I doing, and what did I do today. */
export default function HomePage() {
  const { t, locale } = useI18n();
  const { me, on, setBand } = useAgent();
  const { data, error, reload } = useLoad<Today>("/v1/today");
  useEffect(() => { if (data) setBand(data.performance?.band ?? null); }, [data, setBand]);

  if (error instanceof ApiError && error.code === "enrolment.none") return <div className="alert info">{error.message}</div>;
  if (!data) return <Skeleton h={150} n={3} />;

  const time = data.deadline ? new Date(data.deadline).toLocaleTimeString(locale === "en" ? "en-IN" : `${locale}-IN`, { hour: "numeric", minute: "2-digit" }) : "";
  // The report card and today's session are already on this screen, so the banner only appears for something else that is waiting.
  const setup = data.primary && !["report", "webinar"].includes(data.primary.key) ? data.primary : null;
  return (
    <div className="home">
      {data.programmeDay ? <ScoreCard data={data} /> : (
        <section className="score plain">{data.day1 ? t("home.starts_in", { date: fmtDate(data.day1, locale, { day: "numeric", month: "long" }) }) : t("home.not_scheduled")}</section>
      )}
      {setup && (
        <Link className="cta slim" href={setup.link}>
          <div className="grow"><div className="t">{t(`next.${setup.key}`)}</div>{["assessment", "goals", "learn"].includes(setup.key) && <div className="s">{t(`next.${setup.key}_sub`)}</div>}</div>
          <Icon name="arrow" />
        </Link>
      )}
      {on("daily_execution") && data.programmeDay && <ReportCard data={data} time={time} userId={me.id} onSaved={reload} />}
      {on("daily_execution") && (
        <div className="list next">
          <NextEvent events={data.events} today={data.today} />
          <Link href="/more/tasks" className="list-row"><span className="grow">{t("tasks.title")}</span><Icon name="arrow" size={18} /></Link>
        </div>
      )}
    </div>
  );
}

/** One number, one word and one sentence. Everything behind the score is a tap away, not on this screen. */
function ScoreCard({ data }: { data: Today }) {
  const { t } = useI18n();
  const { points } = useAgent();
  const p = data.performance;
  const year = Math.round((100 * data.programmeDay!) / data.totalDays);
  const line = !p ? null : p.focus && p.toNextBand ? t(p.band === "red" ? "perf.to_orange" : "perf.to_green", { n: p.toNextBand }) : t("perf.keep_green");
  const streak = data.discipline?.streak ?? 0;
  return (
    <section className="score">
      <Link href="/more/discipline" className="score-main">
        {p ? <ScoreDial score={p.score} next={p.toNextBand ? (p.band === "red" ? p.amberFrom : p.greenFrom) : undefined} word={t(`perf.${p.band}`)} label={t("perf.score")} />
          : <ScoreDial score={year} word={t("home.year_done")} label={t("home.year_done")} />}
        {line && <span className="score-line">{line}<Icon name="arrow" size={16} /></span>}
      </Link>
      {(streak > 0 || !!points?.balance) && (
        <div className="score-foot">
          {streak > 0 && <Link href="/more/achievements"><Icon name="fire" size={17} />{t("perf.streak_days", { n: streak })}</Link>}
          {!!points?.balance && <Link href="/more/rewards"><Icon name="trophy" size={17} />{t("pts.short", { n: points.balance.toLocaleString("en-IN") })}</Link>}
        </div>
      )}
    </section>
  );
}

const COUNTED = ACTIVITIES.filter((k) => k !== "premium");

/** One line per activity: tap plus to add one, or tap the number to type it. Minus shows only when there is something to take away. Unsaved taps survive closing the app. */
function ReportCard({ data, time, userId, onSaved }: { data: Today; time: string; userId: string; onSaved: () => void }) {
  const { t } = useI18n();
  const { on, toast } = useAgent();
  const saved = useMemo(() => data.today_Values ?? {}, [data.today_Values]);
  const draftKey = `report:${userId}:${data.today}`;
  const [values, setValues] = useState<Record<string, number>>(saved);
  const [busy, setBusy] = useState(false);
  const [error, setError] = useState<unknown>(null);
  const [party, setParty] = useState(false);
  // A report sent without a connection waits on the phone; the card says so until it has gone out.
  const [kept, setKept] = useState(false);
  useEffect(() => {
    setKept(!!waiting(userId)[data.today]);
    const sent = (e: Event) => { setKept(false); if ((e as CustomEvent<{ sent: boolean }>).detail.sent) try { localStorage.removeItem(draftKey); } catch { /* storage may be blocked */ } onSaved(); };
    window.addEventListener(REPORT_SENT, sent);
    return () => window.removeEventListener(REPORT_SENT, sent);
  }, [userId, data.today, draftKey, onSaved]);
  useEffect(() => {
    let draft: Record<string, number> | null = null;
    try { draft = JSON.parse(localStorage.getItem(draftKey) ?? "null"); } catch { /* storage may be blocked */ }
    setValues({ ...saved, ...Object.fromEntries(Object.entries(draft ?? {}).filter(([k]) => (ACTIVITIES as readonly string[]).includes(k))) });
  }, [saved, draftKey]);

  if (data.reportState === "off") return <div className="card muted" id="report">{t("report.off")}</div>;
  const set = (k: string, v: number) => {
    const next = { ...values, [k]: Math.max(0, v) };
    setValues(next);
    setKept(false);
    try { localStorage.setItem(draftKey, JSON.stringify(next)); } catch { /* storage may be blocked */ }
  };
  const done = data.reportState === "done";
  const dirty = ACTIVITIES.some((k) => (values[k] ?? 0) !== (saved[k] ?? 0));

  async function save() {
    setBusy(true);
    setError(null);
    try {
      const r = await api<{ award?: { points: number; badges: number; newLevel?: string } }>("/v1/daily/report", { method: "PUT", json: { date: data.today, values } });
      try { localStorage.removeItem(draftKey); } catch { /* storage may be blocked */ }
      dropReport(userId, data.today);
      const won = r?.award?.points ? ` ${t("pts.earned", { n: r.award.points })}` : "";
      const withTarget = COUNTED.filter((k) => data.targets[k]);
      const hit = withTarget.length > 0 && withTarget.every((k) => (values[k] ?? 0) >= data.targets[k]);
      if (hit || r?.award?.newLevel) {
        setParty(true); setTimeout(() => setParty(false), 2400);
        toast(r?.award?.newLevel ? t("pts.new_level", { level: t(`level.${r.award.newLevel}`) }) + won : t("report.all_hit") + won, "celebrate");
      } else toast(t("report.saved", { time }) + won);
      window.dispatchEvent(new CustomEvent(REPORT_SENT, { detail: { sent: true } }));
    } catch (e) {
      if (isOffline(e) && keepReport(userId, data.today, values)) { setKept(true); toast(t("report.kept"), "notify"); }
      else setError(e);
    } finally {
      setBusy(false);
    }
  }

  return (
    <section className="card report" id="report">
      <div className="report-head">
        <h2>{t("report.title")}</h2>
        <span className={`state ${done && !dirty ? "ok" : ""}`}>{done && !dirty ? <><Icon name="check" size={16} />{t("cal.reported")}</> : kept ? <><Icon name="upload" size={16} />{t("report.waiting")}</> : dirty ? t("report.unsaved") : t("report.closes", { time })}</span>
        {on("voice_reporting") && <Link href="/more/voice" className="icon-btn" aria-label={t("more.voice")}><Icon name="mic" size={22} /></Link>}
      </div>
      <div className="tallies">
        {COUNTED.map((k) => {
          const v = values[k] ?? 0, target = data.targets[k], name = t(`act.${k}`);
          const met = !!target && v >= target;
          return (
            <div key={k} className={`tallyrow ${met ? "met" : ""}`} style={{ ["--fill" as string]: `${target ? Math.min(100, (100 * v) / target) : 0}%` }}>
              <span className="nm">{name}</span>
              {v > 0 && <button type="button" className="round" aria-label={`-1 ${name}`} onClick={() => { set(k, v - 1); }}><Icon name="minus" size={18} /></button>}
              <label className="num"><input inputMode="numeric" aria-label={t("report.type", { name })} value={v} onFocus={(e) => e.target.select()} onChange={(e) => set(k, Number(e.target.value.replace(/[^0-9]/g, "").slice(0, 4)) || 0)} />{target ? <small>{t("report.of", { n: target })}</small> : null}</label>
              <button type="button" className="round add" aria-label={`+1 ${name}. ${v}${target ? ` / ${target}` : ""}`} onClick={() => { set(k, v + 1); sound(target && v + 1 === target ? "success" : "tap"); }}><Icon name="plus" size={20} /></button>
            </div>
          );
        })}
        {((values.policies ?? 0) > 0 || (values.premium ?? 0) > 0) && (
          <div className="tallyrow extra">
            <span className="nm">{t("act.premium")}</span>
            <label className="money">₹<input inputMode="numeric" aria-label={t("act.premium")} value={values.premium ? values.premium.toLocaleString("en-IN") : ""} placeholder="0"
              onChange={(e) => set("premium", Number(e.target.value.replace(/[^0-9]/g, "")) || 0)} /></label>
            {on("business_verification") && <Link href="/plan?tab=business&add=1">{t("quick.policy")}</Link>}
          </div>
        )}
      </div>
      <ErrorBox error={error} />
      {!(done && !dirty) && <button type="button" className="send" onClick={save} disabled={busy || kept}>{t("report.save")}</button>}
      {party && <div className="confetti" aria-hidden>{Array.from({ length: 24 }, (_, i) => <i key={i} style={{ ["--i" as string]: i }} />)}</div>}
    </section>
  );
}
