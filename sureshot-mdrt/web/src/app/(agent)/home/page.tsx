"use client";

import Link from "next/link";
import { useEffect, useMemo, useState } from "react";
import { ErrorBox } from "@/components/ui";
import { Band, fmtDate, Skeleton, useAgent, useLoad } from "@/components/agent/shell";
import { ACTIVITIES, EventItem, NextEvent } from "@/components/agent/events";
import { Target } from "@/components/agent/graphics";
import { Icon, Tone } from "@/components/icons";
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

const PART_ICON: Record<string, string> = { discipline: "shield", tasks: "phone", meetings: "handshake", attendance: "video", goal: "trophy" };
/** Streak levels give a reason to come back tomorrow. */
const level = (streak: number) => (streak >= 60 ? ["platinum", 4] : streak >= 21 ? ["gold", 3] : streak >= 7 ? ["silver", 2] : ["bronze", 1]) as [string, number];


/** Home fits one phone screen: how am I doing, today's report, and what is on next. Nothing here needs a scroll. */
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
  const quick = [
    on("business_verification") && { href: "/plan?tab=business&add=1", icon: "policy", label: t("quick.policy"), tone: "green" },
    on("daily_execution") && { href: "/more/tasks", icon: "check", label: t("quick.tasks"), tone: "blue" },
    on("ai_coach") && { href: "/learn?tab=coach", icon: "sparkle", label: t("quick.coach"), tone: "purple" },
    on("mentorship") && { href: "/mentor?ask=1", icon: "chat", label: t("quick.mentor"), tone: "teal" },
  ].filter(Boolean) as { href: string; icon: string; label: string; tone: Tone }[];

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
      {quick.length > 0 && (
        <nav className="quick" aria-label={t("home.quick")}>
          {quick.map((q) => <Link key={q.href} href={q.href}><span className={`ic ${q.tone}`}><Icon name={q.icon} size={22} /></span>{q.label}</Link>)}
        </nav>
      )}
      {on("daily_execution") && <NextEvent events={data.events} today={data.today} />}
    </div>
  );
}

/** The target graphic with a named line for every ring, then one sentence saying what moves the score. Opens the full breakdown. */
function ScoreCard({ data }: { data: Today }) {
  const { t } = useI18n();
  const { points } = useAgent();
  const p = data.performance;
  const parts = p
    ? p.parts.map((x) => ({ ...x, label: t(`perf.part.${x.key}`), icon: PART_ICON[x.key] ?? "chart" }))
    : [{ key: "day", label: t("home.year_done"), percent: Math.round((100 * data.programmeDay!) / data.totalDays), band: "green" as Band, icon: "calendar" }];
  const [lv, stars] = level(data.discipline?.streak ?? 0);
  const focusBand = p?.parts.find((x) => x.key === p.focus)?.band;
  const line = !p ? null
    : p.focus && p.toNextBand ? { title: t(p.band === "red" ? "perf.to_orange" : "perf.to_green", { n: p.toNextBand }), tip: t(`perf.tip.${p.focus}`) }
    : p.band === "green" && p.focus && focusBand !== "green" ? { title: t("perf.lift_part", { part: t(`perf.part.${p.focus}`) }), tip: t(`perf.tip.${p.focus}`) }
    : { title: t("perf.keep_green"), tip: "" };
  return (
    <Link href="/more/discipline" className="score">
      <div className="score-top">
        <Target parts={parts} score={p?.score ?? null} label={t("perf.score")} />
        <div className="score-key">
          <div className="score-band"><strong>{p ? t(`perf.${p.band}`) : t("home.day_of", { day: data.programmeDay!, total: data.totalDays })}</strong>{points ? <span>{t(`level.${points.level.code}`)}</span> : data.discipline && <span>{t(`level.${lv}`)} {"★".repeat(stars)}</span>}</div>
          {parts.map((x) => <div key={x.key} className={`key ${x.band}`}><Icon name={x.icon} size={16} /><span>{x.label}</span><b>{x.percent}%</b></div>)}
        </div>
      </div>
      {line && <div className="score-line"><strong>{line.title}</strong>{line.tip && <> {line.tip}</>}</div>}
    </Link>
  );
}

const ICON: Record<string, [string, Tone]> = { calls: ["phone", "blue"], prospects: ["userplus", "purple"], meetings: ["handshake", "teal"], presentations: ["present", "amber"], policies: ["policy", "green"] };
const COUNTED = ACTIVITIES.filter((k) => k !== "premium");

