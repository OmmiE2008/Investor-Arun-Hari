"use client";

import { useMemo, useState } from "react";
import { EventList, EventItem } from "@/components/agent/events";
import { Tabs } from "@/components/admin/kit";
import { Skeleton, useLoad } from "@/components/agent/shell";
import { useI18n } from "@/lib/i18n";

type Day = { date: string; programmeDay?: number; state: string; events: EventItem[] };
type View = "week" | "month" | "year";

const iso = (d: Date) => `${d.getFullYear()}-${String(d.getMonth() + 1).padStart(2, "0")}-${String(d.getDate()).padStart(2, "0")}`;
const add = (d: Date, days: number) => new Date(d.getFullYear(), d.getMonth(), d.getDate() + days);

/** Week, month and year views: every day coloured by its report state, events listed below. */
export default function CalendarPage() {
  const { t, locale } = useI18n();
  const loc = locale === "en" ? "en-IN" : `${locale}-IN`;
  const [view, setView] = useState<View>("month");
  const [anchor, setAnchor] = useState(() => new Date());

  const [start, end] = useMemo(() => {
    if (view === "week") { const s = add(anchor, -((anchor.getDay() + 6) % 7)); return [s, add(s, 6)]; }
    if (view === "year") return [new Date(anchor.getFullYear(), 0, 1), new Date(anchor.getFullYear(), 11, 31)];
    return [new Date(anchor.getFullYear(), anchor.getMonth(), 1), new Date(anchor.getFullYear(), anchor.getMonth() + 1, 0)];
  }, [view, anchor]);
  const { data } = useLoad<Day[]>(`/v1/daily/calendar?from=${iso(start)}&to=${iso(end)}`);
  const events = useMemo(() => (data ?? []).flatMap((d) => d.events), [data]);
  const move = (n: number) => setAnchor(view === "week" ? add(anchor, 7 * n) : view === "year" ? new Date(anchor.getFullYear() + n, 0, 1) : new Date(anchor.getFullYear(), anchor.getMonth() + n, 1));
  const title = view === "year" ? String(anchor.getFullYear())
    : view === "week" ? `${start.toLocaleDateString(loc, { day: "numeric", month: "short" })} – ${end.toLocaleDateString(loc, { day: "numeric", month: "short", year: "numeric" })}`
    : anchor.toLocaleDateString(loc, { month: "long", year: "numeric" });
  const weekdays = Array.from({ length: 7 }, (_, i) => new Date(2024, 0, 1 + i).toLocaleDateString(loc, { weekday: "narrow" }));
  const count = (s: string) => (data ?? []).filter((d) => d.state === s).length;

  return (
    <div className="stack">
      <Tabs tabs={[["week", t("cal.week")], ["month", t("cal.month")], ["year", t("cal.year")]]} value={view} onChange={(v) => setView(v as View)} />
      <div className="row">
        <button className="secondary small" aria-label="‹" onClick={() => move(-1)}>‹</button>
        <strong className="grow" style={{ flex: 1, textAlign: "center" }}>{title}</strong>
        <button className="secondary small" aria-label="›" onClick={() => move(1)}>›</button>
      </div>
      {!data ? <Skeleton h={260} /> : view === "week" ? (
        <div className="list">
          {data.map((d) => (
            <div key={d.date} className="list-row">
              <span className={`chip ${d.state === "reported" ? "green" : d.state === "late" ? "amber" : d.state === "missed" ? "red" : ""}`} style={{ minWidth: 54, textAlign: "center" }}>
                {new Date(d.date + "T00:00").toLocaleDateString(loc, { weekday: "short", day: "numeric" })}
              </span>
              <div className="grow"><div style={{ fontWeight: 600 }}>{t(`cal.${d.state}`) !== `cal.${d.state}` ? t(`cal.${d.state}`) : d.state}</div>
                {d.events.length > 0 && <div className="sub">{d.events.map((e) => e.title).join(" · ")}</div>}</div>
            </div>
          ))}
        </div>
      ) : view === "year" ? (
        <>
          <div className="row" style={{ gap: 6, flexWrap: "wrap" }}>
            <span className="chip green">{t("cal.reported")}: {count("reported")}</span><span className="chip amber">{t("cal.late")}: {count("late")}</span>
            <span className="chip red">{t("cal.missed")}: {count("missed")}</span><span className="chip">{t("cal.leave")}: {count("leave")}</span>
          </div>
          <div style={{ display: "grid", gridTemplateColumns: "repeat(auto-fill, minmax(140px, 1fr))", gap: 12 }}>
            {Array.from({ length: 12 }, (_, m) => {
              const first = new Date(anchor.getFullYear(), m, 1);
              const days = data.filter((d) => Number(d.date.slice(5, 7)) === m + 1);
              return (
                <button key={m} type="button" className="card secondary" style={{ padding: 8, textAlign: "left", display: "block", width: "100%", minHeight: 0, height: "auto" }} onClick={() => { setAnchor(first); setView("month"); }}>
                  <div style={{ fontSize: "0.8rem", fontWeight: 700, marginBottom: 4 }}>{first.toLocaleDateString(loc, { month: "short" })}</div>
                  {days.length === 0 ? <div className="muted" style={{ fontSize: "0.75rem" }}>–</div> : (
                    <div className="cal" style={{ gap: 2, width: "100%" }}>
                      {Array.from({ length: (first.getDay() + 6) % 7 }, (_, i) => <div key={`x${i}`} style={{ aspectRatio: "1" }} />)}
                      {days.map((d) => <div key={d.date} className={`d ${d.state}`} title={`${d.date} ${d.state}`} style={{ fontSize: 0, borderRadius: 3 }} />)}
                    </div>
                  )}
                </button>
              );
            })}
          </div>
        </>
      ) : (
        <div className="cal">
          {weekdays.map((w, i) => <div key={i} className="hd">{w}</div>)}
          {Array.from({ length: (start.getDay() + 6) % 7 }, (_, i) => <div key={`x${i}`} />)}
          {data.map((d) => <div key={d.date} className={`d ${d.state}`} title={d.state}>{Number(d.date.slice(8))}</div>)}
        </div>
      )}
      <div className="legend">
        <span className="chip green">{t("cal.reported")}</span><span className="chip amber">{t("cal.late")}</span><span className="chip red">{t("cal.missed")}</span>
        <span className="chip" style={{ background: "#e8eefc", color: "#2f4fb0" }}>{t("cal.leave")} / {t("cal.holiday")}</span>
      </div>
      {view !== "year" && <EventList events={events} />}
    </div>
  );
}