/** Tap a tile to add one. The bar under the tiles corrects the tile you touched last or adds five at once. Unsaved taps survive closing the app. */
function ReportCard({ data, time, userId, onSaved }: { data: Today; time: string; userId: string; onSaved: () => void }) {
  const { t } = useI18n();
  const { on, toast, refreshPoints } = useAgent();
  const saved = useMemo(() => data.today_Values ?? {}, [data.today_Values]);
  const draftKey = `report:${userId}:${data.today}`;
  const [values, setValues] = useState<Record<string, number>>(saved);
  const [active, setActive] = useState<string>("calls");
  const [busy, setBusy] = useState(false);
  const [error, setError] = useState<unknown>(null);
  const [party, setParty] = useState(false);
  // A report sent without a connection waits on the phone; the card says so until it has gone out.
  const [kept, setKept] = useState(false);
  useEffect(() => {
    setKept(!!waiting(userId)[data.today]);
    const sent = (e: Event) => { setKept(false); if ((e as CustomEvent<{ sent: boolean }>).detail.sent) try { localStorage.removeItem(draftKey); } catch { /* storage may be blocked */ } onSaved(); refreshPoints(); };
    window.addEventListener(REPORT_SENT, sent);
    return () => window.removeEventListener(REPORT_SENT, sent);
  }, [userId, data.today, draftKey, onSaved, refreshPoints]);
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
      refreshPoints();
      onSaved();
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
        <strong>{t("report.title")}</strong>
        <span className={`state ${done && !dirty ? "ok" : ""}`}>{done && !dirty ? <><Icon name="check" size={16} />{t("cal.reported")}</> : kept ? <><Icon name="upload" size={16} />{t("report.waiting")}</> : dirty ? t("report.unsaved") : t("report.closes", { time })}</span>
        {on("voice_reporting") && <Link href="/more/voice" className="icon-btn" aria-label={t("more.voice")}><Icon name="mic" size={22} /></Link>}
      </div>
      <div className="counts">
        {COUNTED.map((k) => {
          const v = values[k] ?? 0, target = data.targets[k];
          const fill = target ? Math.min(100, (100 * v) / target) : v ? 100 : 0;
          return (
            <button type="button" key={k} className={`count ${active === k ? "active" : ""} ${fill >= 100 ? "met" : ""}`} style={{ ["--fill" as string]: `${fill}%` }}
              aria-label={`+1 ${t(`act.${k}`)}. ${v}${target ? ` / ${target}` : ""}`} onClick={() => { setActive(k); set(k, v + 1); sound(target && v + 1 === target ? "success" : "tap"); }}>
              <span className={`glyph ${ICON[k][1]}`}><Icon name={ICON[k][0]} size={20} /></span>
              <span className="num">{v}{target ? <small>/{target}</small> : null}</span>
              <span className="nm">{t(`act.${k}`)}</span>
            </button>
          );
        })}
        <label className={`count money ${values.premium ? "met" : ""}`} style={{ ["--fill" as string]: values.premium ? "100%" : "0%" }}>
          <span className="glyph red"><Icon name="rupee" size={20} /></span>
          <input inputMode="numeric" aria-label={t("act.premium")} value={values.premium ? values.premium.toLocaleString("en-IN") : ""} placeholder="0"
            onChange={(e) => set("premium", Number(e.target.value.replace(/[^0-9]/g, "")) || 0)} />
          <span className="nm">{t("act.premium")}</span>
        </label>
      </div>
      <ErrorBox error={error} />
      <div className="report-foot">
        <button type="button" className="step" aria-label={`-1 ${t(`act.${active}`)}`} disabled={!values[active]} onClick={() => set(active, (values[active] ?? 0) - 1)}><Icon name="minus" size={20} /></button>
        <button type="button" className="step wide" aria-label={`+5 ${t(`act.${active}`)}`} onClick={() => set(active, (values[active] ?? 0) + 5)}>+5<Icon name={ICON[active][0]} size={18} /></button>
        <button type="button" className="send" onClick={save} disabled={busy || kept || (done && !dirty)}>{done && !dirty ? t("common.saved") : t("report.save")}</button>
      </div>
      {party && <div className="confetti" aria-hidden>{Array.from({ length: 24 }, (_, i) => <i key={i} style={{ ["--i" as string]: i }} />)}</div>}
    </section>
  );
}
